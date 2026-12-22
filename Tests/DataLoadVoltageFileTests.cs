using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Model.SmpSmzu;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки загрузки smp_vzd.csv, ограничения заданий напряжения и
    /// обработки ошибок файла
    /// </summary>
    [TestFixture]
    public sealed class DataLoadVoltageFileTests
    {
        /// <summary>
        /// Изолированный временный каталог файлов текущего теста
        /// </summary>
        private string _root = string.Empty;

        /// <summary>
        /// Создает изолированные файлы и исходные данные для одного теста
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vrdo_load_" +
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        /// <summary>
        /// Освобождает ресурсы и удаляет временные файлы текущего теста
        /// </summary>
        [TearDown]
        public void TearDown() { Directory.Delete(_root, true); }

        /// <summary>
        /// Проверяет ограничение избыточного задания до 525 кВ с
        /// сохранением формата остальных данных CSV
        /// </summary>
        /// <param name="voltage">Проверяемое расчетное напряжение или
        /// задание напряжения, кВ</param>
        /// <param name="expected">Ожидаемое задание напряжения после
        /// ограничения, кВ</param>
        [TestCase(524d, 524d)]
        [TestCase(525d, 525d)]
        [TestCase(530.5, 525d)]
        public void Load_CapsOnlyExcessVoltageAndPreservesFormat(
            double voltage, double expected)
        {
            var scenario = new RegulationScenario();
            string mt = FilePath("input.mptsmz", "");
            string csv = FilePath("smp_smzu.csv", "");
            string vzd = FilePath("smp_vzd.csv", "' заметка\r\n" +
                "01;1;24;6000;0;0; " + voltage.ToString(
                    System.Globalization.CultureInfo.InvariantCulture) +
                " ;0;0;-1\r\n");
            var loader = Loader(scenario, new SmpSmzuCsvReader());
            var result = loader.Load(mt, csv, vzd);

            Assert.That(result.SmpVzdDocument!.Records.Single().Value1,
                Is.EqualTo(expected));
            Assert.That(result.IsSmpVzdNodeFixed(6000, 1), Is.True);
            Assert.That(result.IsSmpVzdNodeFixed(6000, 24), Is.True);
            Assert.That(
                new SmpSmzuCsvReader().Read(vzd).Records.Single().Value1,
                Is.EqualTo(expected));
            Assert.That(File.ReadAllText(vzd),
                Does.StartWith("' заметка\r\n").And.EndWith(" ;0;0;-1\r\n"));
            Assert.That(File.ReadAllBytes(vzd).Take(3),
                Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
        }

        /// <summary>
        /// Проверяет отклонение записи с неверным типом, адресом,
        /// дополнительными значениями или напряжением
        /// </summary>
        /// <param name="type">Код проверяемой записи CSV</param>
        /// <param name="node">Номер узла в тестовой МТ или записи CSV</param>
        /// <param name="second">Второе дополнительное значение записи CSV</param>
        /// <param name="third">Третье дополнительное значение записи CSV</param>
        /// <param name="voltage">Проверяемое расчетное напряжение или
        /// задание напряжения, кВ</param>
        [TestCase(20, 6000, 0, 0, 510d)]
        [TestCase(1, 0, 0, 0, 510d)]
        [TestCase(1, 6000, 1, 0, 510d)]
        [TestCase(1, 6000, 0, 1, 510d)]
        [TestCase(1, 6000, 0, 0, 0d)]
        [TestCase(1, 6000, 0, 0, null)]
        [TestCase(1, 6000, 0, 0, double.NaN)]
        [TestCase(1, 6000, 0, 0, double.PositiveInfinity)]
        public void Load_RejectsInvalidVoltageRecord(int type, int node,
            int second, int third, double? voltage)
        {
            string mt = FilePath("input.mptsmz", "");
            string csv = FilePath("smp_smzu.csv", "");
            string vzd = FilePath("smp_vzd.csv", "sentinel");
            var record = new SmpSmzuRecord(type, 1, 24, node, second, third,
                voltage, null, null, 1);
            var reader = DelegateProxy.For<ISmpSmzuCsvReader>((_, _) =>
                new SmpSmzuDocument(["sentinel"], [record],
                    "\n", new UTF8Encoding(false), null));

            Assert.Throws<DataFileException>(() => Loader(
                new RegulationScenario(), reader).Load(mt, csv, vzd));
            Assert.That(File.ReadAllText(vzd), Is.EqualTo("sentinel"));
        }

        /// <summary>
        /// Проверяет оборачивание неожиданного отказа чтения CSV с
        /// сохранением исходного исключения
        /// </summary>
        [Test]
        public void Load_UnexpectedVoltageReaderFailurePreservesCause()
        {
            var error = Assert.Throws<DataFileException>(() => Loader(
                new RegulationScenario(), new FailingSmpSmzuCsvReader()).Load(
                    FilePath("input.mptsmz", ""),
                    FilePath("smp_smzu.csv", ""),
                    FilePath("smp_vzd.csv", "")))!;

            Assert.That(error.InnerException,
                Is.TypeOf<InvalidOperationException>());
        }

        /// <summary>
        /// Проверяет использование первой строки файла даты как имени
        /// подкаталога исходных данных
        /// </summary>
        /// <param name="date">Содержимое первой строки файла даты,
        /// используемое как имя подкаталога</param>
        [TestCase("2026_12_14")]
        [TestCase(" 171226 ")]
        public void SourcePath_UsesFirstLineAsDirectory(string date)
        {
            string expected = FilePath(Path.Combine(date.Trim(),
                "smp_vzd.csv"), "");
            string source = FilePath("tDATE_smzu.txt", date + "\r\nignored");

            Assert.That(SourceFileValidator.GetSmpVzdPath(_root, source),
                Is.EqualTo(expected));
        }

        /// <summary>
        /// Проверяет запрет пустого или небезопасного имени
        /// подкаталога в файле даты
        /// </summary>
        /// <param name="date">Содержимое первой строки файла даты,
        /// используемое как имя подкаталога</param>
        [TestCase("")]
        [TestCase(".")]
        [TestCase("..")]
        [TestCase("../outside")]
        [TestCase("a\\b")]
        [TestCase("D:folder")]
        [TestCase("a?b")]
        public void SourcePath_RejectsUnsafeDate(string date)
        {
            Assert.Throws<DataFileException>(() => SourceFileValidator
                .GetSmpVzdPath(_root, FilePath("tDATE_smzu.txt", date)));
        }

        /// <summary>
        /// Проверяет отказ загрузки, если файл исчез между чтением и
        /// сохранением ограниченных заданий
        /// </summary>
        [Test]
        public void Load_VoltageFileDisappearsBeforeCappingDoesNotPublishSession()
        {
            var scenario = new RegulationScenario();
            string mt = FilePath("input.mptsmz", "");
            string csv = FilePath("smp_smzu.csv", "");
            string vzd = FilePath("smp_vzd.csv", "01;1;24;6000;0;0;530;0;0");
            var reader = DelegateProxy.For<ISmpSmzuCsvReader>((_, args) =>
            {
                string path = (string)args![0]!;
                var document = new SmpSmzuCsvReader().Read(path);

                if (path == vzd)
                {
                    File.Delete(path);
                }
                return document;
            });

            var error = Assert.Throws<DataFileException>(() => Loader(
                scenario, reader).Load(mt, csv, vzd))!;

            Assert.That(
                error.InnerException, Is.TypeOf<FileNotFoundException>());
            Assert.That(scenario.Repository.SavedVoltages, Is.Empty);
        }

        /// <summary>
        /// Создает сервис загрузки с тестовой МТ, репозиторием и заданным
        /// модулем чтения CSV
        /// </summary>
        /// <param name="scenario">Расчетный сценарий с подменой МТ,
        /// справочниками и протоколом</param>
        /// <param name="reader">Модуль чтения CSV, отказ которого
        /// контролируется тестом</param>
        /// <returns>Сервис загрузки с заданным модулем чтения и
        /// подмененными внешними зависимостями</returns>
        private static DataLoadService Loader(RegulationScenario scenario,
            ISmpSmzuCsvReader reader) => new(scenario.Adapter,
                scenario.Repository, new CkModel(), reader, scenario.Protocol,
                RegulationScenario.Observed);

        /// <summary>
        /// Создает файл в каталоге фикстуры и возвращает
        /// его полный путь
        /// </summary>
        /// <param name="name">Имя создаваемого тестового файла</param>
        /// <param name="text">Содержимое создаваемого файла</param>
        /// <returns>Полный путь к созданному тестовому файлу</returns>
        private string FilePath(string name, string text)
        {
            string path = Path.Combine(_root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text, new UTF8Encoding(true));
            return path;
        }
    }
}
