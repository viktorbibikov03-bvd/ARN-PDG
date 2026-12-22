using System;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки обязательных положений СКРМ, крупных устройств и
    /// итоговой актуализации
    /// </summary>
    [TestFixture]
    public sealed class RegulationMandatoryTests
    {
        /// <summary>
        /// Проверяет применение положения СКРМ во всех часах и сохранение
        /// результата в архиве
        /// </summary>
        /// <param name="id">Идентификатор устройства в
        /// тестовом справочнике.</param>
        /// <param name="position">Проверяемое обязательное положение
        /// устройства</param>
        [TestCase(1, MandatoryPosition.On)]
        [TestCase(1, MandatoryPosition.Off)]
        [TestCase(5, MandatoryPosition.On)]
        [TestCase(5, MandatoryPosition.Off)]
        [TestCase(17, MandatoryPosition.Off)]
        public void Run_AppliesAndArchivesRequiredPositions(int id,
            MandatoryPosition position)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[id] = position;
            var result = scenario.Run();
            Assert.That(result.MandatoryStates, Has.Count.EqualTo(24));
            Assert.That(result.After.Modes.Where(mode => mode.DeviceId == id)
                .All(mode => mode.IsOn == (position == MandatoryPosition.On)),
                Is.True);
            Assert.That(scenario.Archive.GetResults(), Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Проверяет остановку расчета без публикации результата при
        /// отсутствии обязательного СКРМ в МТ
        /// </summary>
        [Test]
        public void Run_MissingMandatoryDeviceDoesNotPublishResult()
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[1] = MandatoryPosition.On;
            scenario.Adapter.ControlledDevices.Clear();
            Assert.Throws<VrdoException>(() => scenario.Run());
            Assert.That(scenario.Archive.GetResults(), Is.Empty);
        }

        /// <summary>
        /// Проверяет отказ публикации при несходимости исходного режима
        /// или режима обязательных состояний
        /// </summary>
        /// <param name="initial">Признак отказа исходного режима;
        /// иначе имитируется несходимость после обязательного переключения</param>
        [TestCase(true)]
        [TestCase(false)]
        public void Run_RequiredStateDivergenceDoesNotPublishResult(
            bool initial)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.MandatoryPositions[5] = MandatoryPosition.On;

            if (initial)
            {
                scenario.Adapter.DivergentHours.Add(1);
            }
            else
            {
                scenario.Adapter.DivergenceCondition = () =>
                scenario.Adapter.SwitchedDevices[9].IsOn;
            }

            Assert.Throws<VrdoException>(() => scenario.Run());
            Assert.That(scenario.Archive.GetResults(), Is.Empty);
        }

        /// <summary>
        /// Проверяет допустимое отсутствие напряжения в узле, отключенном
        /// обязательным положением СКРМ
        /// </summary>
        [Test]
        public void Run_RequiredDisconnectionAllowsMissingVoltageAtSameNode()
        {
            var scenario = new RegulationScenario();
            var device = new Device(
                1, DeviceType.Controlled, "Основной узел", 564, null);
            scenario.Repository.Devices[0] = device;
            var controlled = new FakeControlledDevice(0, -100, 100, 0, 564);
            scenario.Adapter.ControlledDevices.Clear();
            scenario.Adapter.ControlledDevices[564] = controlled;
            scenario.Adapter.NodeLossCondition = node => node == 564
                && !controlled.IsOn;
            scenario.Repository.MandatoryPositions[1] = MandatoryPosition.Off;
            var result = scenario.Run();

            Assert.That(result.After.GetVoltage(564, 1), Is.Null);
            Assert.That(result.After.GetMode(1, 1)!.IsOn, Is.False);
            Assert.That(scenario.Protocol.GetEntries().Any(entry =>
                entry.Message == "Объект отключен заданным состоянием СКРМ"),
                Is.True);
        }

        /// <summary>
        /// Проверяет ограниченный шаг Q крупного СКРМ и задание
        /// середины графика в собственном узле КП
        /// </summary>
        /// <param name="voltage">Проверяемое расчетное напряжение
        /// или задание напряжения, кВ</param>
        /// <param name="local">Признак подключения управляемого СКРМ
        /// к основному узлу регулируемого КП</param>
        [TestCase(530d, false)]
        [TestCase(490d, false)]
        [TestCase(530d, true)]
        public void Run_LargeControlledDeviceUsesSmallStepsOrLocalVoltage(
            double voltage, bool local)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.Repository.EfficiencyEntries.Add(new EfficiencyEntry(
                1, 1, 1, 1));
            int node = local ? 564 : 520;
            scenario.Repository.Devices[0] = new Device(1,
                DeviceType.Controlled, "Большой СКРМ", node, null);
            scenario.Adapter.ControlledDevices.Clear();
            scenario.Adapter.ControlledDevices[node] =
                new FakeControlledDevice(0, -500, 500, 0.2, 564);
            scenario.Adapter.SetBaseVoltage(564, voltage);
            var result = scenario.Run();
            Assert.That(result.After.GetVoltage(564, 1), Is.InRange(500, 525));
            var mode = result.After.GetMode(1, 1)!;

            if (local)
            {
                Assert.That(mode.SetVoltage, Is.EqualTo(512.5));
                var records = new ResultExportService(new SmpSmzuCsvWriter(),
                    scenario.Protocol).CreateRecords(result);
                Assert.That(records.Any(record => record.TypeCode == 1
                    && record.Address1 == 564 && record.Value1 == 512.5),
                    Is.True);
            }
            else
            {
                Assert.That(Math.Abs(mode.ReactivePower!.Value),
                    Is.EqualTo(50));
            }
        }

        /// <summary>
        /// Проверяет сохранение причины отказа макроса и распространение
        /// отмены итоговой актуализации
        /// </summary>
        /// <exception cref="OperationCanceledException">Отмена имитируется
        /// тестовым макросом; проверяется ее
        /// распространение без оборачивания</exception>
        [Test]
        public void Final_ActualizationErrorsPreserveCauseAndCancellation()
        {
            var scenario = new RegulationScenario();
            var session = scenario.CreateSession();
            var service = new FinalActualizationService(scenario.Adapter,
                new SmpSmzuCsvWriter(), scenario.Protocol,
                RegulationScenario.Observed);
            var cause = new IOException("macro failed");
            scenario.Adapter.ActualizationMacro = (_, _, _) => throw cause;

            Assert.That(Assert.Throws<VrdoException>(() => service.Complete(
                session, session.InitialRegime, null, CancellationToken.None))!
                    .InnerException, Is.SameAs(cause));

            scenario.Adapter.ActualizationMacro = (_, _, _) =>
                throw new OperationCanceledException();

            Assert.Throws<OperationCanceledException>(() => service.Complete(
                session, session.InitialRegime, null, CancellationToken.None));
        }

        /// <summary>
        /// Проверяет отклонение итогового режима с NaN или
        /// бесконечным напряжением
        /// </summary>
        /// <param name="voltage">Проверяемое расчетное напряжение или
        /// задание напряжения, кВ</param>
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void Final_NonFiniteVoltageIsRejected(double voltage)
        {
            var scenario = new RegulationScenario();
            var session = scenario.CreateSession();
            scenario.SetVoltage(1, voltage);
            scenario.Adapter.ActualizationMacro = (_, _, _) => "actual.mptsmz";
            var service = new FinalActualizationService(scenario.Adapter,
                new SmpSmzuCsvWriter(), scenario.Protocol,
                RegulationScenario.Observed);
            var error = Assert.Throws<VrdoException>(() => service.Complete(
                session, session.InitialRegime, null, CancellationToken.None))!;

            Assert.That(error.Message, Does.Contain("Недостоверное напряжение"));
        }
    }
}
