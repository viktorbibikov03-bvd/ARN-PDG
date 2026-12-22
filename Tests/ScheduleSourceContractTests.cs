using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Schedules;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки единого контракта источников графиков и резервных границ
    /// </summary>
    [TestFixture]
    public sealed class ScheduleSourceContractTests
    {
        /// <summary>
        /// Дата суток ПДГ
        /// </summary>
        private static readonly DateTime _date = new(2026, 12, 5);

        /// <summary>
        /// Каталог исходных файлов текущего теста
        /// </summary>
        private string _directory = string.Empty;

        /// <summary>
        /// Создает отдельный каталог для проверки загрузки
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "vrdo_source_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        /// <summary>
        /// Удаляет только файлы текущего теста
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directory, true);
        }

        /// <summary>
        /// Локальные постоянные границы не требуют даты ПДГ
        /// </summary>
        [Test]
        public void LocalSource_HasNoDateAndKeepsConstantBounds()
        {
            CkModel source = new(495, 525);
            var scenario = new RegulationScenario();

            SessionData session = Load(scenario, source);

            Assert.That(source.GetScheduleDate(), Is.Null);
            Assert.That(source.UseFallbackBounds, Is.False);
            Assert.That(session.Schedule.GetBounds(1, 24)!.LowerBound,
                Is.EqualTo(495));
        }

        /// <summary>
        /// Public API сохраняет чтение даты из tDATE.txt
        /// </summary>
        [Test]
        public void PublicApiSource_ReadsForecastDateAndEnablesFallback()
        {
            string path = Path.Combine(_directory, "tDATE.txt");
            File.WriteAllText(path, "051226\r\n");
            using var source = new PublicApiCkModel(new PublicApiSettings
            {
                ScheduleDateFile = path,
                ScheduleDateFormat = "ddMMyy"
            }, new VrdoPdg.Model.Protocol.CalculationProtocol());

            Assert.That(source.GetScheduleDate(), Is.EqualTo(_date));
            Assert.That(source.UseFallbackBounds, Is.True);
        }

        /// <summary>
        /// Ошибка даты API не заменяется сегодняшней датой
        /// </summary>
        [Test]
        public void PublicApiSource_InvalidForecastDate_Throws()
        {
            string path = Path.Combine(_directory, "tDATE.txt");
            File.WriteAllText(path, "не дата");
            using var source = new PublicApiCkModel(new PublicApiSettings
            {
                ScheduleDateFile = path,
                ScheduleDateFormat = "ddMMyy"
            }, new VrdoPdg.Model.Protocol.CalculationProtocol());

            Assert.Throws<InvalidDataException>(() =>
                source.GetScheduleDate());
        }

        /// <summary>
        /// Приоритет API, БД и класса напряжения сохраняется по каждому часу.
        /// В БД записываются только фактически полученные границы API
        /// </summary>
        [Test]
        public void Load_Fallback_PreservesPriorityAndSavesOnlyApiBounds()
        {
            var scenario = ScenarioWithNominalVoltage();
            var current = new VoltageBounds(1, 1, 506, 524, _date, _date);
            var cached = new VoltageBounds(1, 2, 499, 521,
                _date.AddDays(-1), _date.AddDays(-1));
            scenario.Repository.Schedule.Add(new VoltageBounds(1, 1,
                501, 526, _date.AddDays(-1), _date.AddDays(-1)));
            scenario.Repository.Schedule.Add(cached);
            var source = new TestSource(_date, true, [current]);

            SessionData session = Load(scenario, source);

            Assert.That(session.Schedule.GetBounds(1, 1), Is.SameAs(current));
            Assert.That(session.Schedule.GetBounds(1, 2), Is.SameAs(cached));
            Assert.That(session.Schedule.GetBounds(1, 3)!.LowerBound,
                Is.EqualTo(500));
            Assert.That(session.Schedule.GetBounds(1, 3)!.UpperBound,
                Is.EqualTo(525));
            Assert.That(session.Schedule.GetBounds(2, 24)!.LowerBound,
                Is.EqualTo(220));
            Assert.That(session.Schedule.GetBounds(2, 24)!.UpperBound,
                Is.EqualTo(252));
            Assert.That(source.RequestedDate, Is.EqualTo(_date));
            Assert.That(scenario.Repository.Schedule,
                Is.EqualTo([current]));
        }

        /// <summary>
        /// Ответ API других суток отбрасывается, последние границы БД
        /// сохраняют приоритет перед номинальными значениями
        /// </summary>
        [Test]
        public void Load_WrongApiDate_UsesCacheWithoutSavingWrongResponse()
        {
            var scenario = ScenarioWithNominalVoltage();
            var cached = new VoltageBounds(1, 1, 497, 523,
                _date.AddDays(-2), _date.AddDays(-2));
            scenario.Repository.Schedule.Add(cached);
            var source = new TestSource(_date, true,
            [
                new VoltageBounds(1, 1, 510, 520, _date, _date.AddDays(-1))
            ]);

            SessionData session = Load(scenario, source);

            Assert.That(session.Schedule.GetBounds(1, 1), Is.SameAs(cached));
            Assert.That(scenario.Repository.Schedule,
                Is.EqualTo([cached]));
        }

        /// <summary>
        /// Без разрешения резервов датированный источник исключает графики
        /// БД других суток; постоянный источник продолжает их использовать
        /// </summary>
        /// <param name="dated">Источнику требуется дата прогноза</param>
        [TestCase(true)]
        [TestCase(false)]
        public void Load_SourceUnavailable_PreservesDateFiltering(bool dated)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.Schedule.AddRange(Enumerable.Range(1, 24)
                .Select(hour => new VoltageBounds(1, hour, 495, 525,
                    _date.AddDays(-1), _date.AddDays(-1))));
            var source = new TestSource(dated ? _date : null, false,
                []) { FailRequest = true };

            if (dated)
            {
                VrdoException error = Assert.Throws<VrdoException>(() =>
                    Load(scenario, source))!;
                Assert.That(error.Message,
                    Is.EqualTo("Нет полных графиков напряжения "
                        + "для суток ПДГ"));
            }
            else
            {
                SessionData session = Load(scenario, source);
                Assert.That(session.Schedule.GetBounds(1, 24)!.LowerBound,
                    Is.EqualTo(495));
            }
        }

        /// <summary>
        /// Ошибка обязательной даты прерывает загрузку до запроса графиков
        /// и сохранения считанного режима
        /// </summary>
        [Test]
        public void Load_DateFailure_DoesNotRequestScheduleOrSaveRegime()
        {
            var scenario = new RegulationScenario();
            var source = new TestSource(_date, true,
                []) { FailDate = true };

            VrdoException error = Assert.Throws<VrdoException>(() =>
                Load(scenario, source))!;

            Assert.That(error.Message,
                Is.EqualTo("Не определена дата графиков ПДГ"));
            Assert.That(source.RequestCount, Is.Zero);
            Assert.That(scenario.Repository.SavedVoltages, Is.Empty);
            Assert.That(scenario.Repository.SavedModes, Is.Empty);
        }

        /// <summary>
        /// Загружает тестовые файлы через настоящий сервис
        /// </summary>
        /// <param name="scenario">Модель МТ и справочники</param>
        /// <param name="source">Источник графиков</param>
        /// <returns>Загруженный сеанс</returns>
        [Test]
        public void Load_DatedCacheRetainsCurrentDayAndDropsOldDay()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.Schedule.AddRange(Enumerable.Range(1, 24)
                .Select(hour => new VoltageBounds(
                    1, hour, 500, 525, _date, _date)));
            scenario.Repository.Schedule.Add(new VoltageBounds(2, 1, 10, 30,
                _date, null));
            var source = new TestSource(_date, false,
                []) { FailRequest = true };
            var session = Load(scenario, source);

            Assert.That(session.Schedule.GetBounds(1, 24), Is.Not.Null);
            Assert.That(session.Schedule.GetBounds(2, 1), Is.Null);
        }

        /// <summary>
        /// Проверяет отклонение ответа API без даты графика, если источник
        /// требует конкретные сутки ПДГ
        /// </summary>
        [Test]
        public void Load_UndatedApiResponseIsRejectedForDatedSource()
        {
            var scenario = new RegulationScenario();
            var source = new TestSource(_date, false,
                [new VoltageBounds(1, 1, 500, 525, _date)]);
            Assert.Throws<VrdoException>(() => Load(scenario, source));
            Assert.That(scenario.Repository.Schedule, Is.Empty);
        }

        /// <summary>
        /// Проверяет сохранение настроенного Uном, если основной узел не
        /// задан или его состояние недоступно
        /// </summary>
        /// <param name="noMain">Признак отсутствия основного узла; иначе
        /// проверяется узел, отсутствующий в МТ</param>
        [TestCase(true)]
        [TestCase(false)]
        public void Load_FallbackKeepsConfiguredNominalWhenNodeStateUnavailable(
            bool noMain)
        {
            var scenario = new RegulationScenario();
            var original = scenario.Repository.ControlPoints[0];
            scenario.Repository.ControlPoints[0] = new ControlPoint(
                original.Id, original.PowerSystemId, original.Name,
                noMain
                    ? []
                    : new[] { new ControlPointNode(9999, true) }, 500);
            var session = Load(scenario, new TestSource(_date, true,
                []));

            Assert.That(session.ControlPoints[0].NominalVoltage,
                Is.EqualTo(500));
            Assert.That(session.Schedule.GetBounds(1, 24)!.LowerBound,
                Is.EqualTo(500));
            Assert.That(session.Schedule.GetBounds(1, 24)!.UpperBound,
                Is.EqualTo(525));
        }

        /// <summary>
        /// Проверяет приоритет Uном из МТ над классом напряжения,
        /// сохраненным в настройках КП
        /// </summary>
        [Test]
        public void Load_FallbackUsesNominalFromMegapointBeforeConfiguredClass()
        {
            var scenario = new RegulationScenario();
            var cp = scenario.Repository.ControlPoints[0];
            scenario.Repository.ControlPoints[0] = new ControlPoint(
                cp.Id, cp.PowerSystemId, cp.Name, cp.Nodes, 110);
            var adapter = VrdoPdg.Tests.Fakes.DelegateProxy.For<
                VrdoPdg.Model.Regime.IRastrAdapter>((method, args) =>
            {
                object? value = method.Invoke(scenario.Adapter, args);

                return method.Name == "GetNodeState" && value is
                    VrdoPdg.Model.Regime.NodeState state
                    ? new VrdoPdg.Model.Regime.NodeState(state.IsOn,
                        state.Voltage, state.SetVoltage,
                        state.MinReactivePower, 500)
                    : value;
            });
            var session = Load(scenario, new TestSource(_date, true,
                []), adapter);
            Assert.That(session.ControlPoints[0].NominalVoltage,
                Is.EqualTo(500));
            Assert.That(session.Schedule.GetBounds(1, 24)!.UpperBound,
                Is.EqualTo(525));
        }

        /// <summary>
        /// Создает тестовые входные файлы и загружает сеанс с заданным
        /// источником графиков
        /// </summary>
        /// <param name="scenario">Расчетный сценарий с подменой МТ,
        /// справочниками и протоколом</param>
        /// <param name="source">Источник графиков с заданной политикой
        /// выбора даты и резервных границ</param>
        /// <param name="adapter">Подмена адаптера МТ; если разрешен null,
        /// используется адаптер исходного сценария</param>
        /// <returns>Загруженный сеанс с графиками и исходным режимом</returns>
        private SessionData Load(RegulationScenario scenario, ICkModel source,
            VrdoPdg.Model.Regime.IRastrAdapter? adapter = null)
        {
            string megapoint = Path.Combine(_directory, "input.mptsmz");
            string commands = Path.Combine(_directory, "smp_smzu.csv");
            File.WriteAllText(megapoint, "test");
            File.WriteAllText(commands, string.Empty);
            var service = new DataLoadService(adapter ?? scenario.Adapter,
                scenario.Repository, source, new SmpSmzuCsvReader(),
                scenario.Protocol, RegulationScenario.Observed);

            return service.Load(megapoint, commands);
        }

        /// <summary>
        /// Создает объекты классов напряжения 500 и 220 кВ
        /// </summary>
        /// <returns>Модель загрузки.</returns>
        private static RegulationScenario ScenarioWithNominalVoltage()
        {
            var scenario = new RegulationScenario();
            ControlPoint original = scenario.Repository.ControlPoints[0];
            scenario.Repository.ControlPoints[0] = new ControlPoint(
                original.Id, original.PowerSystemId, original.Name,
                original.Nodes, 500);
            scenario.Repository.ControlPoints.Add(new ControlPoint(2, 1,
                "КП 220 кВ", [new ControlPointNode(7000, true)],
                220));
            scenario.Adapter.SetBaseVoltage(7000, 230);

            return scenario;
        }

        /// <summary>
        /// Управляемый источник для проверки политики загрузки
        /// </summary>
        private sealed class TestSource : ICkModel
        {
            /// <summary>
            /// Дата либо признак постоянных границ
            /// </summary>
            private readonly DateTime? _date;

            /// <summary>
            /// Ответ источника
            /// </summary>
            private readonly IReadOnlyList<VoltageBounds> _bounds;

            /// <summary>
            /// Создает источник с выбранной политикой
            /// </summary>
            /// <param name="date">Дата графиков либо null</param>
            /// <param name="fallback">Разрешены резервные границы</param>
            /// <param name="bounds">Ответ источника</param>
            internal TestSource(DateTime? date, bool fallback,
                IReadOnlyList<VoltageBounds> bounds)
            {
                _date = date;
                UseFallbackBounds = fallback;
                _bounds = bounds;
            }

            /// <inheritdoc />
            public string SourceName => "Тестовый источник";

            /// <inheritdoc />
            public bool UseFallbackBounds { get; }

            /// <summary>
            /// Имитировать ошибку чтения даты
            /// </summary>
            internal bool FailDate { get; set; }

            /// <summary>
            /// Имитировать недоступность источника
            /// </summary>
            internal bool FailRequest { get; set; }

            /// <summary>
            /// Число запросов графиков
            /// </summary>
            internal int RequestCount { get; private set; }

            /// <summary>
            /// Фактическая дата запроса
            /// </summary>
            internal DateTime RequestedDate { get; private set; }

            /// <inheritdoc />
            public DateTime? GetScheduleDate()
            {
                return FailDate
                    ? throw new InvalidDataException("Дата")
                    : _date;
            }

            /// <inheritdoc />
            public IReadOnlyList<VoltageBounds> GetVoltageSchedule(
                IReadOnlyList<ControlPoint> controlPoints, DateTime date)
            {
                RequestCount++;
                RequestedDate = date;

                return FailRequest
                    ? throw new IOException("Нет связи")
                    : _bounds;
            }
        }
    }
}
