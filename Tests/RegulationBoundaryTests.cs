using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Model.SmpSmzu;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Неполный исходный снимок и изменения обязательных состояний
    /// </summary>
    [TestFixture]
    public sealed class RegulationBoundaryTests
    {
        /// <summary>
        /// Проверяет использование текущих пределов Q при отсутствии
        /// исходного режима СКРМ или его пределов
        /// </summary>
        /// <param name="modeExists">Нужно ли создавать исходную запись
        /// режима с пустыми пределами Q; иначе запись отсутствует</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Run_ControlledDeviceUsesCurrentLimitsWhenInitialLimitsMissing(
            bool modeExists)
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 530);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(
                new EfficiencyEntry(1, 1, 1, 1));
            var source = scenario.CreateSession();
            var initial = new RegimeSnapshot();

            foreach (var voltage in source.InitialRegime.Voltages)
            {
                initial.SetVoltage(voltage);
            }

            if (modeExists)
            {
                for (int hour = 1; hour <= 24; hour++)
                {
                    initial.SetMode(new DeviceMode(
                        1, hour, true, 0, null, null, null, false));
                }
            }
            var session = Copy(source, initial);
            var result = scenario.Service.Run(
                session, null, CancellationToken.None);
            Assert.That(result.After
                .GetMode(1, 1)!.MinReactivePower, Is.EqualTo(-100));
            Assert.That(result.After
                .GetMode(1, 1)!.MaxReactivePower, Is.EqualTo(-100));
            Assert.That(result.After.GetVoltage(564, 1), Is.EqualTo(525));
        }

        /// <summary>
        /// Проверяет отказ публикации при исчезновении обязательного СКРМ
        /// или непримененной команде отключения
        /// </summary>
        /// <param name="missing">Нужно ли имитировать исчезновение
        /// СКРМ после команды; иначе устройство остается включенным</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Run_RejectsMandatoryDeviceMissingOrStillOnAfterOffCommand(
            bool missing)
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SwitchedDevices[9].IsOn = true;
            scenario.Repository.MandatoryPositions[5] = MandatoryPosition.Off;
            var session = scenario.CreateSession();
            bool commandSent = false;
            var adapter = DelegateProxy.For<IRastrAdapter>((method, args) =>
            {
                if (method.Name == "SetSwitchedDeviceState")
                {
                    commandSent = true;
                    return null;
                }

                if (missing && commandSent && method.Name == "GetSwitchedDevice")
                {
                    return null;
                }

                return Forward(scenario.Adapter, method, args);
            });

            var error = Assert.Throws<VrdoException>(() => Service(
                scenario, adapter).Run(session, null, CancellationToken.None))!;

            Assert.That(commandSent, Is.True);
            Assert.That(error.Message, Does.Contain(
                "Не задано обязательное состояние"));
            Assert.That(error.Details, Does.Contain("требуется Откл"));
            Assert.That(scenario.Archive.GetResults(), Is.Empty);
        }

        /// <summary>
        /// Проверяет, что обязательное отключение управляемого СКРМ
        /// исключает его из регулирования напряжения
        /// </summary>
        [Test]
        public void Run_ControlledDeviceRequiredOffIsNotUsedForRegulation()
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 530);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(
                new EfficiencyEntry(1, 1, 1, 1));
            scenario.Repository.MandatoryPositions[1] = MandatoryPosition.Off;
            var result = scenario.Run();
            Assert.That(result.After.GetMode(1, 1)!.IsOn, Is.False);
            Assert.That(result.After.GetMode(1, 1)!.ReactivePower, Is.Zero);
            Assert.That(result.UnresolvedViolations, Has.Count.EqualTo(24));
        }

        /// <summary>
        /// Проверяет допустимость ранее отсутствовавшего напряжения
        /// другого КП после обязательного переключения
        /// </summary>
        [Test]
        public void Run_MandatoryChangeCanKeepAlreadyUnobservablePoint()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.ControlPoints.Add(new ControlPoint(2, 1,
                "Узел без напряжения",
                [new ControlPointNode(9999, true)]));
            scenario.Repository.MandatoryPositions[5] = MandatoryPosition.On;
            var result = scenario.Run();

            Assert.That(result.After.GetVoltage(9999, 1), Is.Null);
            Assert.That(result.After.GetMode(5, 1)!.IsOn, Is.True);
        }

        /// <summary>
        /// Проверяет завершение расчета с итоговой актуализацией при
        /// отсутствии получателя прогресса
        /// </summary>
        [Test]
        public void Run_FinalActualizationWorksWithoutProgressSubscriber()
        {
            var scenario = new RegulationScenario();
            var session = scenario.CreateSession();
            scenario.Adapter.ActualizationMacro = (_, _, _) => "actual.mptsmz";
            var final = new FinalActualizationService(scenario.Adapter,
                new SmpSmzuCsvWriter(), scenario.Protocol,
                RegulationScenario.Observed);
            var service = new VoltageRegulationService(scenario.Adapter,
                scenario.Repository, scenario.Archive, scenario.Protocol,
                RegulationScenario.Observed, new SmpVzdCsvWriter(), final);
            var result = service.Run(session, null, CancellationToken.None);

            Assert.That(result.ActualizedMegapointPath,
                Is.EqualTo("actual.mptsmz"));
            Assert.That(scenario.Archive.GetResults(), Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Проверяет команды включения/отключения обязательных управляемых
        /// и коммутируемых СКРМ
        /// </summary>
        /// <param name="switched">Признак коммутируемого устройства;
        /// иначе проверяется управляемое СКРМ</param>
        /// <param name="on">Команда состояния: true — включение,
        /// false — отключение</param>
        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void Export_MandatoryPositionsProduceCommandsForBothDeviceTypes(
            bool switched, bool on)
        {
            var scenario = new RegulationScenario();
            var session = scenario.CreateSession();
            var device = session.Devices.Single(d => d.Id == (switched ? 5 : 1));
            var result = new CalculationResult(1, DateTime.Now, DateTime.Now,
                session, session.InitialRegime, [],
                mandatoryStates: [new MandatoryDeviceState(device, 3, on, false)]);
            var records = new ResultExportService(new SmpSmzuCsvWriter(),
                scenario.Protocol).CreateRecords(result);
            var command = records.Single(
                r => r.TypeCode == (switched ? 20 : 0));

            Assert.That(command.Address1, Is.EqualTo(device.Number));
            Assert.That(command.StartHour, Is.EqualTo(3));
            Assert.That(command.EndHour, Is.EqualTo(3));
            Assert.That(command.Value1, Is.EqualTo(on ? 1 : 0));
        }

        /// <summary>
        /// Проверяет передачу пустого пути модулю записи и сохранение
        /// документа сеанса при отказе сохранения
        /// </summary>
        [Test]
        public void SaveVoltage_DocumentWithoutPathPassesEmptyPathToWriter()
        {
            var source = new RegulationScenario().CreateSession();
            var document = new SmpSmzuDocument([],
                [ new SmpSmzuRecord(1, 1, 24, 6000, 0, 0, 510,
                    null, null, 1) ], "\n", Encoding.UTF8, null);
            var session = Copy(source, source.InitialRegime, document);
            var cause =
                new DataFileException(DataFileError.NotFound, "", "Нет пути");
            int calls = 0;
            var writer = DelegateProxy.For<ISmpVzdCsvWriter>((_, args) =>
            {
                calls++;
                Assert.That(args![0], Is.EqualTo(string.Empty));
                throw cause;
            });

            var error = Assert.Throws<DataFileException>(() =>
                new SmpVzdVoltageService(writer).Save(session, 6000, 1, 520));

            Assert.That(error, Is.SameAs(cause));
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(session.SmpVzdDocument, Is.SameAs(document));
        }

        /// <summary>
        /// Проверяет применение включения из CSV, несмотря на обязательное
        /// отключение БД
        /// </summary>
        [Test]
        public void Run_AppliesCsvStateEvenWhenDatabaseRequiresOff()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[5] = MandatoryPosition.Off;
            var source = scenario.CreateSession();
            var commands = new SmpSmzuDocument(
                ["20;1;24;9;0;0;1;0;0"],
                [new SmpSmzuRecord(20, 1, 24, 9, 0, 0, 1, null, null, 1)],
                "\n", Encoding.UTF8, null);
            var session = new SessionData(source.MegapointPath,
                source.SmpSmzuPath, commands, source.PowerSystems,
                source.ControlPoints, source.Devices, source.Schedule,
                source.InitialRegime, new Dictionary<int, int>(),
                source.FixedDeviceHours, source.LoadedAt, source.Catalog);
            var result =
                scenario.Service.Run(session, null, CancellationToken.None);

            Assert.That(
                result.MandatoryStates.All(s => s.IsOn && s.FromCsv), Is.True);
            Assert.That(result.After.GetMode(5, 1)!.IsOn, Is.True);
            Assert.That(scenario.Protocol.GetEntries().Any(entry =>
                entry.Message == "Установлено обязательное состояние СКРМ" &&
                entry.Details.Contains("источник: smp_smzu.csv")), Is.True);
        }

        /// <summary>
        /// Проверяет сохранение итогового режима генератора после одного
        /// временно отсутствующего чтения его состояния
        /// </summary>
        [Test]
        public void Run_TransientMissingGeneratorReadDoesNotEraseFinalMode()
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 525.01);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(
                new EfficiencyEntry(1, 41, 1, 1));
            bool voltageChanged = false;
            int missingReads = 0;
            var adapter = DelegateProxy.For<IRastrAdapter>((method, args) =>
            {
                if (method.Name == "SetNodeSetVoltage")
                {
                    voltageChanged = true;
                }

                if (method.Name == "GetGenerator" &&
                    voltageChanged && missingReads == 0)
                {
                    missingReads++;
                    return null;
                }

                return Forward(scenario.Adapter, method, args);
            });

            var result = Service(scenario, adapter).Run(
                scenario.CreateSession(), null, CancellationToken.None);

            Assert.That(missingReads, Is.EqualTo(1));
            Assert.That(result.After.GetMode(41, 1), Is.Not.Null);
            Assert.That(result.After.GetMode(41, 1)!.SetVoltage,
                Is.LessThan(RegulationScenario.GeneratorSetVoltage));
            Assert.That(result.After.GetVoltage(564, 1), Is.InRange(500, 525));
        }

        /// <summary>
        /// Создает сеанс с переданным исходным снимком и необязательным
        /// документом заданий напряжения
        /// </summary>
        /// <param name="source">Исходный сеанс, справочники и
        /// остальные настройки которого сохраняются</param>
        /// <param name="initial">Снимок режима, который станет исходным
        /// в новом сеансе</param>
        /// <param name="voltageDocument">Необязательный документ
        /// заданий напряжения для создаваемого сеанса</param>
        /// <returns>Новый сеанс с переданным исходным снимком и общими
        /// справочниками исходного сеанса</returns>
        private static SessionData Copy(SessionData source,
            RegimeSnapshot initial, SmpSmzuDocument? voltageDocument = null)
                => new(source.MegapointPath, source.SmpSmzuPath,
                    source.SmpSmzuDocument, source.PowerSystems,
                    source.ControlPoints, source.Devices, source.Schedule,
                    initial, new Dictionary<int, int>(),
                    source.FixedDeviceHours, source.LoadedAt, source.Catalog,
                    smpVzdDocument: voltageDocument);

        /// <summary>
        /// Создает проверяемый сервис с зависимостями текущего
        /// расчетного сценария
        /// </summary>
        /// <param name="source">Расчетный сценарий с репозиторием,
        /// архивом и протоколом</param>
        /// <param name="adapter">Подмена адаптера МТ; если разрешен null,
        /// используется адаптер исходного сценария</param>
        /// <returns>Сервис с зависимостями переданного сценария</returns>
        private static VoltageRegulationService Service(
            RegulationScenario source, IRastrAdapter adapter) => new(adapter,
                source.Repository, source.Archive, source.Protocol,
                RegulationScenario.Observed, new SmpVzdCsvWriter());

        /// <summary>
        /// Передает вызов реальной управляемой подмене и сохраняет
        /// исходную причину исключения
        /// </summary>
        /// <param name="target">Объект-получатель вызова;
        /// null допускается для статического метода</param>
        /// <param name="method">Метод, который вызывается через отражение</param>
        /// <param name="args">Аргументы вызываемого метода</param>
        /// <returns>Значение, возвращенное управляемой
        /// подменой метода, либо null</returns>
        private static object? Forward(
            object target, MethodInfo method, object?[]? args)
        {
            try
            {
                return method.Invoke(target, args);
            }
            catch (TargetInvocationException error)
            {
                ExceptionDispatchInfo.Capture(error.InnerException!).Throw();
                throw;
            }
        }
    }
}
