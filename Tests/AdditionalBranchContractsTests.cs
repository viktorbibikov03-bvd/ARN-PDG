using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Пограничные контракты данных, событий и зависимостей
    /// </summary>
    [TestFixture]
    public sealed class AdditionalBranchContractsTests
    {
        /// <summary>
        /// 
        /// </summary>
        /// <param name="missing"></param>
        [TestCase("adapter")]
        [TestCase("writer")]
        [TestCase("protocol")]
        [TestCase("observed")]
        public void Final_RequiresEveryDependency(string missing)
        {
            var scenario = new RegulationScenario();
            Assert.Throws<ArgumentNullException>(() =>
                new FinalActualizationService(
                    missing == "adapter"
                        ? null!
                        : scenario.Adapter,
                    missing == "writer"
                        ? null!
                        : new SmpSmzuCsvWriter(),
                    missing == "protocol"
                        ? null!
                        : scenario.Protocol,
                    missing == "observed"
                        ? null!
                        : RegulationScenario.Observed));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Catalog_NullNamesBecomeEmptyInsteadOfBreakingLabels()
        {
            var catalog = new MegapointCatalog(new Dictionary<int, string>
                { [564] = null! }, new Dictionary<int, string> { [9] = null! },
                new[] { new MegapointGenerator(13, 564, null!) });

            Assert.That(catalog.GetNodeName(564), Is.Empty);
            Assert.That(catalog.GetReactorName(9), Is.Empty);
            Assert.That(catalog.GetGenerator(13)!.Name, Is.Empty);
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Snapshot_CopyHourDoesNotCopyOtherHours()
        {
            var source = new RegimeSnapshot();

            foreach (int hour in new[] { 1, 2 })
            {
                source.SetVoltage(new NodeVoltage(564, hour, 510 + hour));
                source.SetMode(new DeviceMode(1, hour, true, 0, -100, 100,
                    510, false));
                source.SetObservedNode(new ObservedNodeState(564, hour,
                    true, 510, 510, -100));
                source.SetObservedReactor(new ObservedReactorState(9, hour, true));
            }
            var copy = new RegimeSnapshot();
            copy.CopyHour(source, 1);
            Assert.That(copy.GetVoltage(564, 1), Is.EqualTo(511));
            Assert.That(copy.GetMode(1, 1), Is.Not.Null);
            Assert.That(copy.GetObservedNode(564, 1), Is.Not.Null);
            Assert.That(copy.GetObservedReactor(9, 1), Is.Not.Null);
            Assert.That(copy.GetVoltage(564, 2), Is.Null);
            Assert.That(copy.GetMode(1, 2), Is.Null);
            Assert.That(copy.GetObservedNode(564, 2), Is.Null);
            Assert.That(copy.GetObservedReactor(9, 2), Is.Null);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="subscribe"></param>
        [TestCase(false)]
        [TestCase(true)]
        public void Protocol_GroupEventsAreOptionalAndOrdered(bool subscribe)
        {
            var protocol = new CalculationProtocol();
            var events = new List<ProtocolEntry>();

            if (subscribe)
            {
                protocol.EntryAdded += (_, entry) => events.Add(entry);
            }

            ProtocolEntry? group = null;
            protocol.AddGrouped(ref group, ProtocolTag.Info, "Группа",
                "Первый", "details");
            protocol.AddGrouped(ref group, ProtocolTag.Info, "Группа",
                "Второй", "details");
            Assert.That(protocol.GetEntries(), Has.Count.EqualTo(3));
            Assert.That(events, Has.Count.EqualTo(subscribe ? 3 : 0));

            if (subscribe)
            {
                Assert.That(events[1].Parent, Is.SameAs(events[0]));
            }
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Fallback_UndatedCacheRemainsUsableAndIsIdentifiedInProtocol()
        {
            var protocol = new CalculationProtocol();

            var point = new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(564, true) }, 500);

            var saved = new VoltageBounds(1, 1, 498, 520, DateTime.Now);

            var result = new VoltageScheduleFallback(protocol).Merge(
                new[] { point }, new DateTime(2026, 12, 17),
                Array.Empty<VoltageBounds>(), new[] { saved });

            Assert.That(result.Single(item => item.Hour == 1), Is.SameAs(saved));

            Assert.That(protocol.GetEntries().Any(entry =>
                entry.Details?.Contains("без даты") == true), Is.True);
        }

        [TestCase(0, 500d, 525d)]
        [TestCase(25, 500d, 525d)]
        [TestCase(1, double.NaN, 525d)]
        [TestCase(1, 500d, double.PositiveInfinity)]
        [TestCase(1, 0d, 525d)]
        public void Fallback_InvalidCacheValuesCannotBecomeSchedule(int hour,
            double low, double high)
        {
            var point = new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(564, true) }, 500);

            var result = new VoltageScheduleFallback(new CalculationProtocol())
                .Merge(new[] { point }, new DateTime(2026, 12, 17),
                    Array.Empty<VoltageBounds>(), new[]
                    {
                        new VoltageBounds(1, hour, low, high, DateTime.Now)
                    });

            Assert.That(result, Has.Count.EqualTo(24));
            Assert.That(result.All(value => value.LowerBound == 500
                && value.UpperBound == 525), Is.True);
        }
    }
}
