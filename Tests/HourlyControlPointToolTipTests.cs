using System;
using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Model.Storage;
using VrdoPdg.Tests.Fakes;
using VrdoPdg.View.Layout;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки наименований КП и фактических графиков в подсказках.
    /// </summary>
    [TestFixture]
    public sealed class HourlyControlPointToolTipTests
    {
        /// <summary>
        /// Подсказка берет название из МТ и границы сеанса вместо резерва.
        /// </summary>
        [Test]
        public void Description_UsesMegapointNameAndSchedule()
        {
            var model = Model(Source("ПС Иркутская", 495));

            Assert.That(model.GetControlPointDescription(Point()),
                Is.EqualTo("ПС Иркутская (495 - 525)"));
        }

        /// <summary>
        /// Различные диапазоны не объединяются в ложный общий диапазон.
        /// Последний час и отдельный час сохраняются.
        /// </summary>
        [Test]
        public void Description_VariableSchedule_ListsHourIntervals()
        {
            var model = Model(Source("ПС Иркутская", 495, true));

            string text = model.GetControlPointDescription(Point());

            Assert.That(text, Is.EqualTo("ПС Иркутская"
                + Environment.NewLine + "Часы 1–5: (495 - 525)"
                + Environment.NewLine + "Часы 6–23: (500 - 525)"
                + Environment.NewLine + "Час 24: (490 - 525)"));
        }

        /// <summary>
        /// Без имени МТ и графика используются имя КП и границы схемы.
        /// </summary>
        [Test]
        public void Description_MissingData_UsesLayoutFallback()
        {
            var scenario = new RegulationScenario();
            scenario.ControlPointsWithoutSchedule.Add(
                RegulationScenario.ControlPointId);
            var session = scenario.CreateSession();
            var model = HourlyTableModel.CreatePreview(Layout(), session,
                session.InitialRegime);

            Assert.That(model.GetControlPointDescription(Point()),
                Is.EqualTo("Иркутская (470 - 490)"));
        }

        /// <summary>
        /// Сравнение сохраняет отличия графиков двух расчетов.
        /// </summary>
        [Test]
        public void Description_Comparison_KeepsDifferentSchedules()
        {
            var model = Model(Source("ПС Иркутская", 495),
                Source("ПС Иркутская", 500));

            Assert.That(model.GetControlPointDescription(Point()),
                Is.EqualTo("Сверху: ПС Иркутская (495 - 525)"
                + Environment.NewLine
                + "Снизу: ПС Иркутская (500 - 525)"));
        }

        /// <summary>
        /// Одинаковые данные двух расчетов выводятся один раз.
        /// </summary>
        [Test]
        public void Description_Comparison_DeduplicatesEqualSchedules()
        {
            var model = Model(Source("ПС Иркутская", 495),
                Source("ПС Иркутская", 495));

            Assert.That(model.GetControlPointDescription(Point()),
                Is.EqualTo("ПС Иркутская (495 - 525)"));
        }

        /// <summary>
        /// В заголовке КП используются шины, а не первый столбец СКРМ.
        /// </summary>
        [Test]
        public void Description_ReactorBeforeBus_UsesBusName()
        {
            var point = new HourlyLayoutControlPoint("Иркутская", new[]
            {
                new HourlyLayoutGroup("СКРМ", new[]
                {
                    new HourlyLayoutColumn(HourlyLayoutColumnKind.Reactor,
                        RegulationScenario.ReactorNumber)
                }),
                Point().Groups[0]
            });

            Assert.That(Model(Source("ПС Иркутская", 495))
                .GetControlPointDescription(point),
                Is.EqualTo("ПС Иркутская (495 - 525)"));
        }

        /// <summary>
        /// Создает схему с резервными границами, отличными от графика.
        /// </summary>
        /// <returns>Схема таблицы.</returns>
        private static HourlyLayout Layout()
        {
            return new HourlyLayout(470, 490,
                new HourlyLayoutPowerSystem[0]);
        }

        /// <summary>
        /// Создает КП схемы с основным узлом тестового сеанса.
        /// </summary>
        /// <returns>КП схемы.</returns>
        private static HourlyLayoutControlPoint Point()
        {
            return new HourlyLayoutControlPoint("Иркутская", new[]
            {
                new HourlyLayoutGroup("U сш", new[]
                {
                    new HourlyLayoutColumn(HourlyLayoutColumnKind.BusVoltage,
                        RegulationScenario.MainNode)
                })
            });
        }

        /// <summary>
        /// Создает модель из одного или двух независимых источников.
        /// </summary>
        /// <param name="sources">Источники режимов и графиков.</param>
        /// <returns>Модель таблицы.</returns>
        private static HourlyTableModel Model(
            params (RegimeSnapshot Regime, SessionData Session)[] sources)
        {
            return new HourlyTableModel(Layout(), sources);
        }

        /// <summary>
        /// Создает источник с именем узла и заданным почасовым графиком.
        /// </summary>
        /// <param name="name">Название узла из МТ.</param>
        /// <param name="lower">Нижняя граница первых часов.</param>
        /// <param name="variable">График изменяется в часах 6 и 24.</param>
        /// <returns>Источник таблицы.</returns>
        private static (RegimeSnapshot Regime, SessionData Session) Source(
            string name, double lower, bool variable = false)
        {
            SessionData original = new RegulationScenario().CreateSession();
            var bounds = Enumerable.Range(1, 24).Select(hour =>
                new VoltageBounds(RegulationScenario.ControlPointId, hour,
                    variable && hour == 24 ? 490
                    : variable && hour >= 6 ? 500 : lower, 525,
                    DateTime.MinValue));
            var catalog = new MegapointCatalog(new Dictionary<int, string>
            {
                [RegulationScenario.MainNode] = name
            }, new Dictionary<int, string>(), new MegapointGenerator[0]);
            var session = new SessionData(original.MegapointPath,
                original.SmpSmzuPath, original.SmpSmzuDocument,
                original.PowerSystems, original.ControlPoints,
                original.Devices, new VoltageSchedule(bounds),
                original.InitialRegime, new Dictionary<int, int>(),
                original.FixedDeviceHours, original.LoadedAt, catalog);
            return (session.InitialRegime, session);
        }
    }
}
