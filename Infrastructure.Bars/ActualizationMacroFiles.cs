using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

using VrdoPdg.Model;

namespace VrdoPdg.Infrastructure.Bars
{
    /// <summary>
    /// Рабочие пути штатного макроса, определенные его PATH_ROOT и датами.
    /// Проверка не создает каталогов и не меняет исходные данные.
    /// </summary>
    internal sealed class ActualizationMacroFiles
    {
        /// <summary>
        /// Создает проверенный набор рабочих путей.
        /// </summary>
        /// <param name="topologyPath">
        /// CSV команд в рабочем каталоге расчета Барс-МДП.
        /// </param>
        /// <param name="voltagePath">
        /// Задания напряжений исходной мегаточки СМЗУ.
        /// </param>
        /// <param name="megapointPath">
        /// Итоговая мегаточка штатного макроса.
        /// </param>
        private ActualizationMacroFiles(string topologyPath,
            string voltagePath, string megapointPath)
        {
            TopologyPath = topologyPath;
            VoltagePath = voltagePath;
            MegapointPath = megapointPath;
        }

        /// <summary>
        /// Путь к CSV, в который записываются воздействия ВРДО.
        /// </summary>
        internal string TopologyPath { get; }

        /// <summary>
        /// Путь к smp_vzd.csv, который читает штатный макрос.
        /// </summary>
        internal string VoltagePath { get; }

        /// <summary>
        /// Путь к МТ, которую макрос сохраняет после актуализации.
        /// </summary>
        internal string MegapointPath { get; }

        /// <summary>
        /// Читает PATH_ROOT и файлы дат, проверяет обязательные входы.
        /// </summary>
        /// <param name="macroPath">
        /// Путь к штатному макросу без открытия Excel.
        /// </param>
        /// <returns>
        /// Проверенные рабочие пути макроса.
        /// </returns>
        internal static ActualizationMacroFiles Read(string macroPath)
        {
            RequireFile(macroPath);
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            string source = File.ReadAllText(macroPath,
                Encoding.GetEncoding(1251));
            Match match = Regex.Match(source,
                "(?im)^\\s*PATH_ROOT\\s*=\\s*\"([^\"]+)\"\\s*$");
            if (!match.Success)
            {
                throw new VrdoException("Не определен PATH_ROOT макроса",
                    macroPath);
            }

            string root = match.Groups[1].Value;
            if (!Path.IsPathFullyQualified(root))
            {
                throw new VrdoException("PATH_ROOT должен быть абсолютным",
                    root);
            }

            string dates = Path.Combine(root, "Macro", "Date");
            string date = ReadDate(Path.Combine(dates, "tDATE.txt"));
            string smzuDate = ReadDate(Path.Combine(dates,
                "tDATE_smzu.txt"));
            string input = Path.Combine(root, "FilesRegim", smzuDate);
            string output = Path.Combine(root, "Results", date);
            string csv = Path.Combine(output, "BarsCSV");
            string templates = Path.Combine(root, "SHABLON");
            RequireFile(Path.Combine(input, "smzu_mega.mptsmz"));
            RequireFile(Path.Combine(root, "Source",
                "Vetvi_BMT_SMZU.bsmap"));
            RequireFile(Path.Combine(templates,
                "мегаточка_смзу.mptsmz"));
            RequireFile(Path.Combine(templates, "bsmap.bsmap"));
            foreach (string file in new[]
            {
                "pgen.csv", "genlm.csv", "pload.csv",
                "Смена параметров.csv", "smp_smzu.csv"
            })
            {
                RequireFile(Path.Combine(csv, file));
            }

            return new ActualizationMacroFiles(
                Path.Combine(csv, "smp_smzu.csv"),
                Path.Combine(input, "smp_vzd.csv"),
                Path.Combine(output, "smzu_mega_act.mptsmz"));
        }

        /// <summary>
        /// Проверяет, что выбранные CSV совпадают с входами макроса.
        /// </summary>
        /// <param name="topologyPath">
        /// CSV состояния СКРМ, загруженный пользователем.
        /// </param>
        /// <param name="voltagePath">
        /// CSV заданий напряжения, загруженный пользователем.
        /// </param>
        internal void ValidateSelection(string topologyPath,
            string? voltagePath)
        {
            RequireSamePath(topologyPath, TopologyPath);
            if (!string.IsNullOrWhiteSpace(voltagePath))
            {
                RequireSamePath(voltagePath, VoltagePath);
                RequireFile(VoltagePath);
            }
            else if (File.Exists(VoltagePath))
            {
                throw new VrdoException("Загрузите smp_vzd.csv макроса",
                    VoltagePath
                    + "; макрос использует его при актуализации.");
            }
        }

        /// <summary>
        /// Сравнивает полные пути, исключая выбор CSV других суток.
        /// </summary>
        /// <param name="selected">
        /// Путь, выбранный пользователем при загрузке.
        /// </param>
        /// <param name="expected">
        /// Путь, который вычисляет штатный макрос.
        /// </param>
        private static void RequireSamePath(string selected,
            string expected)
        {
            if (!string.Equals(Path.GetFullPath(selected),
                Path.GetFullPath(expected),
                StringComparison.OrdinalIgnoreCase))
            {
                throw new VrdoException(
                    "Загруженный CSV отличается от входа макроса",
                    "Загружен: " + selected + Environment.NewLine
                    + "Загрузите файл: " + expected);
            }
        }

        /// <summary>
        /// Читает первую строку даты как имя рабочего подкаталога.
        /// </summary>
        /// <param name="path">
        /// Файл даты, используемый штатным макросом Барс-МДП.
        /// </param>
        /// <returns>
        /// Непустое имя подкаталога без разделителей пути.
        /// </returns>
        private static string ReadDate(string path)
        {
            RequireFile(path);
            using var reader = new StreamReader(path);
            string date = reader.ReadLine() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(date) || date != date.Trim()
                || date == "." || date == ".."
                || date.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || date.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
            {
                throw new VrdoException("Некорректная дата макроса", path);
            }

            return date;
        }

        /// <summary>
        /// Проверяет входной файл до изменения рабочего CSV.
        /// </summary>
        /// <param name="path">
        /// Обязательный файл штатного макроса.
        /// </param>
        private static void RequireFile(string path)
        {
            if (!File.Exists(path))
            {
                throw new VrdoException("Не найден файл для макроса",
                    path);
            }
        }
    }
}
