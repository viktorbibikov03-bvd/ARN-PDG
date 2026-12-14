using NUnit.Framework;

using VrdoPdg.Tests.Fakes;
using VrdoPdg.View.Layout;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки повторного использования резервных границ таблиц.
    /// </summary>
    [TestFixture]
    public sealed class HourlyBoundsCacheTests
    {
        /// <summary>
        /// Резервные границы сохраняют час и диапазон объекта.
        /// </summary>
        [Test]
        public void GetBounds_ReusesFallbackAndSeparatesHours()
        {
            var session = new RegulationScenario().CreateSession();
            var layout = new HourlyLayout(500, 525,
                new HourlyLayoutPowerSystem[0]);
            var point = new HourlyLayoutControlPoint("Ульке",
                new HourlyLayoutGroup[0], 470, 490);
            var model = HourlyTableModel.CreatePreview(layout, session,
                session.InitialRegime);
            var first = model.GetBounds(model.Sources[0], point, 99999, 1);
            var repeated = model.GetBounds(model.Sources[0], point, 99998, 1);
            var secondHour = model.GetBounds(model.Sources[0], point,
                99999, 2);

            Assert.That(repeated, Is.SameAs(first));
            Assert.That(first.LowerBound, Is.EqualTo(470));
            Assert.That(first.UpperBound, Is.EqualTo(490));
            Assert.That(secondHour.Hour, Is.EqualTo(2));
            Assert.That(secondHour, Is.Not.SameAs(first));
        }

        /// <summary>
        /// График сеанса имеет приоритет над резервом схемы.
        /// </summary>
        [Test]
        public void GetBounds_ScheduleOverridesLayoutFallback()
        {
            var session = new RegulationScenario().CreateSession();
            var layout = new HourlyLayout(470, 490,
                new HourlyLayoutPowerSystem[0]);
            var point = new HourlyLayoutControlPoint("КП",
                new HourlyLayoutGroup[0], 470, 490);
            var model = HourlyTableModel.CreatePreview(layout, session,
                session.InitialRegime);

            var bounds = model.GetBounds(model.Sources[0], point,
                RegulationScenario.MainNode, 1);

            Assert.That(bounds, Is.SameAs(session.Schedule.GetBounds(
                RegulationScenario.ControlPointId, 1)));
        }
    }
}
