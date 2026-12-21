using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.Sqlite;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.View;
using VrdoPdg.View.Layout;

namespace VrdoPdg.IntegrationTests
{
    /// <summary>
    /// Проверки реальных файлов и SQLite без подмен хранилищ
    /// </summary>
    internal static class StorageChecks
    {
        public static void Run(TestWorkspace workspace, TestRun run)
        {
            run.Check("SQLite: схема и внешние ключи", () =>
            {
                string directory = workspace.CreateCase("database");
                var repository = Repository(directory);
                repository.CheckDatabase();
                TestRun.Require(repository.GetControlPoints().Count > 0,
                    "В БД нет КП.");
                using var connection = Open(repository.DatabasePath);
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA integrity_check;";
                TestRun.Require((string?)command.ExecuteScalar() == "ok",
                    "Нарушена целостность SQLite.");
                command.CommandText = "PRAGMA foreign_key_check;";
                using var reader = command.ExecuteReader();
                TestRun.Require(!reader.Read(), "Нарушены внешние ключи.");
            });
            run.Check("Смена узла: сервис + SQLite + JSON", () =>
                CheckNode(workspace, "node-save", false, false));
            run.Check("Смена узла: откат при отказе проверки JSON", () =>
                CheckNode(workspace, "node-validation", true, false));
            run.Check("Смена узла: откат JSON при ошибке COMMIT", () =>
                CheckNode(workspace, "node-commit", false, true));
            run.Check("CSV: один час, остальные задания и формат", () =>
                CheckCsv(workspace, false));
            run.Check("CSV: защита от внешнего изменения", () =>
                CheckCsv(workspace, true));
        }

