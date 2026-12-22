using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using VrdoPdg.Model;

namespace VrdoPdg.Infrastructure.Bars
{
    /// <summary>
    /// Рабочие пути макроса "Актуализация МТ" и проверка выбранных файлов
    /// перед загрузкой исходных данных.
    /// </summary>
    public sealed partial class ActualizationMacroFiles
    {
        /// <summary>
        /// Разделители, недопустимые в имени рабочего подкаталога
        /// </summary>
        private static readonly SearchValues<char> _dateSeparators =
            SearchValues.Create("/\\:");

        /// <summary>
        /// Создает проверенный набор рабочих путей.
        /// </summary>
        /// <param name="topologyPath">CSV команды в рабочем
        /// каталоге расчета Барс-МДП</param>
        /// <param name="voltagePath">Задания напряжений
        /// исходной мегаточки СМЗУ</param>
        /// <param name="megapointPath">Итоговая мегаточка макроса</param>
        private ActualizationMacroFiles(string topologyPath,
            string voltagePath, string megapointPath)
        {
            TopologyPath = topologyPath;
            VoltagePath = voltagePath;
            MegapointPath = megapointPath;
        }

        /// <summary>
        /// Путь к smp_smzu.csv
        /// </summary>
        internal string TopologyPath { get; }

        /// <summary>
        /// Путь к smp_vzd.csv
        /// </summary>
        internal string VoltagePath { get; }

        /// <summary>
        /// Путь к МТ smzu_mega_act.mptsmz
        /// </summary>
        internal string MegapointPath { get; }

        /// <summary>
        /// Читает PATH_ROOT и файлы дат, проверяет обязательные входы.
        /// </summary>
        /// <param name="macroPath">Путь к макросу;
        /// <c>null</c> — макрос в каталоге Macro приложения</param>
        /// <returns>Проверенные рабочие пути макроса</returns>
        public static ActualizationMacroFiles Read(string? macroPath = null)
        {
            macroPath ??= Path.Combine(AppContext.BaseDirectory, "Macro",
                RastrFinalActualization.MacroFileName);
            RequireFile(macroPath);
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            string source = File.ReadAllText(macroPath,
                Encoding.GetEncoding(1251));

            Match match = PathRootRegex().Match(source);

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
            string smzuDate = ReadDate(Path.Combine(dates, "tDATE_smzu.txt"));
            string input = Path.Combine(root, "FilesRegim", smzuDate);
            string output = Path.Combine(root, "Results", date);
            string csv = Path.Combine(output, "BarsCSV");
            string templates = Path.Combine(root, "SHABLON");

            RequireFile(Path.Combine(input, "smzu_mega.mptsmz"));
            RequireFile(Path.Combine(root, "Source", "Vetvi_BMT_SMZU.bsmap"));
            RequireFile(Path.Combine(templates, "мегаточка_смзу.mptsmz"));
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
        /// Проверяет МТ и CSV при подтверждении выбора исходных данных.
        /// МТ должна быть итоговой мегаточкой актуализации текущих суток,
        /// CSV — рабочими файлами того же макроса.
        /// </summary>
        /// <param name="megapointPath">Выбранная мегаточка.</param>
        /// <param name="topologyPath">Выбранный smp_smzu.csv.</param>
        /// <param name="voltagePath">Автоматически найденный smp_vzd.csv.
        /// </param>
        public void ValidateSelection(string megapointPath,
            string topologyPath, string? voltagePath)
        {
            RequireSamePath(megapointPath, MegapointPath,
                "Загруженная МТ отличается от рабочей МТ макроса");
            RequireFile(MegapointPath);
            ValidateSelection(topologyPath, voltagePath);
        }

        /// <summary>
        /// Проверяет, что выбранные CSV совпадают с входами макроса.
        /// </summary>
        /// <param name="topologyPath">smp_smzu.csv</param>
        /// <param name="voltagePath">smp_vzd.csv</param>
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
                    VoltagePath + "; макрос использует его при актуализации");
            }
        }

        /// <summary>
        /// Сравнивает полные пути, исключая выбор файлов других суток.
        /// </summary>
        /// <param name="selected">Путь, выбранный
        /// пользователем при загрузке</param>
        /// <param name="expected">Путь, который определяет макрос</param>
        /// <param name="message">Сообщение при несовпадении путей.</param>
        private static void RequireSamePath(string selected,
            string expected, string message =
                "Загруженный CSV отличается от входа макроса")
        {
            if (!string.Equals(Path.GetFullPath(selected),
                Path.GetFullPath(expected),
                StringComparison.OrdinalIgnoreCase))
            {
                throw new VrdoException(message,
                    "Загружен: " + selected + Environment.NewLine +
                    "Загрузите файл: " + expected);
            }
        }

        /// <summary>
        /// Читает первую строку даты как имя рабочего подкаталога.
        /// </summary>
        /// <param name="path">Файл даты, используемый макросом Барс-МДП</param>
        /// <returns>Непустое имя подкаталога без разделителей пути</returns>
        private static string ReadDate(string path)
        {
            RequireFile(path);
            using var reader = new StreamReader(path);
            string date = reader.ReadLine() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(date) || date != date.Trim() ||
                date == "." || date == ".." ||
                date.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                date.AsSpan().IndexOfAny(_dateSeparators) >= 0)
            {
                throw new VrdoException("Некорректная дата макроса", path);
            }

            return date;
        }

        /// <summary>
        /// Проверяет входной файл до изменения рабочего CSV.
        /// </summary>
        /// <param name="path">Обязательный файл штатного макроса</param>
        private static void RequireFile(string path)
        {
            if (!File.Exists(path))
            {
                throw new VrdoException("Не найден файл для макроса", path);
            }
        }

        /// <summary>
        /// Находит значение PATH_ROOT в тексте штатного макроса
        /// </summary>
        [GeneratedRegex("(?im)^\\s*PATH_ROOT\\s*=\\s*\"([^\"]+)\"\\s*$", RegexOptions.None, "")]
        private static partial Regex PathRootRegex();
    }
}
