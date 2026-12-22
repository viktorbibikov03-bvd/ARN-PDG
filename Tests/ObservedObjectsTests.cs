using System;
using NUnit.Framework;
using VrdoPdg.Model.Regime;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Тесты перечня наблюдаемых объектов МТ
    /// </summary>
    [TestFixture]
    public sealed class ObservedObjectsTests
    {
        /// <summary>
        /// Повторяющиеся номера исключаются, номера упорядочиваются
        /// </summary>
        [Test]
        public void Constructor_Numbers_RemovesDuplicatesAndSorts()
        {
            ObservedObjects observed = new(
                [6490, 564, 6490], [39, 9, 39]);

            Assert.That(observed.NodeNumbers, Is.EqualTo([564, 6490]));
            Assert.That(observed.ReactorNumbers, Is.EqualTo([9, 39]));
        }

        /// <summary>
        /// Перечни номеров обязательны
        /// </summary>
        [Test]
        public void Constructor_NullNumbers_Throws()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new ObservedObjects(null!, []));
            Assert.Throws<ArgumentNullException>(() =>
                new ObservedObjects([], null!));
        }
    }
}
