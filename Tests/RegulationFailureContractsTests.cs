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
    /// 
    /// </summary>
    [TestFixture]
    public sealed class RegulationFailureContractsTests
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="lost"></param>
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
        /// 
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
        /// 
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
        /// 
        /// </summary>
        /// <param name="mandatory"></param>
        [TestCase(false)]
        [TestCase(true)]
        public void Run_FixedVoltageOrMandatorySwitchIsNotRegulated(bool mandatory)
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
        /// 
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
                session, after, Array.Empty<UnresolvedViolation>());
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
        /// 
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
        /// 
        /// </summary>
        /// <param name="local"></param>
        [TestCase(true)]
        [TestCase(false)]
        public void Controlled_AlreadySelectedTargetDoesNotRepeatAction(bool local)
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
        /// 
        /// </summary>
        [Test]
        public void ProtectedPoint_AlreadyMissingVoltageDoesNotBecomeNewViolation()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.ControlPoints.Add(new ControlPoint(2, 1,
                "Отсутствующий узел", new[] { new ControlPointNode(9999, true) }));

            scenario.Adapter.SetBaseVoltage(564, 530);
            var result = scenario.Run();

            Assert.That(result.After.GetVoltage(9999, 1), Is.Null);
            Assert.That(result.After.GetVoltage(564, 1), Is.InRange(500, 525));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <exception cref="AssertionException"></exception>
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
        /// 
        /// </summary>
        /// <param name="scenario"></param>
        /// <param name="node"></param>
        /// <returns></returns>
        private static SessionData FixedVoltageSession(
            RegulationScenario scenario, int node)
        {
            var s = scenario.CreateSession();
            var doc = new SmpSmzuDocument(Array.Empty<string>(),
                new[] { new SmpSmzuRecord(1, 1, 24, node, 0, 0, 510,
                    null, null, 1) }, "\n", Encoding.UTF8, null);

            return new SessionData(s.MegapointPath, s.SmpSmzuPath,
                s.SmpSmzuDocument, s.PowerSystems, s.ControlPoints, s.Devices,
                s.Schedule, s.InitialRegime, new Dictionary<int, int>
                    { [41] = 6000 }, s.FixedDeviceHours, s.LoadedAt,
                s.Catalog, "smp_vzd.csv", doc);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="s"></param>
        /// <param name="adapter"></param>
        /// <returns></returns>
        private static VoltageRegulationService Service(RegulationScenario s,
            IRastrAdapter adapter) => new VoltageRegulationService(adapter,
                s.Repository, s.Archive, s.Protocol,
                RegulationScenario.Observed, new SmpVzdCsvWriter());

        /// <summary>
        /// 
        /// </summary>
        /// <param name="target"></param>
        /// <param name="method"></param>
        /// <param name="args"></param>
        /// <returns></returns>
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
