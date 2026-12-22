using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// КП в таблице по часам: наименование, разделы со столбцами и, при
    /// необходимости, свои границы напряжения на шинах, например для КП
    /// класса напряжения 220 кВ
    /// </summary>
    /// <remarks>
    /// Создает КП
    /// </remarks>
    /// <param name="name">Наименование КП</param>
    /// <param name="groups">Разделы КП</param>
    /// <param name="lowerVoltageBound">Нижняя граница напряжения на
    /// шинах КП, кВ; <c>null</c> — общая</param>
    /// <param name="upperVoltageBound">Верхняя граница напряжения на
    /// шинах КП, кВ; <c>null</c> — общая</param>
    [SuppressMessage("Performance", "CA1812",
        Justification = "Объекты настроек создаются System.Text.Json при " +
            "десериализации JSON.")]
    internal sealed class HourlyLayoutControlPoint(string name,
        IReadOnlyList<HourlyLayoutGroup> groups,
        double? lowerVoltageBound = null, double? upperVoltageBound = null)
    {

        /// <summary>
        /// Наименование КП
        /// </summary>
        public string Name { get; } = name;

        /// <summary>
        /// Разделы КП
        /// </summary>
        public IReadOnlyList<HourlyLayoutGroup> Groups { get; } = groups;

        /// <summary>
        /// Нижняя граница напряжения на шинах КП, кВ; <c>null</c> —
        /// используется граница схемы таблиц
        /// </summary>
        public double? LowerVoltageBound { get; } = lowerVoltageBound;

        /// <summary>
        /// Верхняя граница напряжения на шинах КП, кВ; <c>null</c> —
        /// используется граница схемы таблиц
        /// </summary>
        public double? UpperVoltageBound { get; } = upperVoltageBound;

        /// <summary>
        /// Признак КП со своими границами напряжения
        /// </summary>
        public bool HasOwnBounds =>
            LowerVoltageBound.HasValue && UpperVoltageBound.HasValue;
    }
}
