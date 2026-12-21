using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using VrdoPdg.Infrastructure;
using VrdoPdg.Infrastructure.Bars;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Schedules;
using VrdoPdg.Model.Services;
using VrdoPdg.View.Layout;

namespace VrdoPdg.IntegrationTests
{
    /// <summary>
    /// Реальные Public API, COM и полный цикл актуализации
    /// </summary>
    internal static class ExternalChecks
    {
        public static void CheckApi(TestWorkspace workspace)
        {
            string directory = workspace.CreateCase("api");
            var protocol = new CalculationProtocol();

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(
                    workspace.Settings.ApplicationSettingsPath),
                    new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true
                    });
                var settings = document.RootElement.GetProperty("PublicApi")
                    .Deserialize<PublicApiSettings>(new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    }) ?? throw new InvalidDataException(
                        "Не заполнен раздел PublicApi.");

                TestRun.Require(settings.Enabled, "Public API отключен.");
                settings.Validate();
                var repository = Repository(directory);
                var points = repository.GetControlPoints();

                var expected = points.Where(point =>
                    settings.ControlPointMap.Keys.Contains(point.Name,
                        StringComparer.OrdinalIgnoreCase)).ToArray();

                TestRun.Require(expected.Length > 0,
                    "КП из ControlPointMap не найдены в БД.");

                if (!Path.IsPathFullyQualified(settings.ScheduleDateFile))
                {
                    settings.ScheduleDateFile = Path.GetFullPath(
                        settings.ScheduleDateFile, Path.GetDirectoryName(
                            workspace.Settings.ApplicationSettingsPath)!);
                }

                using var model = new PublicApiCkModel(settings, protocol);

                DateTime date = model.GetScheduleDate()
                    ?? throw new InvalidDataException(
                        "Не определена дата ПДГ.");

                var bounds = model.GetVoltageSchedule(points, date);
                TestRun.WriteJson(Path.Combine(directory, "schedules.json"),
                    new
                    {
                        Date = date,
                        Expected = expected.Select(p => p.Name),
                        Bounds = bounds
                    });

                ValidateBounds(expected, bounds);
                TestRun.Require(bounds.All(item => item.ScheduleDate == date),
                    "API вернул графики для другой даты.");

                Console.WriteLine("API: КП " + expected.Length + "; дата "
                    + date.ToString("yyyy-MM-dd",
                        CultureInfo.InvariantCulture));
            }
            finally
            {
                SaveProtocol(directory, protocol);
            }
        }

        [SupportedOSPlatform("windows")]
        public static void RunBars(TestWorkspace workspace, TestRun run,
            string suite)
        {
            bool ready = false;
            run.Check("Барс: снимок входных файлов", () =>
            {
                workspace.CaptureBars();
                ready = true;
            });

            if (!ready)
            {
                return;
            }

            if (suite == "bars" || suite == "all")
            {
                run.Check("ASTRALib: чтение 24 сохраненных часов МТ", () =>
                    CheckMegapoint(workspace));
            }

            if (suite == "full" || suite == "repeat" || suite == "all")
            {
                CalculationResult? first = null;
                run.Check("ВРДО и макрос: полный цикл 1", () =>
                    first = Calculate(workspace, "calculation-1"));

                if (first != null)
                {
                    run.Check("Качество: границы после актуализации 1", () =>
                        CheckQuality(first));
                }

                if (suite == "repeat" || suite == "all")
                {
                    CalculationResult? second = null;
                    run.Check("ВРДО и макрос: полный цикл 2", () =>
                        second = Calculate(workspace, "calculation-2"));

                    if (second != null)
                    {
                        run.Check("Качество: границы после актуализации 2",
                            () => CheckQuality(second));
                    }
                    run.Check("Повторяемость: одинаковые входы и результаты",
                        () =>
                    {
                        TestRun.Require(first != null && second != null,
                            "Один из расчетов не завершился.");
                        var differences = new List<string>();
                        Compare(first!.Before, second!.Before,
                            workspace.Settings, "До", differences);
                        Compare(first.After, second.After,
                            workspace.Settings, "После", differences);
                        TestRun.WriteJson(Path.Combine(
                            workspace.DirectoryPath, "differences.json"),
                                differences);
                        TestRun.Require(differences.Count == 0,
                            "Расчеты отличаются; differences.json: "
                                + differences.Count + " различий.");
                    });
                }
            }
        }

        [SupportedOSPlatform("windows")]
        private static void CheckMegapoint(TestWorkspace workspace)
        {
            var files = workspace.CreateBarsCase("bars-read");

            ActualizationMacroFiles.Read().ValidateSelection(files.Mt,
                files.Csv, files.Vzd);

            using var adapter = new RastrAdapter();
            adapter.Open(files.Mt);
            var catalog = adapter.ReadCatalog();
            var points = Repository(files.Directory).GetControlPoints();

            var nodes = points.SelectMany(point => point.Nodes)
                .Select(node => node.Number).Distinct().ToArray();

            ValidateCatalog(catalog, points);
            TestRun.Require(nodes.Length > 0
                && nodes.Any(node => catalog.GetNodeName(node) != null),
                "Узлы КП не найдены в МТ.");
            var readings = new List<object>();

            for (int hour = 1; hour <= 24; hour++)
            {
                TestRun.Require(adapter.ReadSavedHour(hour),
                    "Не прочитан час " + hour);
                int count = 0;

                foreach (int node in nodes)
                {
                    double? voltage = adapter.GetNodeVoltage(node);

                    if (voltage.HasValue)
                    {
                        TestRun.Require(double.IsFinite(voltage.Value)
                            && voltage > 0, "Неверное напряжение в МТ.");
                        count++;
                    }
                    readings.Add(new { Node = node, Hour = hour,
                        Voltage = voltage });
                }
                TestRun.Require(count > 0,
                    "Нет напряжений КП, час " + hour);
            }
            TestRun.WriteJson(Path.Combine(files.Directory, "voltages.json"),
                readings);
        }

        [SupportedOSPlatform("windows")]
        private static CalculationResult Calculate(TestWorkspace workspace,
            string name)
        {
            var files = workspace.CreateBarsCase(name);
            var protocol = new CalculationProtocol();

            try
            {
                ActualizationMacroFiles.Read().ValidateSelection(files.Mt,
                    files.Csv, files.Vzd);
                var repository = Repository(files.Directory);
                repository.CheckDatabase();

                var observed = HourlyLayout.Parse(new HourlyLayoutStorage(
                    Path.Combine(files.Directory, "hourly-layout.json"))
                        .Read()).GetObservedObjects();

                using var adapter = new RastrAdapter();
                DateTime date = DateTime.ParseExact(Path.GetFileName(
                    Path.GetDirectoryName(files.Mt)!), "ddMMyy",
                    CultureInfo.InvariantCulture);

                var loader = new DataLoadService(adapter, repository,
                    new SavedScheduleSource(date), new SmpSmzuCsvReader(),
                    protocol, observed);

                SessionData session = loader.Load(files.Mt, files.Csv,
                    files.Vzd);

                ValidateCatalog(session.Catalog, session.ControlPoints);
                var points = session.ControlPoints.Where(point =>
                    point.MainNode != null).ToArray();

                var bounds = points.SelectMany(point =>
                    Enumerable.Range(1, 24).Select(hour =>
                        session.Schedule.GetBounds(point.Id, hour)))
                            .OfType<VoltageBounds>().ToArray();

                TestRun.WriteJson(Path.Combine(files.Directory,
                    "schedules.json"), new
                    {
                        Date = date,
                        Bounds = bounds
                    });

                ValidateBounds(points, bounds);
                var archive = new CalculationArchiveService();
                var final = new FinalActualizationService(adapter,
                    new SmpSmzuCsvWriter(), protocol, observed);
                var service = new VoltageRegulationService(adapter,
                    repository, archive, protocol, observed,
                    new SmpVzdCsvWriter(), final);

                CalculationResult result = service.Run(session, null,
                    CancellationToken.None);

                TestRun.WriteJson(Path.Combine(files.Directory,
                    "result.json"), new
                    {
                        result.StartedAt,
                        result.FinishedAt,
                        ElapsedSeconds = (result.FinishedAt
                            - result.StartedAt).TotalSeconds,
                        result.ActualizedMegapointPath,
                        result.ActualizationCsvPath,
                        Before = new
                        {
                            result.Before.Voltages,
                            result.Before.Modes
                        },
                        After = new
                        {
                            result.After.Voltages,
                            result.After.Modes
                        },
                        result.UnresolvedViolations,
                        result.MandatoryStates
                    });

                TestRun.Require(archive.GetResults().Count == 1,
                    "Завершенный расчет не попал в архив.");

                TestRun.Require(result.ActualizedMegapointPath != null
                    && File.Exists(result.ActualizedMegapointPath)
                    && RunnerSettings.Contains(files.Directory,
                        result.ActualizedMegapointPath),
                    "Не получена МТ в каталоге тестового расчета.");

                TestRun.Require(result.ActualizationCsvPath != null
                    && File.Exists(result.ActualizationCsvPath)
                    && RunnerSettings.Contains(files.Directory,
                        result.ActualizationCsvPath),
                    "Не сохранен CSV итоговой актуализации.");

                TestRun.Require(protocol.GetCount(ProtocolTag.Error) == 0,
                    "В протоколе расчета есть ошибки.");

                CheckSavedResult(adapter, result);

                return result;
            }
            finally
            {
                SaveProtocol(files.Directory, protocol);
            }
        }

        [SupportedOSPlatform("windows")]
        private static void CheckSavedResult(RastrAdapter adapter,
            CalculationResult result)
        {
            adapter.Open(result.ActualizedMegapointPath!);
            var voltages = result.After.Voltages.GroupBy(item => item.Hour)
                .ToDictionary(group => group.Key, group => group.ToArray());

            for (int hour = 1; hour <= 24; hour++)
            {
                TestRun.Require(adapter.ReadSavedHour(hour),
                    "Не прочитан сохраненный итоговый час " + hour);

                TestRun.Require(voltages.TryGetValue(hour, out var values)
                    && values.Length > 0,
                    "В результате отсутствует час " + hour);

                foreach (NodeVoltage value in values!)
                {
                    double? saved = adapter.GetNodeVoltage(value.NodeNumber);
                    TestRun.Require(double.IsFinite(value.Voltage)
                        && value.Voltage > 0 && saved.HasValue
                        && double.IsFinite(saved.Value)
                        && Math.Abs(saved.Value - value.Voltage) < 0.000001,
                        "Результат не совпал с сохраненной МТ: узел "
                            + value.NodeNumber + "; час " + hour);
                }
            }
        }

        private static void CheckQuality(CalculationResult result)
        {
            TestRun.Require(result.UnresolvedViolations.Count == 0,
                "После актуализации есть выходы за графики: "
                    + result.UnresolvedViolations.Count
                    + ". Объекты и часы указаны в result.json. "
                    + "Завершение расчета не означает достижение границ.");
        }

        private static void ValidateCatalog(MegapointCatalog catalog,
            IReadOnlyList<ControlPoint> points)
        {
            var missing = points.Where(point => point.MainNode != null
                && catalog.GetNodeName(point.MainNode.Number) == null)
                    .Select(point => point.Name).ToArray();
            TestRun.Require(missing.Length == 0,
                "Основные узлы КП отсутствуют в МТ: "
                    + string.Join(", ", missing));
        }

        /// <summary>
        /// Не допускает незаметного пропуска КП или подмены границ
        /// </summary>
        private static void ValidateBounds(IReadOnlyList<ControlPoint> points,
            IReadOnlyList<VoltageBounds> bounds)
        {
            TestRun.Require(points.Count > 0, "Нет проверяемых КП.");
            var schedule = new VoltageSchedule(bounds);

            var missing = points.Where(point =>
                !schedule.IsComplete(point.Id, 24))
                    .Select(point => point.Name).ToArray();

            TestRun.Require(missing.Length == 0,
                "Нет полных графиков на 24 часа: "
                    + string.Join(", ", missing)
                    + ". Проверьте источники графиков.");

            TestRun.Require(bounds.Count > 0 && bounds.All(item =>
                double.IsFinite(item.LowerBound)
                && double.IsFinite(item.UpperBound) && item.LowerBound > 0
                && item.LowerBound <= item.UpperBound
                && item.Hour >= 1 && item.Hour <= 24),
                "Некорректные численные границы или часы графиков.");

            TestRun.Require(bounds.GroupBy(item =>
                (item.ControlPointId, item.Hour))
                    .All(group => group.Count() == 1),
                "Дубли границ КП и часа.");
        }

        private static void Compare(RegimeSnapshot first,
            RegimeSnapshot second, RunnerSettings settings, string stage,
            List<string> differences)
        {
            var firstVoltages = first.Voltages.ToDictionary(item =>
                (item.NodeNumber, item.Hour), item => item.Voltage);
            var secondVoltages = second.Voltages.ToDictionary(item =>
                (item.NodeNumber, item.Hour), item => item.Voltage);

            foreach (var key in firstVoltages.Keys.Union(secondVoltages.Keys))
            {
                if (!firstVoltages.TryGetValue(key, out double a)
                    || !secondVoltages.TryGetValue(key, out double b)
                    || !Equal(a, b, settings.VoltageToleranceKv))
                {
                    differences.Add(stage + ": напряжение " + key);
                }
            }

            var firstModes = first.Modes.ToDictionary(item =>
                (item.DeviceId, item.Hour));
            var secondModes = second.Modes.ToDictionary(item =>
                (item.DeviceId, item.Hour));

            foreach (var key in firstModes.Keys.Union(secondModes.Keys))
            {
                if (!firstModes.TryGetValue(key, out DeviceMode? a)
                    || !secondModes.TryGetValue(key, out DeviceMode? b)
                    || a.IsOn != b.IsOn || a.IsFixed != b.IsFixed
                    || !Equal(a.SetVoltage, b.SetVoltage,
                        settings.SetVoltageToleranceKv)
                    || !Equal(a.ReactivePower, b.ReactivePower,
                        settings.ReactivePowerToleranceMvar)
                    || !Equal(a.MinReactivePower, b.MinReactivePower,
                        settings.ReactivePowerToleranceMvar)
                    || !Equal(a.MaxReactivePower, b.MaxReactivePower,
                        settings.ReactivePowerToleranceMvar))
                {
                    differences.Add(stage + ": режим СКРМ " + key);
                }
            }
            TestRun.Require(firstVoltages.Count > 0 && firstModes.Count > 0,
                "Пустые результаты нельзя считать повторяемыми.");
        }

        private static bool Equal(double? first, double? second,
            double tolerance)
        {
            return first.HasValue == second.HasValue && (!first.HasValue
                || (double.IsFinite(first.Value)
                    && double.IsFinite(second!.Value)
                    && Math.Abs(first.Value - second.Value) <= tolerance));
        }

        private static ModelDataRepository Repository(string directory)
        {
            return new ModelDataRepository(
                Path.Combine(directory, "VrdoPdg.db"));
        }

        private static void SaveProtocol(string directory,
            CalculationProtocol protocol)
        {
            TestRun.WriteJson(Path.Combine(directory, "protocol.json"),
                protocol.GetEntries().Select(entry => new
                {
                    entry.Id, entry.Time, Tag = entry.Tag.ToString(),
                    entry.Message, entry.Details, ParentId = entry.Parent?.Id
                }).ToArray());
        }
    }

    /// <summary>
    /// Графики из снимка БД со штатным резервом по классу узлов МТ
    /// </summary>
    internal sealed class SavedScheduleSource : ICkModel
    {
        private readonly DateTime _date;

        public SavedScheduleSource(DateTime date)
        {
            _date = date;
        }

        public string SourceName =>
            "Тестовый снимок БД и резерв по классу напряжения МТ";
        public bool UseFallbackBounds => true;
        public DateTime? GetScheduleDate() => _date;

        public IReadOnlyList<VoltageBounds> GetVoltageSchedule(
            IReadOnlyList<ControlPoint> controlPoints, DateTime date)
        {
            return Array.Empty<VoltageBounds>();
        }
    }
}
