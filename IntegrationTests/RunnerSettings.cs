using System;
using System.IO;
using System.Text.Json;

namespace VrdoPdg.IntegrationTests
{
    /// <summary>
    /// Пути к исходным данным и допуски повторяемости
    /// </summary>
    internal sealed class RunnerSettings
    {
        public string DatabasePath { get; set; } = string.Empty;
        public string HourlyLayoutPath { get; set; } = string.Empty;
        public string ApplicationSettingsPath { get; set; } = string.Empty;
        public string BarsRoot { get; set; } = string.Empty;
        public string WorkRoot { get; set; } = string.Empty;
        public double VoltageToleranceKv { get; set; } = 0.01;
        public double SetVoltageToleranceKv { get; set; } = 0.000001;
        public double ReactivePowerToleranceMvar { get; set; } = 0.01;

        /// <summary>
        /// Читает настройки; относительные пути идут от JSON
        /// </summary>
        public static RunnerSettings Read(string path)
        {
            path = Path.GetFullPath(path);
            var settings = JsonSerializer.Deserialize<RunnerSettings>(
                File.ReadAllText(path), new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true,
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                }) ?? throw new InvalidDataException("Пустые настройки.");

            string directory = Path.GetDirectoryName(path)!;
            settings.DatabasePath = Resolve(settings.DatabasePath,
                directory, nameof(DatabasePath), true);
            settings.HourlyLayoutPath = Resolve(settings.HourlyLayoutPath,
                directory, nameof(HourlyLayoutPath), true);
            settings.ApplicationSettingsPath = Resolve(
                settings.ApplicationSettingsPath, directory,
                nameof(ApplicationSettingsPath), false);
            settings.BarsRoot = Resolve(settings.BarsRoot,
                directory, nameof(BarsRoot), false);
            settings.WorkRoot = Resolve(settings.WorkRoot,
                directory, nameof(WorkRoot), true);

            foreach (double value in new[]
            {
                settings.VoltageToleranceKv,
                settings.SetVoltageToleranceKv,
                settings.ReactivePowerToleranceMvar
            })
            {
                if (!double.IsFinite(value) || value <= 0)
                {
                    throw new InvalidDataException(
                        "Допуски должны быть конечными и больше нуля.");
                }
            }
            foreach (string input in new[]
            {
                Path.GetDirectoryName(settings.DatabasePath)!,
                Path.GetDirectoryName(settings.HourlyLayoutPath)!,
                AppContext.BaseDirectory, settings.BarsRoot
            })
            {
                if (input.Length != 0 && (Contains(input, settings.WorkRoot)
                    || Contains(settings.WorkRoot, input)))
                {
                    throw new InvalidDataException(
                        "WorkRoot должен быть отдельным каталогом: " + input);
                }
            }
            return settings;
        }

        /// <summary>
        /// Сравнивает полные пути, учитывая границы каталогов
        /// </summary>
        public static bool Contains(string parent, string child)
        {
            parent = Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(parent));
            child = Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(child));
            StringComparison comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            return child.Equals(parent, comparison) || child.StartsWith(
                parent + Path.DirectorySeparatorChar, comparison);
        }

        private static string Resolve(string value, string directory,
            string name, bool required)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (required)
                {
                    throw new InvalidDataException("Не задан " + name);
                }
                return string.Empty;
            }
            return Path.GetFullPath(value, directory);
        }
    }
}
