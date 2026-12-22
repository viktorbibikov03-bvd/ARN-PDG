using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки сохранения контрактов при упрощении синтаксиса
    /// </summary>
    [TestFixture]
    public sealed class SimplificationCompatibilityTests
    {
        /// <summary>
        /// Основной конструктор проверяет зависимости в прежнем порядке,
        /// даже если несколько аргументов одновременно равны null
        /// </summary>
        /// <param name="validBefore">Число допустимых аргументов перед
        /// первой ошибкой в порядке исходных проверок</param>
        /// <param name="expectedParameter">Имя первого недопустимого
        /// аргумента</param>
        [TestCase(0, "adapter")]
        [TestCase(1, "protocol")]
        [TestCase(2, "observed")]
        [TestCase(3, "writer")]
        public void FinalActualization_ConstructorKeepsValidationOrder(
            int validBefore, string expectedParameter)
        {
            using FakeRastrAdapter adapter = new();

            ArgumentNullException? exception =
                Assert.Throws<ArgumentNullException>(() =>
                    new FinalActualizationService(
                        validBefore > 0 ? adapter : null!, null!,
                        validBefore > 1 ? new CalculationProtocol() : null!,
                        validBefore > 2 ? new ObservedObjects([], []) : null!));

            Assert.That(exception!.ParamName, Is.EqualTo(expectedParameter));
        }
        /// <summary>
        /// Параллельное добавление сохраняет порядок записей, а очистка
        /// протокола не изменяет ранее полученный снимок
        /// </summary>
        [Test]
        public void Protocol_ConcurrentWritesKeepIndependentSnapshot()
        {
            CalculationProtocol protocol = new();
            Parallel.For(0, 128, _ =>
                protocol.Add(ProtocolTag.Info, "Запись"));

            IReadOnlyList<ProtocolEntry> snapshot = protocol.GetEntries();
            Assert.That(snapshot, Has.Count.EqualTo(128));
            Assert.That(snapshot.Select(entry => entry.Id), Is.Ordered);
            Assert.That(snapshot.Select(entry => entry.Id), Is.Unique);

            protocol.Clear();
            Assert.That(protocol.GetEntries(), Is.Empty);
            Assert.That(snapshot, Has.Count.EqualTo(128));
        }
    }
}
