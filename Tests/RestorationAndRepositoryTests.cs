using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки остановки при ошибке восстановления и новых контрактов БД
    /// </summary>
    [TestFixture]
    public sealed class RestorationAndRepositoryTests
    {
        /// <summary>
        /// Все ветви отката требуют сошедшегося исходного режима
        /// </summary>
        /// <param name="reason">Причина отклонения воздействия</param>
        [TestCase("protected")]
        [TestCase("generator")]
        [TestCase("secondStage")]
        public void Run_FailedRestorationStopsWithoutArchive(string reason)
        {
            var scenario = new RegulationScenario();
            scenario.Repository.EfficiencyEntries.Clear();
            scenario.SetVoltage(1, reason == "secondStage" ? 527 : 535);
            int limit = reason == "secondStage" ? 4 : 2;

            if (reason == "generator")
            {
                scenario.Repository.EfficiencyEntries.Add(new EfficiencyEntry(
                    RegulationScenario.ControlPointId,
                    RegulationScenario.GeneratorId, 1, 1));

                scenario.Adapter.Generators[
                    RegulationScenario.GeneratorNumber]
                    = new FakeGenerator(RegulationScenario.GeneratorNode,
                    RegulationScenario.GeneratorSetVoltage, 50, -50, 100,
                    0, 0.05, RegulationScenario.MainNode);
            }
            else
            {
                const int otherNode = 570;
                scenario.Adapter.SetBaseVoltage(otherNode, 500.5);

                scenario.Repository.ControlPoints.Add(new ControlPoint(2, 1,
                    "Другой КП", new[] { new ControlPointNode(otherNode,
                    true) }));

                scenario.Adapter.SwitchedDevices[
                    RegulationScenario.ReactorNumber] =
                    new FakeSwitchedDevice(false, -6,
                    RegulationScenario.MainNode, otherNode);

                scenario.Repository.EfficiencyEntries.Add(new EfficiencyEntry(
                    RegulationScenario.ControlPointId,
                    RegulationScenario.ReactorId, 1, 1));
            }

            scenario.Adapter.DivergenceCondition = () =>
                scenario.Adapter.RegimeCalculationCount >= limit;

            VrdoException error = Assert.Throws<VrdoException>(() =>
                scenario.Run())!;

            Assert.That(error.Message,
                Is.EqualTo("Не удалось восстановить исходный режим"));
            Assert.That(scenario.Adapter.RegimeCalculationCount,
                Is.EqualTo(limit));
            Assert.That(scenario.Archive.GetResults(), Is.Empty);
            Assert.That(scenario.Adapter.SwitchedDevices[
                RegulationScenario.ReactorNumber].IsOn, Is.False);
        }

        /// <summary>
        /// Замена основного узла сохраняет дополнительные узлы
        /// </summary>
        [Test]
        public void SaveMainNode_ReplacesMainWithoutTurningItIntoAdditional()
        {
            var repository = new FakeModelDataRepository();
            repository.ControlPoints.Add(new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(10, true),
                    new ControlPointNode(11, false) }));
            bool savedLayout = false;

            ControlPoint point = repository.SaveMainNode(1, 12,
                (before, after) =>
                {
                    Assert.That(before.MainNode!.Number, Is.EqualTo(10));
                    Assert.That(after.MainNode!.Number, Is.EqualTo(12));
                    savedLayout = true;
                });

            Assert.That(savedLayout, Is.True);
            Assert.That(point.Nodes.Select(node => node.Number),
                Is.EqualTo(new[] { 11, 12 }));
            Assert.That(repository.ControlPoints[0], Is.SameAs(point));
        }

        /// <summary>
        /// Ошибка JSON не меняет тестовую БД
        /// </summary>
        [Test]
        public void SaveMainNode_LayoutFailureDoesNotCommitPoint()
        {
            var repository = new RegulationScenario().Repository;
            ControlPoint original = repository.ControlPoints[0];

            Assert.Throws<InvalidOperationException>(() =>
                repository.SaveMainNode(original.Id, 999, (before, after) =>
                    throw new InvalidOperationException("Ошибка JSON")));

            Assert.That(repository.ControlPoints[0], Is.SameAs(original));
        }

        /// <summary>
        /// Новый снимок состояний снимает отсутствующие задания
        /// </summary>
        [Test]
        public void SaveMandatoryPositions_ReplacesSnapshot()
        {
            var repository = new FakeModelDataRepository();
            repository.SaveMandatoryPositions(
                new Dictionary<int, MandatoryPosition>
                {
                    [1] = MandatoryPosition.On,
                    [2] = MandatoryPosition.Off
                });
            repository.SaveMandatoryPositions(
                new Dictionary<int, MandatoryPosition>
                {
                    [2] = MandatoryPosition.On,
                    [3] = MandatoryPosition.Unspecified
                });

            Assert.That(repository.GetMandatoryPositions().Keys,
                Is.EqualTo(new[] { 2 }));
            Assert.That(repository.GetMandatoryPositions()[2],
                Is.EqualTo(MandatoryPosition.On));
        }
    }
}
