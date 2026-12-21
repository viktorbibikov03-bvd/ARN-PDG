using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace VrdoPdg.IntegrationTests
{
    /// <summary>
    /// Снимок входов и отдельные рабочие каталоги проверок
    /// </summary>
    internal sealed class TestWorkspace : IDisposable
    {
        public RunnerSettings Settings { get; }
        public string DirectoryPath { get; }
        private readonly string _baseline;
        private string? _date;
        private string? _smzuDate;

        public TestWorkspace(RunnerSettings settings)
        {
            Settings = settings;
            RejectLinks(settings.WorkRoot);
            Directory.CreateDirectory(settings.WorkRoot);
            DirectoryPath = Path.Combine(settings.WorkRoot,
                DateTime.Now.ToString("yyyyMMdd_HHmmss",
                    CultureInfo.InvariantCulture) + "_" +
                Guid.NewGuid().ToString("N"));
            _baseline = Path.Combine(DirectoryPath, "baseline");
            Directory.CreateDirectory(_baseline);

            BackupDatabase(settings.DatabasePath,
                Path.Combine(_baseline, "VrdoPdg.db"));

            CopyFile(settings.HourlyLayoutPath,
                Path.Combine(_baseline, "hourly-layout.json"));
        }

        /// <summary>
        /// Копирует БД и JSON независимо для каждой проверки
        /// </summary>
        public string CreateCase(string name)
        {
            string directory = Path.Combine(DirectoryPath, name);
            Directory.CreateDirectory(directory);
            BackupDatabase(Path.Combine(_baseline, "VrdoPdg.db"),
                Path.Combine(directory, "VrdoPdg.db"));
            CopyFile(Path.Combine(_baseline, "hourly-layout.json"),
                Path.Combine(directory, "hourly-layout.json"));

            return directory;
        }

        /// <summary>
        /// Сохраняет согласованный снимок SQLite, включая WAL
        /// </summary>
        public static void BackupDatabase(string source, string destination)
        {
            RejectLinks(source);

            if (!File.Exists(source))
            {
                throw new FileNotFoundException("Не найдена БД", source);
            }

            using var input = new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = source,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString());
            using var output = new SqliteConnection(
                new SqliteConnectionStringBuilder
                {
                    DataSource = destination,
                    Pooling = false
                }.ToString());
            input.Open();
            output.Open();
            input.BackupDatabase(output);
        }

        /// <summary>
        /// Фиксирует входы Барс один раз для всего запуска
        /// </summary>
        public void CaptureBars()
        {
            if (_date != null)
            {
                return;
            }

            string root = Settings.BarsRoot;

            if (root.Length == 0)
            {
                throw new InvalidDataException("Не задан BarsRoot.");
            }

            if (RunnerSettings.Contains(root, AppContext.BaseDirectory)
                || File.Exists(Path.Combine(AppContext.BaseDirectory,
                    "VrdoPdg.exe"))
                || File.Exists(Path.Combine(AppContext.BaseDirectory,
                    "View.exe")))
            {
                throw new InvalidDataException(
                    "Расположите раннер отдельно от приложения и Барс.");
            }

            string bars = Path.Combine(_baseline, "BarsMDP");
            string dates = Path.Combine("Macro", "Date");

            foreach (string file in new[] { "tDATE.txt", "tDATE_smzu.txt" })
            {
                CopyFile(Path.Combine(root, dates, file),
                    Path.Combine(bars, dates, file));
            }

            string date = ReadDate(Path.Combine(bars, dates, "tDATE.txt"));
            string smzuDate = ReadDate(Path.Combine(bars, dates,
                "tDATE_smzu.txt"));

            CopyTree(Path.Combine(root, "SHABLON"),
                Path.Combine(bars, "SHABLON"));
            CopyFile(Path.Combine(root, "Source", "Vetvi_BMT_SMZU.bsmap"),
                Path.Combine(bars, "Source", "Vetvi_BMT_SMZU.bsmap"));
            CopyTree(Path.Combine(root, "FilesRegim", smzuDate),
                Path.Combine(bars, "FilesRegim", smzuDate));
            CopyTree(Path.Combine(root, "Results", date, "BarsCSV"),
                Path.Combine(bars, "Results", date, "BarsCSV"));
            CopyFile(Path.Combine(root, "Results", date,
                "smzu_mega_act.mptsmz"), Path.Combine(bars, "Results", date,
                    "smzu_mega_act.mptsmz"));

            TestRun.WriteJson(Path.Combine(DirectoryPath, "inputs.json"),
                Directory.GetFiles(_baseline, "*",
                    SearchOption.AllDirectories)
                    .OrderBy(file => file, StringComparer.Ordinal).Select(
                        file => new
                        {
                            File = Path.GetRelativePath(_baseline, file),
                            Sha256 = Hash(file)
                        }).ToArray());

            _date = date;
            _smzuDate = smzuDate;
        }

        /// <summary>
        /// Возвращает копии входов и направляет макрос туда
        /// </summary>
        public (string Directory, string Mt, string Csv, string Vzd)
            CreateBarsCase(string name)
        {
            CaptureBars();
            string directory = CreateCase(name);
            string bars = Path.Combine(directory, "BarsMDP");
            CopyTree(Path.Combine(_baseline, "BarsMDP"), bars);
            InstallMacro(bars);

            return (directory,
                Path.Combine(bars, "Results", _date!,
                    "smzu_mega_act.mptsmz"),
                Path.Combine(bars, "Results", _date!, "BarsCSV",
                    "smp_smzu.csv"),
                Path.Combine(bars, "FilesRegim", _smzuDate!, "smp_vzd.csv"));
        }

        /// <summary>
        /// Встраиваемый штатный макрос меняет только PATH_ROOT
        /// </summary>
        private static void InstallMacro(string root)
        {
            using Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream(
                    "VrdoPdg.IntegrationTests.Actualization.rbs")!;

            var encoding = Encoding.GetEncoding(1251,
                EncoderFallback.ExceptionFallback,
                DecoderFallback.ExceptionFallback);

            using var reader = new StreamReader(stream, encoding);

            string text = reader.ReadToEnd();
            var pattern = new Regex(
                "(?im)^\\s*PATH_ROOT\\s*=\\s*\"[^\"]+\"\\s*$");

            TestRun.Require(pattern.Matches(text).Count == 1,
                "В макросе ожидается одно присваивание PATH_ROOT.");

            TestRun.Require(!root.Contains('"'),
                "Каталог теста не должен содержать кавычки.");

            text = pattern.Replace(text, _ => "PATH_ROOT = \"" +
                Path.TrimEndingDirectorySeparator(root) + "\\\"");

            byte[] content = encoding.GetBytes(text);
            string directory = Path.Combine(AppContext.BaseDirectory,
                "Macro");

            RejectLinks(directory);
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "Актуализация МТ ВРДО.rbs");
            RejectLinks(path);
            File.WriteAllBytes(path, content);
        }

        public static string Hash(string path)
        {
            using var stream = File.OpenRead(path);

            return Convert.ToHexString(SHA256.HashData(stream));
        }

        public static string ReadDate(string path)
        {
            string text = File.ReadLines(path).FirstOrDefault() ?? "";
            TestRun.Require(Regex.IsMatch(text, "^[0-9]{6}$")
                && DateTime.TryParseExact(text, "ddMMyy",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                "Ожидается дата ddMMyy в первой строке " + path);

            return text;
        }

        private static void CopyFile(string source, string destination)
        {
            RejectLinks(source);
            RejectLinks(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var input = new FileStream(source, FileMode.Open,
                FileAccess.Read, FileShare.Read);
            using var output = new FileStream(destination, FileMode.CreateNew,
                FileAccess.Write, FileShare.None);
            input.CopyTo(output);
        }

        private static void CopyTree(string source, string destination)
        {
            RejectLinks(source);
            Directory.CreateDirectory(destination);

            foreach (string file in Directory.GetFiles(source))
            {
                CopyFile(file, Path.Combine(destination,
                    Path.GetFileName(file)));
            }

            foreach (string child in Directory.GetDirectories(source))
            {
                CopyTree(child, Path.Combine(destination,
                    Path.GetFileName(child)));
            }
        }

        /// <summary>
        /// Не допускает выход через символьные ссылки и junction
        /// </summary>
        private static void RejectLinks(string path)
        {
            for (string? current = Path.GetFullPath(path); current != null;
                current = Path.GetDirectoryName(current))
            {
                if ((File.Exists(current) || Directory.Exists(current))
                    && (File.GetAttributes(current)
                        & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException(
                        "Не допускается ссылка или junction: " + current);
                }
            }
        }

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
        }
    }
}
