using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Model.SmpSmzu;
using VrdoPdg.Model.Storage;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Редактирование обязательных положений и приоритет CSV
    /// </summary>
    [TestFixture]
    public sealed class MandatoryPositionServiceTests
    {
        /// <summary>
        /// Проверяет обязательность репозитория при создании сервиса
        /// положений СКРМ
        /// </summary>
        [Test]
        public void Constructor_RequiresRepository()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new MandatoryPositionService(null!, new CalculationProtocol()));
        }

        /// <summary>
        /// Проверяет сортировку редактируемых положений и исключение
        /// генераторов из списка
        /// </summary>
        [Test]
        public void GetRows_SortsAndOmitsGenerators()
        {
            var scenario = new RegulationScenario();

            foreach (var device in scenario.Repository.Devices)
            {
                scenario.Repository.MandatoryPositions[device.Id] =
                    MandatoryPosition.On;
            }

            var service = Service(scenario);
            var rows = service.GetRows();
            Assert.That(rows, Has.Count.EqualTo(3));
            Assert.That(rows.Select(r => r.Number),
                Is.EqualTo(new int?[] { 520, 9, 125 }));
            Assert.That(rows.All(r => r.Position == MandatoryPosition.On),
                Is.True);
            Assert.That(service.CreateResolver(null).IsMegapointLoaded,
                Is.False);
            Assert.That(service.CreateResolver(MegapointCatalog.Empty)
                .IsMegapointLoaded, Is.True);
        }

        /// <summary>
        /// Проверяет редактирование строки положения и преобразование
        /// ее данных в строку эффективности
        /// </summary>
        [Test]
        public void Row_PropertiesRemainEditableAndMapToEfficiencyRow()
        {
            var row = new MandatoryPositionRow(
                DeviceType.Controlled, 520, MandatoryPosition.On, 1)
            {
                Type = DeviceType.Switched,
                Number = 9,
                Position = MandatoryPosition.Off,
                DeviceId = 5
            };
            var mapped = row.ToEfficiencyRow();

            Assert.That(mapped.DeviceType, Is.EqualTo(DeviceType.Switched));
            Assert.That(mapped.DeviceNumber, Is.EqualTo(9));
            Assert.That(mapped.DeviceId, Is.EqualTo(5));
            Assert.That(row.Position, Is.EqualTo(MandatoryPosition.Off));
        }

        /// <summary>
        /// Проверяет запрет неподдерживаемого типа СКРМ и неизвестного
        /// значения обязательного положения
        /// </summary>
        /// <param name="type">Проверяемый тип СКРМ</param>
        /// <param name="position">Проверяемое обязательное положение
        /// устройства</param>
        [TestCase(DeviceType.Generator, MandatoryPosition.On)]
        [TestCase((DeviceType)99, MandatoryPosition.On)]
        [TestCase(DeviceType.Controlled, (MandatoryPosition)99)]
        public void Save_RejectsInvalidTypeOrPosition(
            DeviceType type, MandatoryPosition position)
        {
            var scenario = new RegulationScenario();
            var service = Service(scenario);

            Assert.Throws<VrdoException>(() => service.Save(
            [
                new MandatoryPositionRow(type, 520, position)
            ], service.CreateResolver(null)));
            Assert.That(scenario.Repository.MandatoryPositions, Is.Empty);
        }

        /// <summary>
        /// Проверяет отклонение некорректного или не найденного
        /// номера устройства
        /// </summary>
        /// <param name="number">Номер узла, реактора или генератора
        /// в тестовой строке</param>
        [TestCase(null)]
        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(999999)]
        public void Save_RejectsMissingOrUnknownNumber(int? number)
        {
            var scenario = new RegulationScenario();
            var service = Service(scenario);
            var error = Assert.Throws<VrdoException>(() => service.Save(
            [
                new MandatoryPositionRow(DeviceType.Controlled,
                    number, MandatoryPosition.On)
            ], service.CreateResolver(null)))!;

            Assert.That(error.Details, Does.Contain("Строка 1"));
        }

        /// <summary>
        /// Проверяет сохранение выбранных положений и удаление правил
        /// со значением «не задано»
        /// </summary>
        [Test]
        public void Save_PersistsRowsAndClearsUnspecified()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[17] = MandatoryPosition.On;
            var service = Service(scenario);

            service.Save(
            [
                new MandatoryPositionRow(DeviceType.Controlled, 520,
                    MandatoryPosition.On, 1),
                new MandatoryPositionRow(DeviceType.Switched, 9,
                    MandatoryPosition.Off, 5),
                new MandatoryPositionRow(DeviceType.Switched, 125,
                    MandatoryPosition.Unspecified, 17)
            ], service.CreateResolver(null));

            Assert.That(scenario.Repository.MandatoryPositions,
                Has.Count.EqualTo(2));
            Assert.That(scenario.Repository.MandatoryPositions[1],
                Is.EqualTo(MandatoryPosition.On));
            Assert.That(scenario.Repository.MandatoryPositions[5],
                Is.EqualTo(MandatoryPosition.Off));
            Assert.That(scenario.Protocol.GetCount(ProtocolTag.Info),
                Is.EqualTo(1));
        }

        /// <summary>
        /// Проверяет сопоставление нового устройства с каталогом
        /// загруженной МТ перед сохранением положения
        /// </summary>
        [Test]
        public void Save_NewDeviceIsResolvedFromMegapoint()
        {
            var scenario = new RegulationScenario();

            var catalog = new MegapointCatalog(new Dictionary<int, string>
                { [777] = "Новое устройство" },
                new Dictionary<int, string>(),
                []);

            var service = Service(scenario);

            service.Save([ new MandatoryPositionRow(
                DeviceType.Controlled, 777, MandatoryPosition.On) ],
                service.CreateResolver(catalog));

            var device =
                scenario.Repository.Devices.Single(d => d.Number == 777);

            Assert.That(scenario.Repository.MandatoryPositions[device.Id],
                Is.EqualTo(MandatoryPosition.On));
        }

        /// <summary>
        /// Проверяет приоритет команд CSV только в заданном интервале
        /// и возврат к положению БД в остальных часах
        /// </summary>
        /// <param name="type">Проверяемый тип СКРМ</param>
        /// <param name="number">Номер узла, реактора или генератора
        /// в тестовой строке</param>
        /// <param name="code">Код CSV-команды состояния для в
        /// ыбранного типа СКРМ</param>
        [TestCase(DeviceType.Controlled, 520, 0)]
        [TestCase(DeviceType.Switched, 9, 20)]
        public void EffectiveStates_CsvOverridesOnlyItsHours(DeviceType type,
            int number, int code)
        {
            var scenario = new RegulationScenario();
            var device = scenario.Repository.Devices.Single(
                d => d.Type == type && d.Number == number);

            scenario.Repository.MandatoryPositions[device.Id] =
                MandatoryPosition.On;

            var command =
                new SmpSmzuRecord(code, 2, 3, number, 0, 0, 0, null, null, 1);

            var states = Service(scenario).GetEffectiveStates(
                Session(scenario, command));

            Assert.That(states, Has.Count.EqualTo(24));
            Assert.That(states.Single(s => s.Hour == 1).IsOn, Is.True);
            Assert.That(states.Where(s => s.Hour == 2 || s.Hour == 3)
                .All(s => !s.IsOn && s.FromCsv), Is.True);
            Assert.That(states.Single(s => s.Hour == 4).FromCsv, Is.False);
            Assert.That(scenario.Protocol.GetCount(ProtocolTag.Warning),
                Is.EqualTo(2));
        }

        /// <summary>
        /// Проверяет запрет противоречивых или недопустимых
        /// команд состояния одного СКРМ
        /// </summary>
        /// <param name="first">Первое значение команды состояния CSV</param>
        /// <param name="second">Значение второй команды состояния
        /// того же устройства</param>
        [TestCase(0d, 1d)]
        [TestCase(2d, 2d)]
        [TestCase(null, null)]
        public void EffectiveStates_RejectsContradictoryOrInvalidCsv(
            double? first, double? second)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[1] = MandatoryPosition.On;

            var commands = new[] { first, second }.Select((value, i) =>
                new SmpSmzuRecord(0, 1, 24, 520, 0, 0, value, null, null, i + 1));

            Assert.Throws<VrdoException>(() => Service(scenario)
                .GetEffectiveStates(Session(scenario, [.. commands])));
        }

        /// <summary>
        /// Проверяет допустимость повторных одинаковых команд C
        /// SV без ложного конфликта
        /// </summary>
        /// <param name="position">Проверяемое обязательное
        /// положение устройства.</param>
        /// <param name="isOn">Ожидаемый признак включенного
        /// состояния устройства</param>
        [TestCase(MandatoryPosition.On, true)]
        [TestCase(MandatoryPosition.Off, false)]
        public void EffectiveStates_IdenticalCommandsAreAllowed(
            MandatoryPosition position, bool isOn)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[1] = position;
            scenario.Repository.MandatoryPositions[5] =
                MandatoryPosition.Unspecified;
            var command = new SmpSmzuRecord(0, 1, 24, 520, 0, 0,
                isOn ? 1 : 0, null, null, 1);
            var states = Service(scenario).GetEffectiveStates(
                Session(scenario, command, command));
            Assert.That(states, Has.Count.EqualTo(24));
            Assert.That(states.All(s => s.IsOn == isOn && s.FromCsv), Is.True);
            Assert.That(scenario.Protocol.GetCount(ProtocolTag.Warning), Is.Zero);
        }

        /// <summary>
        /// Проверяет запрет обязательных положений БД для
        /// устройств типа «Генераторы»
        /// </summary>
        [Test]
        public void EffectiveStates_RejectsGeneratorPosition()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[41] = MandatoryPosition.On;
            Assert.Throws<VrdoException>(() => Service(scenario)
                .GetEffectiveStates(scenario.CreateSession()));
        }

        /// <summary>
        /// Проверяет сохранение доменной ошибки БД либо исходной
        /// причины неожиданного отказа репозитория
        /// </summary>
        /// <param name="domainError">Признак доменного отказа;
        /// иначе имитируется неожиданная ошибка репозитория</param>
        [TestCase(false)]
        [TestCase(true)]
        public void EffectiveStates_RepositoryErrorsKeepCause(bool domainError)
        {
            Exception cause = domainError
                ? new VrdoException("БД", "отказ")
                : new InvalidOperationException("database busy");

            var repository = DelegateProxy.For<IModelDataRepository>(
                (_, _) => throw cause);

            var service = new MandatoryPositionService(repository,
                new CalculationProtocol());

            var error = Assert.Throws<VrdoException>(() => service
                .GetEffectiveStates(new RegulationScenario().CreateSession()))!;

            if (domainError)
            {
                Assert.That(error, Is.SameAs(cause));
            }
            else
            {
                Assert.That(error.InnerException, Is.SameAs(cause));
            }
        }

        /// <summary>
        /// Проверяет приоритет включения из CSV над
        /// обязательным отключением из БД
        /// </summary>
        [Test]
        public void EffectiveStates_CsvCanTurnOnDeviceAgainstDatabaseOff()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[1] = MandatoryPosition.Off;

            var states = Service(scenario).GetEffectiveStates(Session(scenario,
                new SmpSmzuRecord(0, 1, 1, 520, 0, 0, 1, null, null, 1)));

            Assert.That(states.Single(s => s.Hour == 1).IsOn, Is.True);
            Assert.That(states.Single(s => s.Hour == 1).FromCsv, Is.True);
            Assert.That(states.Single(s => s.Hour == 2).IsOn, Is.False);
            Assert.That(scenario.Protocol.GetEntries().Any(entry =>
                entry.Details.Contains("применено Вкл")), Is.True);
        }

        /// <summary>
        /// Создает проверяемый сервис с зависимостями текущего
        /// расчетного сценария
        /// </summary>
        /// <param name="s">Сценарий с репозиторием, адаптером
        /// и протоколом теста</param>
        /// <returns>Сервис с зависимостями переданного сценария</returns>
        private static MandatoryPositionService Service(RegulationScenario s)
            => new(s.Repository, s.Protocol);

        /// <summary>
        /// Создает сеанс с заданными командами CSV и исходным режимом
        /// тестового сценария
        /// </summary>
        /// <param name="scenario">Расчетный сценарий с подменой МТ,
        /// справочниками и протоколом</param>
        /// <param name="commands">Команды CSV, которые должны иметь
        /// приоритет над положениями БД</param>
        /// <returns>Сеанс с заданными командами CSV</returns>
        private static SessionData Session(RegulationScenario scenario,
            params SmpSmzuRecord[] commands)
        {
            SessionData s = scenario.CreateSession();

            return new SessionData(s.MegapointPath, s.SmpSmzuPath,
                new SmpSmzuDocument([], commands, "\r\n",
                    new UTF8Encoding(false), null), s.PowerSystems,
                s.ControlPoints, s.Devices, s.Schedule, s.InitialRegime,
                new Dictionary<int, int>(), s.FixedDeviceHours, s.LoadedAt);
        }
    }
}
