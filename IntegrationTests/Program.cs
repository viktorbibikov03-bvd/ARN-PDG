using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace VrdoPdg.IntegrationTests
{
    /// <summary>
    /// Последовательный STA-раннер без зависимости от testhost
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            string suite = "storage";
            string config = "integration.settings.json";
            try
            {
                for (int index = 0; index < args.Length; index++)
                {
                    if (args[index] == "--help" || args[index] == "--list")
                    {
                        Console.WriteLine(
                            "VrdoPdg.IntegrationTests.exe --config FILE " +
                            "--suite storage|api|bars|full|repeat|all\n" +
                            "storage: SQLite + JSON + CSV; " +
                            "api: Public API;\n" +
                            "bars: чтение МТ; full: ВРДО + актуализация;\n" +
                            "repeat: два независимых полных расчета;\n" +
                            "all: storage + api + bars + repeat.\n" +
                            "По умолчанию: storage, интеграция с Барс " +
                            "выполняется только в Windows.");
                        return 0;
                    }
                    string option = args[index];
                    if ((option != "--suite" && option != "--config")
                        || ++index == args.Length)
                    {
                        throw new ArgumentException(
                            "Неизвестный или неполный аргумент: " + option);
                    }
                    if (option == "--suite")
                    {
                        suite = args[index];
                    }
                    else
                    {
                        config = args[index];
                    }
                }
                if (!new[] { "storage", "api", "bars", "full",
                    "repeat", "all" }.Contains(suite))
                {
                    throw new ArgumentException(
                        "Неизвестный набор: " + suite);
                }

                using var processLock = new FileStream(Path.Combine(
                    AppContext.BaseDirectory, ".integration.lock"),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite,
                    FileShare.None);
                var settings = RunnerSettings.Read(config);
                using var workspace = new TestWorkspace(settings);
                var run = new TestRun(workspace.DirectoryPath, suite);
                Console.WriteLine("Отчеты: " + workspace.DirectoryPath);

                if (suite == "storage" || suite == "all")
                {
                    StorageChecks.Run(workspace, run);
                }
                if (suite == "api" || suite == "all")
                {
                    run.Check("Public API: графики на 24 часа",
                        () => ExternalChecks.CheckApi(workspace));
                }
                if (suite == "bars" || suite == "full" ||
                    suite == "repeat" || suite == "all")
                {
                    if (!OperatingSystem.IsWindows())
                    {
                        run.Check("Барс: обязательные условия", () =>
                            throw new InvalidOperationException(
                                "Для ASTRALib требуется Windows."));
                    }
                    else
                    {
                        ExternalChecks.RunBars(workspace, run, suite);
                    }
                }
                run.Complete();

                return run.Failed ? 1 : 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Не удалось запустить тесты: " +
                    error.Message);
                return 2;
            }
            finally
            {
                SqliteConnection.ClearAllPools();
            }
        }
    }

    /// <summary>
    /// Независимые результаты проверок и машиночитаемый отчет
    /// </summary>
    internal sealed class TestRun
    {
        private readonly string _directory;
        private readonly string _suite;
        private readonly DateTime _started = DateTime.UtcNow;
        private readonly List<object> _results = new List<object>();
        private bool _completed;
        public bool Failed { get; private set; }

        public TestRun(string directory, string suite)
        {
            _directory = directory;
            _suite = suite;
        }

        public void Check(string name, Action check)
        {
            Console.WriteLine("RUN  " + name);
            var timer = Stopwatch.StartNew();
            string? error = null;
            try
            {
                check();
            }
            catch (Exception exception)
            {
                Failed = true;
                error = exception.ToString();
            }
            _results.Add(new
            {
                Name = name,
                Status = error == null ? "Passed" : "Failed",
                ElapsedSeconds = timer.Elapsed.TotalSeconds,
                Error = error
            });
            Console.WriteLine((error == null ? "PASS " : "FAIL ") + name);
            if (error != null)
            {
                Console.Error.WriteLine(error);
            }
            Save();
        }

        public void Save()
        {
            WriteJson(Path.Combine(_directory, "report.json"), new
            {
                Suite = _suite,
                StartedUtc = _started,
                UpdatedUtc = DateTime.UtcNow,
                ProcessArchitecture = RuntimeInformation.ProcessArchitecture
                    .ToString(),
                Runtime = RuntimeInformation.FrameworkDescription,
                Completed = _completed,
                Passed = _completed && !Failed && _results.Count != 0,
                Results = _results
            });
        }

        public void Complete()
        {
            _completed = true;
            Save();
        }

        public static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        public static void WriteJson(string path, object value)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(value,
                new JsonSerializerOptions { WriteIndented = true }),
                new UTF8Encoding(false));
        }
    }
}
