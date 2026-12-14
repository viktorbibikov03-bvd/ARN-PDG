using System;
using System.Collections.Generic;
using System.Linq;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;

namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// Данные таблиц по часам: схема таблиц из файла «Анализ.xlsx» и
    /// источники значений — один для предпросмотра или два для сравнения
    /// расчетов.
    /// </summary>
    internal sealed class HourlyTableModel
    {
        /// <summary>
        /// Резервные границы для неизменной схемы таблицы.
        /// </summary>
        private readonly Dictionary<
            (double Lower, double Upper, int Hour), VoltageBounds>
            _fallbackBounds = new Dictionary<
            (double Lower, double Upper, int Hour), VoltageBounds>();

        /// <summary>
        /// Создает данные таблиц.
        /// </summary>
        /// <param name="layout">
        /// Схема таблиц.
        /// </param>
        /// <param name="sources">
        /// Источники значений.
        /// </param>
        public HourlyTableModel(HourlyLayout layout,
            IReadOnlyList<HourlyValueSource> sources)
        {
            Layout = layout ?? throw new ArgumentNullException(
                nameof(layout));
            Sources = sources ?? throw new ArgumentNullException(
                nameof(sources));
        }

        /// <summary>
        /// Схема таблиц.
        /// </summary>
        public HourlyLayout Layout { get; }

        /// <summary>
        /// Источники значений.
        /// </summary>
        public IReadOnlyList<HourlyValueSource> Sources { get; }

        /// <summary>
        /// Энергосистемы схемы таблиц.
        /// </summary>
        public IReadOnlyList<HourlyLayoutPowerSystem> PowerSystems =>
            Layout.PowerSystems;

        /// <summary>
        /// Возвращает название объекта из МТ, различая номера узлов и
        /// реакторов. При сравнении сохраняет разные имена из обоих сеансов.
        /// </summary>
        /// <param name="column">
        /// Объект столбца схемы таблиц.
        /// </param>
        /// <returns>
        /// Названия из МТ либо null, если объект не найден ни в одном сеансе.
        /// </returns>
        public string? GetObjectName(HourlyLayoutColumn column)
        {
            string[] names = Sources.Select(source =>
                column.Kind == HourlyLayoutColumnKind.Reactor
                ? source.Catalog.GetReactorName(column.Number)
                : source.Catalog.GetNodeName(column.Number))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!).Distinct().ToArray();
            return names.Length == 0 ? null
                : string.Join(Environment.NewLine, names);
        }

        /// <summary>
        /// Создает данные предпросмотра режима до или после расчета.
        /// </summary>
        /// <param name="layout">
        /// Схема таблиц.
        /// </param>
        /// <param name="session">
        /// Исходные данные сеанса.
        /// </param>
        /// <param name="regime">
        /// Режим по часам.
        /// </param>
        /// <returns>
        /// Данные таблиц.
        /// </returns>
        public static HourlyTableModel CreatePreview(HourlyLayout layout,
            SessionData session, RegimeSnapshot regime)
        {
            return new HourlyTableModel(layout,
                new[] { new HourlyValueSource(regime, session) });
        }

        /// <summary>
        /// Создает данные сравнения режимов после двух расчетов.
        /// </summary>
        /// <param name="layout">
        /// Схема таблиц.
        /// </param>
        /// <param name="first">
        /// Первый расчет.
        /// </param>
        /// <param name="second">
        /// Второй расчет.
        /// </param>
        /// <returns>
        /// Данные таблиц.
        /// </returns>
        public static HourlyTableModel CreateComparison(HourlyLayout layout,
            CalculationResult first, CalculationResult second)
        {
            HourlyValueSource[] sources =
            {
                new HourlyValueSource(first.After, first.Session),
                new HourlyValueSource(second.After, second.Session)
            };
            return new HourlyTableModel(layout, sources);
        }

        /// <summary>
        /// Возвращает границы напряжения на шинах: график КП БД, в который
        /// входит узел, для остальных узлов — границы КП схемы таблиц или
        /// общие границы схемы
        /// </summary>
        /// <param name="source">
        /// Источник значений
        /// </param>
        /// <param name="controlPoint">
        /// КП схемы таблиц
        /// </param>
        /// <param name="nodeNumber">
        /// Номер узла
        /// </param>
        /// <param name="hour">
        /// Час суток (1–24)
        /// </param>
        /// <returns>
        /// Границы напряжения
        /// </returns>
        public VoltageBounds GetBounds(HourlyValueSource source,
            HourlyLayoutControlPoint controlPoint, int nodeNumber, int hour)
        {
            VoltageBounds? bounds = source.GetScheduleBounds(nodeNumber,
                hour);
            if (bounds != null)
            {
                return bounds;
            }

            var key = (controlPoint.LowerVoltageBound
                ?? Layout.LowerVoltageBound, controlPoint.UpperVoltageBound
                ?? Layout.UpperVoltageBound, hour);
            if (!_fallbackBounds.TryGetValue(key, out bounds))
            {
                bounds = new VoltageBounds(0, hour, key.Item1, key.Item2,
                    DateTime.MinValue);
                _fallbackBounds.Add(key, bounds);
            }

            return bounds;
        }
    }
}
