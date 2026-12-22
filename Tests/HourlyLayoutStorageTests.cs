using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model.Entities;
using VrdoPdg.View.Layout;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Сохранение JSON и согласованность файла с транзакцией SQLite
    /// </summary>
    [TestFixture]
    public sealed class HourlyLayoutStorageTests
    {
        /// <summary>
        /// Минимальная схема с дополнительным узлом
        /// </summary>
        private const string LayoutJson = """
            {
              "lowerVoltageBound": 500,
              "upperVoltageBound": 525,
              "powerSystems": [{
                "name": "ОЭС Сибири",
                "blocks": [{ "controlPoints": [{
                  "name": "Барнаульская",
                  "note": "сохранить",
                  "groups": [{
                    "caption": "U сш",
                    "columns": [
                      { "kind": "BusVoltage", "number": 564 },
                      { "kind": "SetVoltage", "number": 564 },
                      { "kind": "BusVoltage", "number": 800 }
                    ]
                  }]
                }] }]
              }]
            }
            """;

        /// <summary>
        /// Каталог файлов текущего теста
        /// </summary>
        private string _directory = string.Empty;

        /// <summary>
        /// Создает отдельный каталог
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "vrdo_layout_store_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        /// <summary>
        /// Закрывает соединения и удаляет файлы теста
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(_directory, true);
        }

        /// <summary>
        /// Строковый и числовой виды столбцов сохраняют смысл. Кодировка,
        /// BOM, переводы строк и дополнительные данные не теряются
        /// </summary>
        /// <param name="numeric">Числовые виды столбцов</param>
        /// <param name="utf16">Использовать UTF-16 вместо UTF-8</param>
        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void UpdateMainNode_PreservesFormatAndOtherColumns(
            bool numeric, bool utf16)
        {
            string path = Path.Combine(_directory, "hourly-layout.json");
            string json = LayoutJson.Replace("\n", "\r\n") + "\r\n";

            if (numeric)
            {
                json = json.Replace("\"BusVoltage\"", "0")
                    .Replace("\"SetVoltage\"", "1");
            }

            Encoding encoding = utf16
                ? new UnicodeEncoding(false, true)
                : new UTF8Encoding(true);

            File.WriteAllText(path, json, encoding);

            var before = new ControlPoint(1, 1, "Барнаульская",
                new[] { new ControlPointNode(564, true) });
            var after = new ControlPoint(1, 1, before.Name,
                new[] { new ControlPointNode(565, true) });
            var storage = new HourlyLayoutStorage(path);

            ControlPoint saved = storage.UpdateMainNode(
                new Dictionary<int, string> { [1] = "ОЭС Сибири" },
                save =>
                {
                    save(before, after);
                    return after;
                }, text => HourlyLayout.Parse(text));

            string actual = storage.Read();
            var point =
                HourlyLayout.Parse(actual).PowerSystems[0].Blocks[0][0];

            JsonNode document = JsonNode.Parse(actual)!;
            Assert.That(saved, Is.SameAs(after));
            Assert.That(point.Groups[0].Columns.Select(item => item.Number),
                Is.EqualTo(new[] { 565, 565, 800 }));

            Assert.That(document["powerSystems"]![0]!["blocks"]![0]!
                ["controlPoints"]![0]!["note"]!.GetValue<string>(),
                Is.EqualTo("сохранить"));

            Assert.That(File.ReadAllBytes(path).Take(
                encoding.GetPreamble().Length),
                Is.EqualTo(encoding.GetPreamble()));

            Assert.That(actual.Replace("\r\n", ""),
                Does.Not.Contain("\r").And.Not.Contain("\n"));
        }

        /// <summary>
        /// Отказ проверки JSON и ошибка COMMIT восстанавливают файл и БД.
        /// Ошибка COMMIT создается отложенным внешним ключом SQLite
        /// </summary>
        /// <param name="commitFailure">Отказ COMMIT после записи JSON,
        /// иначе отказ проверки до записи</param>
        [TestCase(false)]
        [TestCase(true)]
        public void UpdateMainNode_FailureRestoresDatabaseAndFile(
            bool commitFailure)
        {
            string path = Path.Combine(_directory, "hourly-layout.json");
            string database = Path.Combine(_directory, "VrdoPdg.db");

            File.Copy(Path.Combine(TestContext.CurrentContext.TestDirectory,
                "TestData", "VrdoPdg.db"), database);

            var repository = new ModelDataRepository(database);

            ControlPoint before = repository.GetControlPoints().First(
                point => point.MainNode != null);

            int number = Enumerable.Range(900000, 1000).First(value =>
                repository.GetControlPoints().All(point =>
                    point.Nodes.All(node => node.Number != value)));

            JsonNode document = JsonNode.Parse(LayoutJson)!;

            JsonNode pointJson = document["powerSystems"]![0]!["blocks"]![0]!
                ["controlPoints"]![0]!;

            pointJson["name"] = before.Name;

            foreach (JsonNode? column in
                pointJson["groups"]![0]!["columns"]!.AsArray().Take(2))
            {
                column!["number"] = before.MainNode!.Number;
            }

            File.WriteAllText(path, document.ToJsonString(),
                new UTF8Encoding(true));
            byte[] original = File.ReadAllBytes(path);

            if (commitFailure)
            {
                using var connection = new SqliteConnection(
                    new SqliteConnectionStringBuilder
                    {
                        DataSource = database
                    }.ToString());
                connection.Open();
                using var command = connection.CreateCommand();

                command.CommandText = """
                    CREATE TABLE _test_parent (id INTEGER PRIMARY KEY);
                    CREATE TABLE _test_child (
                        id INTEGER REFERENCES _test_parent(id)
                        DEFERRABLE INITIALLY DEFERRED);
                    CREATE TRIGGER _test_commit_failure
                    AFTER INSERT ON Node
                    BEGIN
                        INSERT INTO _test_child(id) VALUES (1);
                    END;
                    """;
                command.ExecuteNonQuery();
            }

            var storage = new HourlyLayoutStorage(path);
            bool validatedNewLayout = false;

            Exception error = Assert.Catch<Exception>(() =>
                storage.UpdateMainNode(
                    repository.GetPowerSystems().ToDictionary(
                        system => system.Id, system => system.Name),
                save => repository.SaveMainNode(before.Id, number, save),
                json =>
                {
                    var layout = HourlyLayout.Parse(json);

                    if (layout.PowerSystems[0].Blocks[0][0].Groups[0]
                        .Columns[0].Number == number)
                    {
                        validatedNewLayout = true;

                        if (!commitFailure)
                        {
                            throw new InvalidDataException("Проверка JSON");
                        }
                    }
                }))!;

            if (commitFailure)
            {
                Assert.That(error, Is.TypeOf<SqliteException>());
            }
            else
            {
                Assert.That(error, Is.TypeOf<InvalidDataException>());
            }

            Assert.That(validatedNewLayout, Is.True);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            ControlPoint actualPoint = repository.GetControlPoints().Single(
                item => item.Id == before.Id);
            Assert.That(actualPoint.Nodes.Select(node =>
                (node.Number, node.IsMain)), Is.EqualTo(before.Nodes.Select(
                    node => (node.Number, node.IsMain))));
        }
    }
}
