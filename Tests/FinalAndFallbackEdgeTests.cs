using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Schedules;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// 
    /// </summary>
    [TestFixture]
    public sealed class FinalAndFallbackEdgeTests
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="mode"></param>
        [TestCase("no-main")]
        [TestCase("no-bounds")]
        [TestCase("initially-missing")]
        [TestCase("mandatory-off")]
        public void Final_ExplicitlyHandlesUnobservablePoints(string mode)
        {
            var scenario = new RegulationScenario();

            if (mode == "no-main")
            {
                scenario.Repository.ControlPoints[0] = new ControlPoint(
                    1, 1, "КП", new[] { new ControlPointNode(564, false) });
            }

            if (mode == "no-bounds")
            {
                scenario.ControlPointsWithoutSchedule.Add(1);
            }

            if (mode == "initially-missing" || mode == "mandatory-off")
            {
                scenario.Adapter.NodeLossCondition = node => node == 564;
            }

            var session = scenario.CreateSession();

            if (mode == "mandatory-off")
            {
                scenario.Repository.Devices[0] = new Device(1,
                    DeviceType.Controlled, "Основной узел", 564, null);
                scenario.Adapter.ControlledDevices[564] =
                    new FakeControlledDevice(0, -100, 100, 0) { IsOn = false };
                session = scenario.CreateSession();
            }

            scenario.Adapter.ActualizationMacro = (_, _, _) => "actual.mptsmz";

            var service = new FinalActualizationService(scenario.Adapter,
                new SmpSmzuCsvWriter(), scenario.Protocol,
                RegulationScenario.Observed);

            var result = service.Complete(session, session.InitialRegime, null,
                CancellationToken.None, mode == "mandatory-off"
                    ? new[] { new MandatoryDeviceState(
                        session.Devices[0], 1, false, false) }
                    : null);

            Assert.That(result.Violations, Is.Empty);
            Assert.That(result.MegapointPath, Is.EqualTo("actual.mptsmz"));

            var archived = scenario.Archive.Add(session, DateTime.Now,
                DateTime.Now, result.Regime, result.Violations,
                actualizedMegapointPath: "actual.mptsmz",
                actualizationCsvPath: "smp_smzu.csv");

            Assert.That(archived.ActualizedMegapointPath,
                Is.EqualTo("actual.mptsmz"));
            Assert.That(archived.ActualizationCsvPath, Is.EqualTo("smp_smzu.csv"));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="requiredOn"></param>
        /// <param name="fromCsv"></param>
        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void Final_RejectsChangedMandatoryState(bool requiredOn, bool fromCsv)
        {
            var scenario = new RegulationScenario();
            var session = scenario.CreateSession();
            var device = session.Devices.Single(d => d.Id == 5);

            scenario.Adapter.ActualizationMacro = (_, _, _) =>
            {
                scenario.Adapter.SwitchedDevices[9].IsOn = !requiredOn;

                return "actual.mptsmz";
            };

            var service = new FinalActualizationService(scenario.Adapter,
                new SmpSmzuCsvWriter(), scenario.Protocol,
                RegulationScenario.Observed);

            var error = Assert.Throws<VrdoException>(() => service.Complete(
                session, session.InitialRegime, null, CancellationToken.None,
                new[] { new MandatoryDeviceState(
                    device, 1, requiredOn, fromCsv) }))!;

            Assert.That(error.Message,
                Does.Contain("нарушено обязательное состояние"));
            Assert.That(error.Details,
                Does.Contain(requiredOn ? "Вкл" : "Откл"));
            Assert.That(error.Details,
                Does.Contain(fromCsv ? "smp_smzu.csv" : "БД"));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Final_RejectsMissingMandatoryDevice()
        {
            var scenario = new RegulationScenario();
            var session = scenario.CreateSession();
            var device = session.Devices.Single(d => d.Id == 5);

            scenario.Adapter.ActualizationMacro = (_, _, _) =>
            {
                scenario.Adapter.SwitchedDevices.Remove(9);
                return "actual.mptsmz";
            };

            var service = new FinalActualizationService(scenario.Adapter,
                new SmpSmzuCsvWriter(), scenario.Protocol,
                RegulationScenario.Observed);

            Assert.Throws<VrdoException>(() => service.Complete(session,
                session.InitialRegime, null, CancellationToken.None,
                new[] { new MandatoryDeviceState(device, 1, true, false) }));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="kind"></param>
        [TestCase("switched")]
        [TestCase("remote-controlled")]
        [TestCase("local-on")]
        public void Final_OtherMandatoryStatesDoNotExplainMissingVoltage(
            string kind)
        {
            var scenario = new RegulationScenario();

            if (kind == "local-on")
            {
                scenario.Repository.Devices[0] = new Device(1,
                    DeviceType.Controlled, "Основной узел", 564, null);
                scenario.Adapter.ControlledDevices[564] =
                    new FakeControlledDevice(0, -100, 100, 0);
            }

            scenario.Adapter.NodeLossCondition = node => node == 564;
            var session = scenario.CreateSession();
            var device = session.Devices.Single(d => d.Id ==
                (kind == "switched" ? 5 : 1));
            bool on = kind == "local-on" || kind == "remote-controlled";

            scenario.Adapter.ActualizationMacro = (_, _, _) => "actual.mptsmz";

            var service = new FinalActualizationService(scenario.Adapter,
                new SmpSmzuCsvWriter(), scenario.Protocol,
                RegulationScenario.Observed);

            var result = service.Complete(session, session.InitialRegime,
                null, CancellationToken.None,
                new[] { new MandatoryDeviceState(device, 1, on, false) });

            Assert.That(result.Violations, Is.Empty);
            Assert.That(result.Regime.GetVoltage(564, 1), Is.Null);
            Assert.That(scenario.Protocol.GetEntries().Any(entry =>
                entry.Message.Contains("КП отключен заданным состоянием")),
                Is.False);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="nominal"></param>
        [TestCase(null)]
        [TestCase(110d)]
        public void Fallback_UnknownClassLeavesMissingHoursVisible(
            double? nominal)
        {
            var protocol = new CalculationProtocol();

            var point = new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(564, true) }, nominal);

            var result = new VoltageScheduleFallback(protocol).Merge(
                new[] { point }, new DateTime(2026, 12, 17),
                Array.Empty<VoltageBounds>(), Array.Empty<VoltageBounds>());

            Assert.That(result, Is.Empty);
            Assert.That(protocol.GetEntries().Any(entry => entry.Message ==
                "Не определены границы напряжения КП"), Is.True);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="db"></param>
        /// <exception cref="NotSupportedException"></exception>
        [TestCase(false)]
        [TestCase(true)]
        public void Load_FallbackFailureDoesNotSilentlyCreateNominalGraph(
            bool db)
        {
            var scenario = new RegulationScenario();
            var source = DelegateProxy.For<ICkModel>((method, _) =>
                method.Name switch
                {
                    "get_UseFallbackBounds" => true,
                    "get_SourceName" => "test",
                    "GetScheduleDate" => new DateTime(2026, 12, 17),
                    "GetVoltageSchedule" => Array.Empty<VoltageBounds>(),
                    _ => throw new NotSupportedException(method.Name)
                });

            if (db)
            {
                scenario.Repository.FailingMethods.Add("GetVoltageSchedule");
            }

            var protocol = scenario.Protocol;
            var loader = new DataLoadService(scenario.Adapter,
                scenario.Repository, source, new SmpSmzuCsvReader(), protocol,
                RegulationScenario.Observed);

            var point = new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(564, true) }, 110);

            var method = typeof(DataLoadService).GetMethod("ReadFallbackSchedule",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!;

            var error =
                Assert.Throws<System.Reflection.TargetInvocationException>(
                    () => method.Invoke(loader,
                        new object?[] { new[] { point }, new DateTime(
                            2026, 12, 17), null, null }))!;

            Assert.That(error.InnerException, Is.TypeOf<VrdoException>());

            if (db)
            {
                Assert.That(error.InnerException!.InnerException,
                    Is.TypeOf<InvalidOperationException>());
            }
        }
    }
}
