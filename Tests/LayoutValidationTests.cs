using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;
using VrdoPdg.View;
using VrdoPdg.View.Layout;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Границы схемы, поврежденные структуры и проверки узла КП
    /// </summary>
    [TestFixture]
    public sealed class LayoutValidationTests
    {
        /// <summary>
        /// Минимальная корректная схема JSON без энергосистем
        /// и контрольных пунктов
        /// </summary>
        private const string EmptyJson = """
            {
                "lowerVoltageBound":500,
                "upperVoltageBound":525,
                "powerSystems":[]
            }
            """;

        /// <summary>
        /// Проверяет преобразование ошибки корневого элемента JSON
        /// в диагностическое исключение схемы
        /// </summary>
        /// <param name="json">JSON-представление значения,
        /// подставляемого в ответ API</param>
        [TestCase("null")]
        [TestCase("{broken")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("{\"powerSystems\":[]}")]
        [TestCase("{\"lowerVoltageBound\":525,\"upperVoltageBound\":500," +
            "\"powerSystems\":[]}")]
        [TestCase("{\"lowerVoltageBound\":500,\"upperVoltageBound\":525," +
            "\"powerSystems\":[null]}")]
        [TestCase("{\"lowerVoltageBound\":500,\"upperVoltageBound\":525," +
            "\"powerSystems\":[{}]}")]
        public void Parse_InvalidRootIsReportedAsInvalidData(string json)
        {
            Assert.Throws<InvalidDataException>(() => HourlyLayout.Parse(json));
        }

        /// <summary>
        /// Проверяет отклонение неверной структуры блока контрольных
        /// пунктов в JSON
        /// </summary>
        /// <param name="block">JSON-представление проверяемого блока схемы</param>
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("{\"controlPoints\":null}")]
        public void Parse_InvalidBlockIsRejected(string block)
        {
            string json = "{\"lowerVoltageBound\":500," +
                "\"upperVoltageBound\":525,\"powerSystems\"" +
                ":[{\"name\":\"ОЭС\",\"blocks\":[" + block + "]}]}";
            Assert.Throws<InvalidDataException>(() => HourlyLayout.Parse(json));
        }

        /// <summary>
        /// Проверяет отклонение неполных или некорректных собственных
        /// границ напряжения КП
        /// </summary>
        /// <param name="bounds">JSON-представление собственных
        /// границ напряжения КП</param>
        [TestCase("\"lowerVoltageBound\":495,")]
        [TestCase("\"upperVoltageBound\":525,")]
        [TestCase("\"lowerVoltageBound\":525,\"upperVoltageBound\":495,")]
        public void Parse_InvalidPointBoundsAreRejected(string bounds)
        {
            string json = "{\"lowerVoltageBound\":500,\"upperVoltageBound\":525," +
                "\"powerSystems\":[{\"name\":\"ОЭС\",\"blocks\":[{" +
                "\"controlPoints\":[{" + bounds + "\"name\":\"КП\",\"groups\":[]}" +
                "]}]}]}";
            Assert.Throws<InvalidDataException>(() => HourlyLayout.Parse(json));
        }

        /// <summary>
        /// Проверяет заголовки таблицы и имя КП при отсутствии исходных
        /// расчетных данных
        /// </summary>
        [Test]
        public void Model_EmptySourcesUsePointNameAndLayoutHeaders()
        {
            var group = new HourlyLayoutGroup("U сш",
                [ new HourlyLayoutColumn(VrdoPdg.Model.Storage
                    .HourlyLayoutColumnKind.BusVoltage, 564) ]);

            var point = new HourlyLayoutControlPoint("КП", [group]);

            var system = new HourlyLayoutPowerSystem("ОЭС Сибири",
                [[point]]);

            var layout = new HourlyLayout(500, 525, [system]);

            var model = new HourlyTableModel(layout,
                []);

            Assert.That(model.PowerSystems[0].Name, Is.EqualTo("ОЭС Сибири"));
            Assert.That(group.Caption, Is.EqualTo("U сш"));
            Assert.That(model.GetControlPointDescription(point),
                Is.EqualTo("КП"));
            Assert.That(model.GetObjectName(group.Columns[0]), Is.Null);
            Assert.That(HourlyLayout.Empty.PowerSystems, Is.Empty);
            Assert.That(HourlyLayout.Parse(EmptyJson).GetObservedObjects()
                .NodeNumbers, Is.Empty);
        }

        /// <summary>
        /// Проверяет обязательность схемы и источников данных при
        /// создании модели таблицы
        /// </summary>
        [Test]
        public void Model_RequiresLayoutAndSources()
        {
            Assert.Throws<ArgumentNullException>(() => new HourlyTableModel(
                null!, []));
            Assert.Throws<ArgumentNullException>(() => new HourlyTableModel(
                HourlyLayout.Empty, null!));
        }

        /// <summary>
        /// Проверяет различение узла и реактора с одинаковым номером в
        /// подписях объектов
        /// </summary>
        [Test]
        public void Model_ObjectNameDistinguishesNodeAndReactorWithSameNumber()
        {
            var scenario = new RegulationScenario();
            var s = scenario.CreateSession();
            var catalog = new MegapointCatalog(
                new Dictionary<int, string> { [9] = "Узел 9" },
                new Dictionary<int, string> { [9] = "Реактор 9" },
                []);

            var session = new SessionData(s.MegapointPath, s.SmpSmzuPath,
                s.SmpSmzuDocument, s.PowerSystems, s.ControlPoints, s.Devices,
                s.Schedule, s.InitialRegime, new Dictionary<int, int>(),
                s.FixedDeviceHours, s.LoadedAt, catalog);

            var model = HourlyTableModel.CreatePreview(HourlyLayout.Empty,
                session, session.InitialRegime);

            Assert.That(model.GetObjectName(new HourlyLayoutColumn(
                VrdoPdg.Model.Storage.HourlyLayoutColumnKind.Reactor, 9)),
                    Is.EqualTo("Реактор 9"));

            Assert.That(model.GetObjectName(new HourlyLayoutColumn(
                VrdoPdg.Model.Storage.HourlyLayoutColumnKind.BusVoltage, 9)),
                    Is.EqualTo("Узел 9"));
        }

        /// <summary>
        /// Проверяет обязательность зависимостей и корректность узла до
        /// изменения БД или JSON
        /// </summary>
        [Test]
        public void NodeService_ValidatesDependenciesAndNodeBeforeWriting()
        {
            var scenario = new RegulationScenario();
            string path = Path.Combine(Path.GetTempPath(),
                "vrdo_node_" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, EmptyJson);

            try
            {
                var storage = new HourlyLayoutStorage(path);
                Assert.Throws<ArgumentNullException>(() =>
                    new ControlPointNodeService(
                        null!, storage, scenario.Protocol));

                Assert.Throws<ArgumentNullException>(() =>
                    new ControlPointNodeService(scenario.Repository, null!,
                        scenario.Protocol));

                Assert.Throws<ArgumentNullException>(() =>
                    new ControlPointNodeService(
                        scenario.Repository, storage, null!));

                var service = new ControlPointNodeService(scenario.Repository,
                    storage, scenario.Protocol);

                Assert.Throws<VrdoException>(() => service.Save(1, 0, null));
                Assert.Throws<VrdoException>(() => service.Save(1, 565,
                    MegapointCatalog.Empty));

                var catalog = new MegapointCatalog(
                    new Dictionary<int, string> { [565] = "Новый узел" },
                    new Dictionary<int, string>(),
                    []);

                var (Point, Layout) = service.Save(1, 565, catalog);
                Assert.That(Point.MainNode!.Number, Is.EqualTo(565));
                Assert.That(Layout.GetObservedObjects().NodeNumbers,
                    Does.Contain(565));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
