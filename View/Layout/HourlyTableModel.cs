using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Model.Storage;

namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// Данные таблиц по часам: схема таблиц из файла «Анализ.xlsx» и
    /// источники значений — один для предпросмотра или два для сравнения
    /// расчетов
    /// </summary>
    internal sealed class HourlyTableModel
    {
        /// <summary>
        /// Резервные границы для неизменной схемы таблицы
        /// </summary>
        private readonly Dictionary<
            (double Lower, double Upper, int Hour), VoltageBounds>
            _fallbackBounds = new Dictionary<
            (double Lower, double Upper, int Hour), VoltageBounds>();

        /// <summary>
        /// Коды КП по номеру источника и номеру узла. Индексы сеансов
        /// независимы, даже если номера узлов совпадают
        /// </summary>
        private readonly Dictionary<(int Source, int Node), int>
            _controlPointByNode =
                new Dictionary<(int Source, int Node), int>();

        /// <summary>
        /// Создает данные таблиц
        /// </summary>
        /// <param name="layout">Схема таблиц</param>
        /// <param name="sources">Источники значений</param>
        public HourlyTableModel(HourlyLayout layout,
            IReadOnlyList<(RegimeSnapshot Regime, SessionData Session)>
                sources)
        {
            Layout = layout
                ?? throw new ArgumentNullException(nameof(layout));
            Sources = sources?.ToArray()
                ?? throw new ArgumentNullException(nameof(sources));
            for (int index = 0; index < Sources.Count; index++)
            {
                foreach (ControlPoint point in Sources[index].Session.
                    ControlPoints)
                {
                    foreach (ControlPointNode node in point.Nodes)
                    {
                        _controlPointByNode.TryAdd((index, node.Number),
                            point.Id);
                    }
                }
            }
        }

        /// <summary>
        /// Схема таблиц
        /// </summary>
        public HourlyLayout Layout { get; }

        /// <summary>
        /// Источники значений
        /// </summary>
        public IReadOnlyList<(RegimeSnapshot Regime, SessionData Session)>
            Sources { get; }

        /// <summary>
        /// Энергосистемы схемы таблиц
        /// </summary>
        public IReadOnlyList<HourlyLayoutPowerSystem> PowerSystems =>
            Layout.PowerSystems;

        /// <summary>
        /// Возвращает название объекта из МТ, различая номера узлов и
        /// реакторов. При сравнении сохраняет разные имена из обоих сеансов
        /// </summary>
        /// <param name="column">Объект столбца схемы таблиц</param>
        /// <returns>Названия из МТ либо null, если объект не найден
        /// ни в одном сеансе</returns>
        public string? GetObjectName(HourlyLayoutColumn column)
        {
            string[] names = Sources.Select(source =>
                column.Kind == HourlyLayoutColumnKind.Reactor
                    ? source.Session.Catalog.GetReactorName(column.Number)
                    : source.Session.Catalog.GetNodeName(column.Number))
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                            .Select(name => name!).Distinct().ToArray();

            return names.Length == 0
                ? null
                : string.Join(Environment.NewLine, names);
        }

        /// <summary>
        /// Возвращает названия шин из МТ и фактические границы графиков.
        /// При изменении границ указывает интервалы часов; при сравнении
        /// сохраняет различия между верхними и нижними значениями
        /// </summary>
        /// <param name="controlPoint">КП схемы таблиц</param>
        /// <returns>Подсказка к наименованию КП</returns>
        public string GetControlPointDescription(
            HourlyLayoutControlPoint controlPoint)
        {
            int[] nodes = controlPoint.Groups.SelectMany(group =>
                group.Columns).Where(column => column.Kind ==
                HourlyLayoutColumnKind.BusVoltage).Select(column =>
                column.Number).Distinct().DefaultIfEmpty(0).ToArray();

            string[] descriptions = Enumerable.Range(0, Sources.Count)
                .Select(index => string.Join(Environment.NewLine,
                    nodes.Select(node => DescribeControlPoint(index,
                        controlPoint, node)).Distinct())).ToArray();

            if (descriptions.Length == 0)
            {
                return controlPoint.Name;
            }

            if (descriptions.Distinct().Count() == 1)
            {
                return descriptions[0];
            }

            return string.Join(Environment.NewLine, descriptions.Select(
                (text, index) => (index == 0 ? "Сверху: " : "Снизу: ") + text));
        }

        /// <summary>
        /// Формирует подпись узла с диапазоном за сутки либо с отдельными
        /// диапазонами для последовательных интервалов часов
        /// </summary>
        /// <param name="sourceIndex">Индекс режима и графиков</param>
        /// <param name="controlPoint">КП схемы таблиц</param>
        /// <param name="nodeNumber">Номер узла шин</param>
        /// <returns>Название и границы напряжения</returns>
        private string DescribeControlPoint(int sourceIndex,
            HourlyLayoutControlPoint controlPoint, int nodeNumber)
        {
            string? name = Sources[sourceIndex].Session.Catalog.GetNodeName(
                nodeNumber);

            if (string.IsNullOrWhiteSpace(name))
            {
                name = controlPoint.Name;
            }

            var intervals = new List<string>();
            int first = 1;
            VoltageBounds bounds = GetBounds(sourceIndex, controlPoint,
                nodeNumber, first);

            for (int hour = 2; hour <= RegimeSnapshot.HourCount + 1; hour++)
            {
                VoltageBounds? next = hour <= RegimeSnapshot.HourCount
                    ? GetBounds(sourceIndex, controlPoint, nodeNumber, hour)
                    : null;

                if (next != null && next.LowerBound == bounds.LowerBound &&
                    next.UpperBound == bounds.UpperBound)
                {
                    continue;
                }

                string limits = " (" + bounds.LowerBound.ToString("0.##",
                    CultureInfo.CurrentCulture) + " - " +
                    bounds.UpperBound.ToString("0.##",
                    CultureInfo.CurrentCulture) + ")";

                if (first == 1 && hour == RegimeSnapshot.HourCount + 1)
                {
                    return name.Trim() + limits;
                }

                string hours = first == hour - 1
                    ? first.ToString()
                    : first + "–" + (hour - 1);

                string prefix = first == hour - 1
                    ? "Час "
                    : "Часы ";

                intervals.Add(prefix + hours + ":" + limits);

                if (next != null)
                {
                    first = hour;
                    bounds = next;
                }
            }

            return name.Trim() + Environment.NewLine +
                string.Join(Environment.NewLine, intervals);
        }

        /// <summary>
        /// Создает данные предпросмотра режима до или после расчета
        /// </summary>
        /// <param name="layout">Схема таблиц</param>
        /// <param name="session">Исходные данные сеанса</param>
        /// <param name="regime">Режим по часам</param>
        /// <returns>Данные таблиц</returns>
        public static HourlyTableModel CreatePreview(HourlyLayout layout,
            SessionData session, RegimeSnapshot regime)
        {
            return new HourlyTableModel(layout,
                new[] { (regime, session) });
        }

        /// <summary>
        /// Создает данные сравнения режимов после двух расчетов
        /// </summary>
        /// <param name="layout">Схема таблиц</param>
        /// <param name="first">Первый расчет</param>
        /// <param name="second">Второй расчет</param>
        /// <returns>Данные таблиц</returns>
        public static HourlyTableModel CreateComparison(HourlyLayout layout,
            CalculationResult first, CalculationResult second)
        {
            var sources = new[]
            {
                (first.After, first.Session),
                (second.After, second.Session)
            };

            return new HourlyTableModel(layout, sources);
        }

        /// <summary>
        /// Возвращает границы напряжения на шинах: график КП БД, в который
        /// входит узел, для остальных узлов — границы КП схемы таблиц или
        /// общие границы схемы
        /// </summary>
        /// <param name="sourceIndex">Индекс источника значений</param>
        /// <param name="controlPoint">КП схемы таблиц</param>
        /// <param name="nodeNumber">Номер узла</param>
        /// <param name="hour">Час суток</param>
        /// <returns>Границы напряжения</returns>
        public VoltageBounds GetBounds(int sourceIndex,
            HourlyLayoutControlPoint controlPoint, int nodeNumber, int hour)
        {
            SessionData session = Sources[sourceIndex].Session;
            VoltageBounds? bounds = _controlPointByNode.TryGetValue(
                (sourceIndex, nodeNumber), out int pointId)
                    ? session.Schedule.GetBounds(pointId, hour)
                    : null;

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
