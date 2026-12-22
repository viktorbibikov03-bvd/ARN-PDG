using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using VrdoPdg.Infrastructure.Bars;
using VrdoPdg.Model;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки выбранных МТ и CSV до загрузки и изменения исходных файлов
    /// </summary>
    [TestFixture]
    public sealed class ActualizationMacroFilesTests
    {
        /// <summary>
        /// Корневой каталог макроса
        /// </summary>
        private string _directory = string.Empty;

        /// <summary>
        /// Проверяемый файл макроса
        /// </summary>
        private string _macroPath = string.Empty;

        /// <summary>
        /// МТ текущих суток прогноза
        /// </summary>
        private string _megapointPath = string.Empty;

        /// <summary>
        /// Рабочий CSV текущих суток прогноза
        /// </summary>
        private string _topologyPath = string.Empty;

        /// <summary>
        /// Задания напряжения исходных суток СМЗУ
        /// </summary>
        private string _voltagePath = string.Empty;

        /// <summary>
        /// Создает рабочие пути макроса с разными датами прогноза и СМЗУ
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "vrdo_selection_" + Guid.NewGuid().ToString("N"), "Барс");

            _macroPath = Path.Combine(_directory, "Актуализация МТ ВРДО.rbs");

            Write(Path.Combine(_directory, "Macro", "Date", "tDATE.txt"),
                "051226\r\n");

            Write(Path.Combine(_directory, "Macro", "Date",
                "tDATE_smzu.txt"), "041226\r\n");

            Write(Path.Combine(_directory, "FilesRegim", "041226",
                "smzu_mega.mptsmz"));

            _voltagePath = Path.Combine(_directory, "FilesRegim", "041226",
                "smp_vzd.csv");

            Write(_voltagePath);

            Write(Path.Combine(_directory, "Source", "Vetvi_BMT_SMZU.bsmap"));

            Write(Path.Combine(_directory, "SHABLON",
                "мегаточка_смзу.mptsmz"));

            Write(Path.Combine(_directory, "SHABLON", "bsmap.bsmap"));

            CreateResultDay("051226");

            _megapointPath = Path.Combine(_directory, "Results", "051226",
                "smzu_mega_act.mptsmz");

            _topologyPath = Path.Combine(_directory, "Results", "051226",
                "BarsCSV", "smp_smzu.csv");

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            File.WriteAllText(_macroPath, "PATH_ROOT = \"" + _directory
                + "\"\r\n", Encoding.GetEncoding(1251));
        }

        /// <summary>
        /// Удаляет только файлы текущего теста
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            Directory.Delete(Path.GetDirectoryName(_directory)!, true);
        }

        /// <summary>
        /// Правильный комплект проходит проверку без изменения файлов
        /// </summary>
        [Test]
        public void ValidateSelection_CurrentFiles_DoesNotModifyFiles()
        {
            Dictionary<string, byte[]> before = Directory.GetFiles(
                _directory, "*", SearchOption.AllDirectories)
                    .ToDictionary(path => path, File.ReadAllBytes);

            Validate(_megapointPath, _topologyPath, _voltagePath);

            foreach (var file in before)
            {
                Assert.That(File.ReadAllBytes(file.Key),
                    Is.EqualTo(file.Value), file.Key);
            }
        }

        /// <summary>
        /// Файлы со скриншота отклоняются с указанием требуемого пути
        /// </summary>
        /// <param name="megapoint">Имя выбранной МТ</param>
        /// <param name="topology">Имя выбранного CSV</param>
        /// <param name="wrongMegapoint">Неверный файл — МТ</param>
        [TestCase("smzu_mega_before_Squash.mptsmz", "smp_smzu.csv", true)]
        [TestCase("smzu_mega_act.mptsmz", "wsum.csv", false)]
        public void ValidateSelection_WrongFileName_ReportsExpectedPath(
            string megapoint, string topology, bool wrongMegapoint)
        {
            string selectedMt = Path.Combine(
                Path.GetDirectoryName(_megapointPath)!, megapoint);
            string selectedCsv = Path.Combine(
                Path.GetDirectoryName(_topologyPath)!, topology);
            Write(selectedMt);
            Write(selectedCsv);

            VrdoException error = Assert.Throws<VrdoException>(() =>
                Validate(selectedMt, selectedCsv, _voltagePath))!;

            Assert.That(error.Details, Does.Contain(wrongMegapoint
                ? _megapointPath
                : _topologyPath));

            Assert.That(error.Details, Does.Contain(wrongMegapoint
                ? selectedMt
                : selectedCsv));
        }

        /// <summary>
        /// Правильное имя файла других суток также отклоняется
        /// </summary>
        /// <param name="megapoint">Проверяется МТ, иначе CSV</param>
        [TestCase(true)]
        [TestCase(false)]
        public void ValidateSelection_OtherDay_RejectsSameFileName(
            bool megapoint)
        {
            CreateResultDay("061226");
            string selected = megapoint
                ? Path.Combine(_directory, "Results", "061226",
                    "smzu_mega_act.mptsmz")
                : Path.Combine(_directory, "Results", "061226", "BarsCSV",
                    "smp_smzu.csv");

            Assert.Throws<VrdoException>(() => Validate(
                megapoint
                    ? selected
                    : _megapointPath,
                megapoint
                    ? _topologyPath
                    : selected,
                _voltagePath));
        }

        /// <summary>
        /// Автоматически найденный smp_vzd должен совпадать с путем макроса
        /// </summary>
        [Test]
        public void ValidateSelection_OtherSmzuDate_RejectsVoltageFile()
        {
            string selected = Path.Combine(_directory, "FilesRegim",
                "051226", "smp_vzd.csv");
            Write(selected);

            VrdoException error = Assert.Throws<VrdoException>(() =>
                Validate(_megapointPath, _topologyPath, selected))!;

            Assert.That(error.Details, Does.Contain(_voltagePath));
        }

        /// <summary>
        /// Исчезнувший после выбора файл выявляется до открытия МТ
        /// </summary>
        /// <param name="megapoint">Удаляется МТ, иначе CSV</param>
        [TestCase(true)]
        [TestCase(false)]
        public void ValidateSelection_DeletedFile_ReportsMissingFile(
            bool megapoint)
        {
            string selected = megapoint ? _megapointPath : _topologyPath;
            File.Delete(selected);

            VrdoException error = Assert.Throws<VrdoException>(() =>
                Validate(_megapointPath, _topologyPath, _voltagePath))!;

            Assert.That(error.Details, Is.EqualTo(selected));
        }

        /// <summary>
        /// Обязательное задание напряжения не пропускается при загрузке
        /// </summary>
        [Test]
        public void ValidateSelection_MissingVoltageSelection_RejectsFiles()
        {
            VrdoException error = Assert.Throws<VrdoException>(() =>
                Validate(_megapointPath, _topologyPath, null))!;

            Assert.That(error.Message, Is.EqualTo(
                "Загрузите smp_vzd.csv макроса"));
        }

        /// <summary>
        /// Дата перечитывается при подтверждении выбора файлов
        /// </summary>
        [Test]
        public void ValidateSelection_DateChanged_RejectsOldMegapoint()
        {
            CreateResultDay("061226");
            Write(Path.Combine(_directory, "Macro", "Date", "tDATE.txt"),
                "061226\r\n");

            VrdoException error = Assert.Throws<VrdoException>(() =>
                Validate(_megapointPath, _topologyPath, _voltagePath))!;

            Assert.That(error.Details, Does.Contain(Path.Combine(_directory,
                "Results", "061226", "smzu_mega_act.mptsmz")));
        }

        /// <summary>
        /// Эквивалентные полные пути не отклоняются из-за сегмента «..»
        /// </summary>
        [Test]
        public void ValidateSelection_EquivalentPath_NormalizesSegments()
        {
            string selected = Path.Combine(
                Path.GetDirectoryName(_megapointPath)!, "..", "051226",
                "smzu_mega_act.mptsmz");

            Assert.DoesNotThrow(() => Validate(selected, _topologyPath,
                _voltagePath));
        }

        /// <summary>
        /// Отсутствие макроса выявляется при чтении его рабочих путей
        /// </summary>
        [Test]
        public void Read_MissingMacro_ReportsMissingFile()
        {
            File.Delete(_macroPath);

            VrdoException error = Assert.Throws<VrdoException>(() =>
                ActualizationMacroFiles.Read(_macroPath))!;

            Assert.That(error.Details, Is.EqualTo(_macroPath));
        }

        /// <summary>
        /// Отсутствие входов макроса выявляется до запуска расчета
        /// </summary>
        [Test]
        public void Read_MissingDependency_ReportsMissingFile()
        {
            string path = Path.Combine(_directory, "SHABLON", "bsmap.bsmap");
            File.Delete(path);

            VrdoException error = Assert.Throws<VrdoException>(() =>
                ActualizationMacroFiles.Read(_macroPath))!;

            Assert.That(error.Details, Is.EqualTo(path));
        }

        /// <summary>
        /// Проверяет комплект файлов по текущим датам макроса
        /// </summary>
        /// <param name="megapoint">Выбранная МТ</param>
        /// <param name="topology">Выбранный CSV</param>
        /// <param name="voltage">Автоматически найденный smp_vzd</param>
        private void Validate(string megapoint, string topology,
            string? voltage)
        {
            ActualizationMacroFiles.Read(_macroPath).ValidateSelection(
                megapoint, topology, voltage);
        }

        /// <summary>
        /// Создает комплект входов и итоговую МТ суток
        /// </summary>
        /// <param name="day">Каталог суток прогноза</param>
        private void CreateResultDay(string day)
        {
            string result = Path.Combine(_directory, "Results", day);
            Write(Path.Combine(result, "smzu_mega_act.mptsmz"));

            foreach (string file in new[] { "pgen.csv", "genlm.csv",
                "pload.csv", "Смена параметров.csv", "smp_smzu.csv" })
            {
                Write(Path.Combine(result, "BarsCSV", file));
            }
        }

        /// <summary>
        /// Создает входной файл в собственном каталоге теста
        /// </summary>
        /// <param name="path">Путь к файлу</param>
        /// <param name="text">Содержимое файла</param>
        private static void Write(string path, string text = "input")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }
}
