using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки сохранения принятых заданий без изменения остальных строк
    /// </summary>
    [TestFixture]
    public sealed class SmpVzdPersistenceTests
    {
        /// <summary>
        /// Сервис с инфраструктурным модулем записи CSV
        /// </summary>
        private readonly SmpVzdVoltageService _service =
            new(new SmpVzdCsvWriter());

        /// <summary>
        /// Рабочий каталог теста
        /// </summary>
        private string _directory = string.Empty;

        /// <summary>
        /// Путь к тестовому файлу заданий
        /// </summary>
        private string _path = string.Empty;

        /// <summary>
        /// Создает изолированный каталог входных данных
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "vrdo_vzd_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _path = Path.Combine(_directory, "smp_vzd.csv");
        }

        /// <summary>
        /// Удаляет только каталог текущего теста
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_path))
            {
                File.SetAttributes(_path, FileAttributes.Normal);
            }

            Directory.Delete(_directory, true);
        }

        /// <summary>
        /// Разбиение интервала сохраняет остальные поля и строки
        /// </summary>
        [Test]
        public void Save_OneHourPreservesCommentsPriorityAndOtherNodes()
        {
            string text = "' комментарий\r\n"
                + "01; 1 ;24;6000;0;0; 510,0 ;0;0;-1\r\n"
                + "01;1;24;6002;0;0;500;0;0;7\n";
            File.WriteAllText(_path, text, new UTF8Encoding(true));
            SessionData session = Session(new RegulationScenario());

            bool saved = _service.Save(session, 6000, 12, 520);

            Assert.That(saved, Is.True);
            string actual = File.ReadAllText(_path);
            Assert.That(actual, Does.StartWith("' комментарий\r\n"));
            Assert.That(actual, Does.EndWith(
                "01;1;24;6002;0;0;500;0;0;7\n"));
            Assert.That(actual, Does.Contain(
                "01; 12 ;12;6000;0;0; 520 ;0;0;-1\r\n"));
            byte[] bytes = File.ReadAllBytes(_path);
            Assert.That(bytes.Take(3), Is.EqualTo(new byte[]
                { 0xEF, 0xBB, 0xBF }));
            Assert.That(session.SmpVzdDocument!.Records[
                session.SmpVzdDocument!.Records.Count - 1].LineNumber,
                Is.EqualTo(5));
            Assert.That(new SmpSmzuCsvReader().Read(_path).Records.Count,
                Is.EqualTo(4));
        }

        /// <summary>
        /// Отсутствие изменения не переписывает файл
        /// </summary>
        [Test]
        public void Save_SameVoltageKeepsBytesAndTimestamp()
        {
            File.WriteAllText(_path, "01;1;24;6000;0;0;510;0;0\r\n");
            SessionData session = Session(new RegulationScenario());
            byte[] original = File.ReadAllBytes(_path);
            File.SetLastWriteTimeUtc(_path, new DateTime(2020, 1, 1));
            DateTime stamp = File.GetLastWriteTimeUtc(_path);

            Assert.That(_service.Save(session, 6000, 5, 510),
                Is.False);

            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));
            Assert.That(File.GetLastWriteTimeUtc(_path), Is.EqualTo(stamp));
        }

        /// <summary>
        /// Внешние изменения файла не перезаписываются
        /// </summary>
        [Test]
        public void Save_ExternallyChangedFilePreservesExternalContents()
        {
            File.WriteAllText(_path, "01;1;24;6000;0;0;510;0;0\r\n");
            SessionData session = Session(new RegulationScenario());
            var document = session.SmpVzdDocument;
            string external = "01;1;24;6000;0;0;511;0;0\r\n";
            File.WriteAllText(_path, external);

            Assert.Throws<DataFileException>(() =>
                _service.Save(session, 6000, 5, 520));

            Assert.That(File.ReadAllText(_path), Is.EqualTo(external));
            Assert.That(session.SmpVzdDocument, Is.SameAs(document));
        }

        /// <summary>
        /// Ошибка записи сохраняет файл и документ сеанса
        /// </summary>
        [Test]
        public void Save_ReadOnlyFileDoesNotChangeSessionDocument()
        {
            File.WriteAllText(_path, "01;1;24;6000;0;0;510;0;0\r\n");
            SessionData session = Session(new RegulationScenario());
            var document = session.SmpVzdDocument;
            byte[] original = File.ReadAllBytes(_path);
            File.SetAttributes(_path, FileAttributes.ReadOnly);

            Assert.Throws<DataFileException>(() =>
                _service.Save(session, 6000, 5, 520));

            Assert.That(session.SmpVzdDocument, Is.SameAs(document));
            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));
            Assert.That(Directory.GetFiles(_directory).Length, Is.EqualTo(1));
        }

        /// <summary>
        /// В файл попадают только принятые действия генератора
        /// </summary>
        /// <param name="reject">Отклонить все пробные действия</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Run_GeneratorUpdatesCsvOnlyWhenAccepted(bool reject)
        {
            var scenario = new RegulationScenario();
            scenario.SetVoltage(1, 526);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(new EfficiencyEntry(
                RegulationScenario.ControlPointId,
                RegulationScenario.GeneratorId, 1, 1));
            double initial = RegulationScenario.GeneratorSetVoltage;
            File.WriteAllText(_path, "01;1;24;6000;0;0;"
                + initial.ToString(System.Globalization.CultureInfo.
                    InvariantCulture) + ";0;0\r\n");
            SessionData session = Session(scenario);
            byte[] original = File.ReadAllBytes(_path);

            if (reject)
            {
                scenario.Adapter.DivergenceCondition = () =>
                    scenario.Adapter.Generators[
                        RegulationScenario.GeneratorNumber].SetVoltage
                            != initial;
            }

            var result = scenario.Service.Run(session, null,
                CancellationToken.None);

            double target = result.After.GetMode(
                RegulationScenario.GeneratorId, 1)!.SetVoltage!.Value;
            var records = new SmpSmzuCsvReader().Read(_path).Records;

            Assert.That(records.Single(record => record.StartHour <= 1
                && record.EndHour >= 1).Value1, Is.EqualTo(target));

            if (reject)
            {
                Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));
            }
            else
            {
                Assert.That(target, Is.LessThan(initial));
            }
        }

        /// <summary>
        /// Сохранение задания в последней строке не добавляет перевод
        /// строки в конец файла
        /// </summary>
        /// <param name="initial">Текст исходного напряжения с проверяемым
        /// десятичным разделителем</param>
        [TestCase("510")]
        [TestCase("510.0")]
        [TestCase("510,0")]
        public void Save_LastRecordWithoutNewlineKeepsItsEnding(string initial)
        {
            File.WriteAllText(_path, "01;1;24;6000;0;0;" + initial + ";0;0");
            SessionData session = Session(new RegulationScenario());
            Assert.That(_service.Save(session, 6000, 12, 520.25), Is.True);
            string saved = File.ReadAllText(_path);
            Assert.That(saved.EndsWith('\n'),
                Is.False);
            var records = new SmpSmzuCsvReader().Read(_path).Records;
            Assert.That(records, Has.Count.EqualTo(3));
            Assert.That(records[0].Value1, Is.EqualTo(510));
            Assert.That(records[1].Value1, Is.EqualTo(520.25));
            Assert.That(records[2].Value1, Is.EqualTo(510));
        }

        /// <summary>
        /// Дополняет исходный сеанс прочитанным smp_vzd.csv и привязкой
        /// генератора к узлу МТ
        /// </summary>
        /// <param name="scenario">Тестовая модель расчета</param>
        /// <returns>Сеанс с заданиями напряжения и привязкой генератора
        /// к узлу МТ</returns>
        private SessionData Session(RegulationScenario scenario)
        {
            SessionData source = scenario.CreateSession();

            return new SessionData(source.MegapointPath, source.SmpSmzuPath,
                source.SmpSmzuDocument, source.PowerSystems,
                source.ControlPoints, source.Devices, source.Schedule,
                source.InitialRegime,
                new System.Collections.Generic.Dictionary<int, int>
                {
                    [RegulationScenario.GeneratorId] =
                        RegulationScenario.GeneratorNode
                }, source.FixedDeviceHours, source.LoadedAt, source.Catalog,
                _path, new SmpSmzuCsvReader().Read(_path));
        }
    }
}
