using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using ASTRALib;
using NUnit.Framework;
using VrdoPdg.Infrastructure.Bars;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Владение объектом COM проверяется отдельно от его активации
    /// </summary>
    [TestFixture]
    [SuppressMessage("Interoperability", "CA1416",
        Justification = "COM создается только в явном Windows-тесте.")]
    public sealed class RastrLifecycleTests
    {
        /// <summary>
        /// Проверяет обязательность функций создания и освобождения
        /// COM-объекта адаптера
        /// </summary>
        [Test]
        public void Constructor_RequiresBothBoundaryOperations()
        {
            Assert.Throws<ArgumentNullException>(() =>
                new RastrAdapter(null!, _ => { }));
            Assert.Throws<ArgumentNullException>(() =>
                new RastrAdapter(() => null!, null!));
        }

        /// <summary>
        /// Проверяет порядок освобождения прежнего объекта и открытия
        /// следующей МТ, включая повторный Dispose
        /// </summary>
        [Test]
        public void Open_ReleasesPreviousObjectBeforeCreatingNext()
        {
            var calls = new List<string>();
            var first = Rastr("first", calls);
            var second = Rastr("second", calls);
            int created = 0;
            using var adapter = new RastrAdapter(() =>
            {
                calls.Add("create");

                return created++ == 0
                    ? first
                    : second;
            }, value => calls.Add(value == first
                ? "release:first"
                : "release:second"));
            adapter.Open("first.mptsmz");
            adapter.Open("second.mptsmz");
            adapter.Dispose();
            adapter.Dispose();

            Assert.That(calls, Is.EqualTo(
            [
                "create", "load:first", "release:first", "create",
                "load:second", "release:second"
            ]));
        }

        /// <summary>
        /// Проверяет освобождение созданного COM-объекта после отказа
        /// Load и сохранение причины отказа
        /// </summary>
        [Test]
        public void Open_LoadFailureReleasesNewObjectAndKeepsCause()
        {
            var cause = new IOException("load failed");
            var rastr = DelegateProxy.For<IRastr>((_, _) => throw cause);
            int released = 0;
            using var adapter = new RastrAdapter(() => rastr, value =>
            {
                Assert.That(value, Is.SameAs(rastr));
                released++;
            });

            Assert.That(Assert.Throws<IOException>(() => adapter.Open("bad")),
                Is.SameAs(cause));
            adapter.Dispose();
            Assert.That(released, Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() =>
                adapter.CalculateRegime());
        }

        /// <summary>
        /// Проверяет отсутствие освобождения объекта, если его
        /// создание завершилось ошибкой
        /// </summary>
        [Test]
        public void Open_CreationFailureDoesNotReleaseUncreatedObject()
        {
            int released = 0;
            var cause = new InvalidOperationException("activation failed");
            using var adapter = new RastrAdapter(() => throw cause,
                _ => released++);

            Assert.That(Assert.Throws<InvalidOperationException>(() =>
                adapter.Open("input")), Is.SameAs(cause));
            Assert.That(released, Is.Zero);
        }

        /// <summary>
        /// Только чтение собственной копии реальной МТ в STA
        /// </summary>
        [Test]
        [Explicit("Требуются установленный Барс и VRDO_PDG_COM_TEST_MEGAPOINT.")]
        [Platform("Win")]
        [Apartment(ApartmentState.STA)]
        [Category("BarsCom")]
        public void NativeCom_OpensSavedMegapointAndReleasesOwnedObject()
        {
            string? source = Environment.GetEnvironmentVariable(
                "VRDO_PDG_COM_TEST_MEGAPOINT");
            Assert.That(source, Is.Not.Null.And.Not.Empty,
                "Задайте путь к тестовой МТ в VRDO_PDG_COM_TEST_MEGAPOINT.");
            string directory = Path.Combine(Path.GetTempPath(),
                "vrdo_native_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string copy = Path.Combine(directory, "test.mptsmz");

            try
            {
                File.Copy(source!, copy);
                using var adapter = new RastrAdapter();
                adapter.Open(copy);
                Assert.That(adapter.ReadSavedHour(1), Is.True);
                adapter.Dispose();
                Assert.Throws<InvalidOperationException>(() =>
                    adapter.CalculateRegime());
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        /// <summary>
        /// Создает управляемую подмену ASTRALib с действиями, заданными
        /// проверяемым сценарием
        /// </summary>
        /// <param name="name">Метка экземпляра COM-подмены в
        /// журнале жизненного цикла</param>
        /// <param name="calls">Журнал порядка создания, загрузки и
        /// освобождения объектов</param>
        /// <returns>Управляемая подмена COM-интерфейса с подготовленными
        /// обработчиками вызовов</returns>
        private static IRastr Rastr(string name, List<string> calls)
        {
            var tables = DelegateProxy.For<Tables>((_, _) => null);

            return DelegateProxy.For<IRastr>((method, _) =>
            {
                if (method.Name == "get_Tables")
                {
                    return tables;
                }

                Assert.That(method.Name, Is.EqualTo("Load"));
                calls.Add("load:" + name);

                return null;
            });
        }
    }
}
