using System.Collections.Generic;
using NUnit.Framework;
using VrdoPdg.Model.Entities;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки семантики значений после исправлений анализаторов
    /// </summary>
    [TestFixture]
    public sealed class AnalyzerCompatibilityTests
    {
        /// <summary>
        /// Сравнение диапазонов сохраняет равенство значений double,
        /// включая NaN и нули с разным знаком
        /// </summary>
        /// <param name="firstMin">Нижний предел первого диапазона</param>
        /// <param name="firstMax">Верхний предел первого диапазона</param>
        /// <param name="secondMin">Нижний предел второго диапазона</param>
        /// <param name="secondMax">Верхний предел второго диапазона</param>
        /// <param name="equal">Ожидаемое равенство диапазонов</param>
        [TestCase(-10d, 10d, -10d, 10d, true)]
        [TestCase(-10d, 10d, -10d, 20d, false)]
        [TestCase(double.NaN, 10d, double.NaN, 10d, true)]
        [TestCase(0d, 10d, -0d, 10d, true)]
        [TestCase(0d, double.PositiveInfinity,
            0d, double.PositiveInfinity, true)]
        public void ReactivePowerLimits_EqualityMatchesValueSemantics(
            double firstMin, double firstMax, double secondMin,
            double secondMax, bool equal)
        {
            ReactivePowerLimits first = new(firstMin, firstMax);
            ReactivePowerLimits second = new(secondMin, secondMax);

            Assert.That(first.Equals(second), Is.EqualTo(equal));
            Assert.That(first.Equals((object)second), Is.EqualTo(equal));
            Assert.That(first == second, Is.EqualTo(equal));
            Assert.That(first != second, Is.EqualTo(!equal));
            Assert.That(first.Equals(null), Is.False);
            Assert.That(first.Equals("диапазон"), Is.False);

            HashSet<ReactivePowerLimits> ranges = [first, second];
            Assert.That(ranges, Has.Count.EqualTo(equal ? 1 : 2));
        }
    }
}
