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
    /// Проверки отказов расчета, отката воздействий и сохранения
    /// первоначальной причины ошибки
    /// </summary>
    [TestFixture]
    public sealed class RegulationFailureContractsTests
    {
        /// <summary>
        /// Проверяет отклонение режима при непримененном обязательном
        /// состоянии или потере напряжения после него
        /// </summary>
        /// <param name="lost">Признак потери напряжения;
        /// иначе имитируется непримененная команда состояния</param>
        [TestCase(false)]
        [TestCase(true)]
        public void RequiredState_NotAppliedOrLostVoltageIsRejected(bool lost)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[5] = MandatoryPosition.On;

            if (lost)
            {
                scenario.Adapter.NodeLossCondition = node =>
                    node == 564 && scenario.Adapter.SwitchedDevices[9].IsOn;
            }
            var adapter = DelegateProxy.For<IRastrAdapter>((method, args) =>
                !lost && method.Name == "SetSwitchedDeviceState"
                    ? null
                    : Forward(scenario.Adapter, method, args));

            var service = Service(scenario, adapter);
            var error = Assert.Throws<VrdoException>(() => service.Run(
                scenario.CreateSession(), null, CancellationToken.None))!;

            Assert.That(error.Message, Does.Contain(lost
                ? "отсутствует напряжение"
                : "Не задано обязательное состояние"));
            Assert.That(scenario.Archive.GetResults(), Is.Empty);
        }

        /// <summary>
        /// Проверяет откат воздействия управляемого СКРМ без изменения
        /// расчетных Q и напряжения КП
        /// </summary>
        [Test]
        public void ControlledDevice_UnchangedPhysicalResponseIsRolledBack()
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 530);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(
                new EfficiencyEntry(1, 1, 1, 1));
            var adapter = DelegateProxy.For<IRastrAdapter>((method, args) =>
            {
                if (method.Name == "GetNodeVoltage" && (int)args![0]! == 564)
                {
                    return 530d;
                }

                if (method.Name == "GetControlledDevice")
                {
                    var state =
                        scenario.Adapter.GetControlledDevice((int)args![0]!)!;

                    return new ControlledDeviceState(state.IsOn, 0,
                        state.MinReactivePower, state.MaxReactivePower,
                        state.SetVoltage);
                }
                return Forward(scenario.Adapter, method, args);
            });

            var result = Service(scenario, adapter).Run(
                scenario.CreateSession(), null, CancellationToken.None);

            Assert.That(result.UnresolvedViolations, Has.Count.EqualTo(24));
            Assert.That(scenario.Protocol.GetEntries().Any(entry =>
                entry.Message.Contains("не изменило напряжение")), Is.True);
            Assert.That(scenario.Adapter.ControlledDevices[520].MinReactivePower,
                Is.EqualTo(-100));
        }

        /// <summary>
        /// Проверяет сохранение доменной ошибки воздействия без публикации
        /// результата в архиве
        /// </summary>
        [Test]
        public void Action_DomainFailureIsPreservedWithoutPublishingResult()
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 530);
            var cause = new VrdoException("test action", "cause");

            var adapter = DelegateProxy.For<IRastrAdapter>((method, args) =>
                method.Name == "SetControlledDeviceReactivePower"
                    ? throw cause
                    : Forward(scenario.Adapter, method, args));

            Assert.That(Assert.Throws<VrdoException>(() =>
                Service(scenario, adapter).Run(scenario.CreateSession(), null,
                    CancellationToken.None)), Is.SameAs(cause));
            Assert.That(scenario.Archive.GetResults(), Is.Empty);
        }

        /// <summary>
        /// Проверяет пропуск узла с фиксированным заданием напряжения
        /// либо коммутируемого СКРМ с обязательным положением
        /// </summary>
        /// <param name="mandatory">Нужно ли проверять обязательное
        /// положение коммутируемого СКРМ; иначе проверяется
        /// фиксированное Uзад</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Run_FixedVoltageOrMandatorySwitchIsNotRegulated(
            bool mandatory)
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 550);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(
                new EfficiencyEntry(1, mandatory ? 5 : 1, 1, 1));

            if (mandatory)
            {
                scenario.Repository.MandatoryPositions[5] =
                    MandatoryPosition.On;
            }
            var session = FixedVoltageSession(scenario, 520);
            var result = scenario.Service.Run(
                session, null, CancellationToken.None);

            Assert.That(result.UnresolvedViolations, Has.Count.EqualTo(24));

            if (mandatory)
            {
                Assert.That(result.After.GetMode(5, 1)!.IsOn, Is.True);
            }
            else
            {
                Assert.That(scenario.Protocol.GetEntries().Any(entry =>
                    entry.Message.Contains("узел задан в smp_vzd.csv")),
                    Is.True);
            }
        }

        /// <summary>
        /// Проверяет отсутствие дублирующих команд экспорта для
        /// генератора с заданием в smp_vzd.csv
        /// </summary>
        [Test]
        public void Export_FixedGeneratorVoltageDoesNotProduceDuplicateCommand()
        {
            var scenario = new RegulationScenario();
            var session = FixedVoltageSession(scenario, 6000);
            var after = new RegimeSnapshot();

            for (int hour = 1; hour <= 24; hour++)
            {
                after.SetMode(new DeviceMode(
                    41, hour, true, 50, -50, 100, 236.3, false));
            }

            var result = new CalculationResult(1, DateTime.Now, DateTime.Now,
                session, after, []);
            var records = new ResultExportService(new SmpSmzuCsvWriter(),
                scenario.Protocol).CreateRecords(result);

            Assert.That(records, Is.Empty);
            var writer = DelegateProxy.For<ISmpVzdCsvWriter>((_, _) =>
                session.SmpVzdDocument);
            var voltageService = new SmpVzdVoltageService(writer);

            Assert.That(voltageService.Save(session, 6000, 1, 236), Is.False);
            Assert.That(voltageService.Save(session, 6001, 1, 236), Is.False);
            Assert.That(voltageService.Save(
                scenario.CreateSession(), 6000, 1, 236), Is.False);
        }

        /// <summary>
        /// Проверяет восстановление прежнего задания генератора после
        /// отказа сохранения принятого напряжения в CSV
        /// </summary>
        [Test]
        public void Generator_PersistenceFailureRestoresAcceptedVoltage()
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 490);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(
                new EfficiencyEntry(1, 41, 1, 1));
            var session = FixedVoltageSession(scenario, 6000);
            var cause = new DataFileException(DataFileError.AccessDenied,
                "smp_vzd.csv", "write failed");
            var writer = DelegateProxy
                .For<ISmpVzdCsvWriter>((_, _) => throw cause);
            var service = new VoltageRegulationService(scenario.Adapter,
                scenario.Repository, scenario.Archive, scenario.Protocol,
                RegulationScenario.Observed, writer);

            Assert.That(Assert.Throws<DataFileException>(() => service.Run(
                session, null, CancellationToken.None)), Is.SameAs(cause));
            Assert.That(scenario.Adapter.Generators[13].SetVoltage,
                Is.EqualTo(RegulationScenario.GeneratorSetVoltage));
            Assert.That(scenario.Archive.GetResults(), Is.Empty);
        }

        /// <summary>
        /// Проверяет отсутствие повторной записи уже установленного
        /// целевого напряжения или предела Q
        /// </summary>
        /// <param name="local">Признак подключения управляемого СКРМ
        /// к основному узлу регулируемого КП
        /// </param>
        [TestCase(true)]
        [TestCase(false)]
        public void Controlled_AlreadySelectedTargetDoesNotRepeatAction(
            bool local)
        {
            var scenario = new RegulationScenario();
            int node = local ? 564 : 520;
            scenario.Repository.Devices[0] = new Device(
                1, DeviceType.Controlled, "Большой СКРМ", node, null);
            var controlled = new FakeControlledDevice(0, -500, 500, 0, 564)
            {
                SetVoltage = 512.5
            };
            scenario.Adapter.ControlledDevices.Clear();
            scenario.Adapter.ControlledDevices[node] = controlled;
            scenario.Adapter.SetBaseVoltage(564, 530);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(
                new EfficiencyEntry(1, 1, 1, 1));
            var session = scenario.CreateSession();

            var adapter = DelegateProxy.For<IRastrAdapter>((method, args) =>
            {
                object? value = Forward(scenario.Adapter, method, args);

                if (!local && method.Name == "Open")
                {
                    controlled.MinReactivePower = -500;
                    controlled.MaxReactivePower = -500;
                }
                return value;
            });
            var result = Service(scenario, adapter).Run(session, null,
                CancellationToken.None);

            Assert.That(result.UnresolvedViolations, Has.Count.EqualTo(24));
            Assert.That(
                result.After.GetMode(1, 1)!.SetVoltage, Is.EqualTo(512.5));
        }

        /// <summary>
        /// Проверяет, что ранее отсутствовавшее напряжение защищенного КП
        /// не считается новым нарушением воздействия
        /// </summary>
        [Test]
        public void ProtectedPoint_AlreadyMissingVoltageDoesNotBecomeNewViolation()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.ControlPoints.Add(new ControlPoint(2, 1,
                "Отсутствующий узел", [new ControlPointNode(9999, true)]));

            scenario.Adapter.SetBaseVoltage(564, 530);
            var result = scenario.Run();

            Assert.That(result.After.GetVoltage(9999, 1), Is.Null);
            Assert.That(result.After.GetVoltage(564, 1), Is.InRange(500, 525));
        }

        /// <summary>
        /// Проверяет пропуск повторной фиксации тех же пределов при
        /// небольшом остаточном расхождении расчетного Q
        /// </summary>
        /// <exception cref="AssertionException">Неожиданное обращение к
        /// запрещенной сценарием операции считается ошибкой теста</exception>
        [Test]
        public void Controlled_FixedLimitsWithResidualQDoNotRepeatSameSetting()
        {
            var scenario = new RegulationScenario();
            scenario.Adapter.SetBaseVoltage(564, 530);
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(new EfficiencyEntry(
                1, 1, 1, 1));
            var adapter = DelegateProxy.For<IRastrAdapter>((method, args) =>
            {
                if (method.Name == "GetControlledDevice")
                {
                    return new ControlledDeviceState(true, 0.02, 0, 0, 230);
                }

                if (method.Name == "SetControlledDeviceReactivePower")
                {
                    throw new AssertionException(
                        "Повторно задан тот же предел Q");
                }

                return Forward(scenario.Adapter, method, args);
            });
            var result = Service(scenario, adapter).Run(
                scenario.CreateSession(), null, CancellationToken.None);

            Assert.That(result.UnresolvedViolations, Has.Count.EqualTo(24));
            Assert.That(result.After.GetMode(1, 1)!.ReactivePower,
                Is.EqualTo(0.02));
        }

        /// <summary>
        /// Создает сеанс с узлом, напряжение которого задано в smp_vzd.csv
        /// для всех часов</summary>
        /// <param name="scenario">Расчетный сценарий с подменой МТ,
        /// справочниками и протоколом</param>
        /// <param name="node">Номер узла в тестовой МТ или записи CSV</param>
        /// <returns>Сеанс с фиксированными часами заданного узла
        /// из smp_vzd.csv</returns>
        private static SessionData FixedVoltageSession(
            RegulationScenario scenario, int node)
        {
            var s = scenario.CreateSession();
            var doc = new SmpSmzuDocument([],
                [ new SmpSmzuRecord(1, 1, 24, node, 0, 0, 510,
                    null, null, 1) ], "\n", Encoding.UTF8, null);

            return new SessionData(s.MegapointPath, s.SmpSmzuPath,
                s.SmpSmzuDocument, s.PowerSystems, s.ControlPoints, s.Devices,
                s.Schedule, s.InitialRegime, new Dictionary<int, int>
                    { [41] = 6000 }, s.FixedDeviceHours, s.LoadedAt,
                s.Catalog, "smp_vzd.csv", doc);
        }

        /// <summary>
        /// Создает проверяемый сервис с зависимостями
        /// текущего расчетного сценария
        /// </summary>
        /// <param name="s">Сценарий с репозиторием, адаптером и
        /// протоколом теста</param>
        /// <param name="adapter">Подмена адаптера МТ; если разрешен null,
        /// используется адаптер исходного сценария</param>
        /// <returns>Сервис с зависимостями переданного сценария</returns>
        private static VoltageRegulationService Service(RegulationScenario s,
            IRastrAdapter adapter) => new(adapter,
                s.Repository, s.Archive, s.Protocol,
                RegulationScenario.Observed, new SmpVzdCsvWriter());

        /// <summary>
        /// Передает вызов реальной управляемой подмене и сохраняет
        /// исходную причину исключения
        /// </summary>
        /// <param name="target">Объект-получатель вызова;
        /// null допускается для статического метода</param>
        /// <param name="method">Метод, который вызывается через отражение</param>
        /// <param name="args">Аргументы вызываемого метода</param>
        /// <returns>Значение, возвращенное управляемой подменой
        /// метода, либо null</returns>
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