        private static void CheckNode(TestWorkspace workspace, string name,
            bool validationFailure, bool commitFailure)
        {
            string directory = workspace.CreateCase(name);
            var repository = Repository(directory);
            string path = Path.Combine(directory, "hourly-layout.json");
            var storage = new HourlyLayoutStorage(path);
            var layout = HourlyLayout.Parse(storage.Read());
            var observed = layout.GetObservedObjects().NodeNumbers
                .ToHashSet();
            var points = repository.GetControlPoints();
            ControlPoint before = points.First(point =>
                point.MainNode != null
                && observed.Contains(point.MainNode.Number));
            var numbers = points.SelectMany(point => point.Nodes)
                .Select(node => node.Number).ToHashSet();
            numbers.UnionWith(observed);
            int number = Enumerable.Range(900000, 100000)
                .First(value => !numbers.Contains(value));
            byte[] original = File.ReadAllBytes(path);

            if (commitFailure)
            {
                using var connection = Open(repository.DatabasePath);
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE _integration_parent (id INTEGER PRIMARY KEY);
                    CREATE TABLE _integration_child (
                        id INTEGER REFERENCES _integration_parent(id)
                        DEFERRABLE INITIALLY DEFERRED);
                    CREATE TRIGGER _integration_commit_failure
                    AFTER INSERT ON Node
                    BEGIN
                        INSERT INTO _integration_child(id) VALUES (1);
                    END;
                    """;
                command.ExecuteNonQuery();
            }

            if (!validationFailure && !commitFailure)
            {
                var service = new ControlPointNodeService(repository, storage,
                    new CalculationProtocol());
                var saved = service.Save(before.Id, number, null);
                TestRun.Require(saved.Point.MainNode!.Number == number
                    && saved.Layout.GetObservedObjects().NodeNumbers
                        .Contains(number),
                    "БД и JSON не получили новый узел.");

                ControlPoint actual = repository.GetControlPoints()
                    .Single(point => point.Id == before.Id);

                TestRun.Require(actual.MainNode!.Number == number,
                    "Узел не сохранен в БД.");

                TestRun.Require(actual.Nodes.Where(node => !node.IsMain)
                    .Select(node => node.Number).SequenceEqual(before.Nodes
                        .Where(node => !node.IsMain)
                        .Select(node => node.Number)),
                    "Изменились дополнительные узлы КП.");

                return;
            }

            bool checkedNew = false;
            Exception? failure = null;

            try
            {
                storage.UpdateMainNode(repository.GetPowerSystems()
                    .ToDictionary(system => system.Id, system => system.Name),
                    save => repository.SaveMainNode(before.Id, number, save),
                    json =>
                    {
                        if (HourlyLayout.Parse(json).GetObservedObjects()
                            .NodeNumbers.Contains(number))
                        {
                            checkedNew = true;

                            if (validationFailure)
                            {
                                throw new InvalidDataException(
                                    "Тестовый отказ проверки нового JSON.");
                            }
                        }
                    });
            }
            catch (Exception error)
            {
                failure = error;
            }

            TestRun.Require(checkedNew && (commitFailure
                ? failure is SqliteException
                : failure is InvalidDataException),
                "Не воспроизведен ожидаемый отказ сохранения.");

            TestRun.Require(File.ReadAllBytes(path).SequenceEqual(original),
                "После отказа JSON изменился.");

            var after = repository.GetControlPoints()
                .Single(point => point.Id == before.Id);

            TestRun.Require(after.Nodes.Select(node =>
                (node.Number, node.IsMain)).SequenceEqual(before.Nodes
                    .Select(node => (node.Number, node.IsMain))),
                "После отказа состав узлов в БД изменился.");
        }

        private static void CheckCsv(TestWorkspace workspace, bool external)
        {
            string directory = workspace.CreateCase(external
                ? "csv-conflict" : "csv-save");
            string path = Path.Combine(directory, "smp_vzd.csv");
            string text = "' комментарий\r\n"
                + "01; 1 ;24;6000;0;0; 510,0 ;0;0;-1\r\n"
                + "01;1;24;6002;0;0;500;0;0;7\n";

            File.WriteAllText(path, text, new UTF8Encoding(true));
            var reader = new SmpSmzuCsvReader();
            var document = reader.Read(path);
            var writer = new SmpVzdCsvWriter();

            if (external)
            {
                File.WriteAllText(path, text.Replace("510,0", "511,0"),
                    new UTF8Encoding(true));
                byte[] original = File.ReadAllBytes(path);
                bool rejected = false;

                try
                {
                    writer.WriteVoltage(path, document, 6000, 12, 520);
                }
                catch (DataFileException)
                {
                    rejected = true;
                }
                TestRun.Require(rejected
                    && File.ReadAllBytes(path).SequenceEqual(original),
                    "Внешние изменения CSV потеряны или не обнаружены.");
                return;
            }
            writer.WriteVoltage(path, document, 6000, 12, 520);
            var result = reader.Read(path);

            for (int hour = 1; hour <= 24; hour++)
            {
                var records = result.Records.Where(record =>
                    record.Address1 == 6000 && record.StartHour <= hour
                        && record.EndHour >= hour).ToArray();
                TestRun.Require(records.Length == 1
                    && records[0].Value1 == (hour == 12 ? 520 : 510),
                    "Неверное задание напряжения, час " + hour);
            }
            string actual = File.ReadAllText(path);

            TestRun.Require(actual.StartsWith("' комментарий\r\n",
                StringComparison.Ordinal) && actual.EndsWith(
                    "01;1;24;6002;0;0;500;0;0;7\n",
                    StringComparison.Ordinal)
                && actual.Contains(" 520 ;0;0;-1\r\n",
                    StringComparison.Ordinal)
                && File.ReadAllBytes(path).Take(3).SequenceEqual(
                    new byte[] { 0xEF, 0xBB, 0xBF }),
                "Изменились комментарий, приоритет, другой узел или BOM.");
        }

        private static ModelDataRepository Repository(string directory)
        {
            return new ModelDataRepository(
                Path.Combine(directory, "VrdoPdg.db"));
        }

        private static SqliteConnection Open(string path)
        {
            var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = path,
                    ForeignKeys = true,
                    Pooling = false
                }.ToString());
            connection.Open();

            return connection;
        }
    }
}
