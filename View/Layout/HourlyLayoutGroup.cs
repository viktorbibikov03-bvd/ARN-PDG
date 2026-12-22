using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// Раздел КП в таблице по часам: «U сш», «СКРМ» или «U ген» со своими
    /// столбцами
    /// </summary>
    /// <remarks>
    /// Создает раздел
    /// </remarks>
    /// <param name="caption">Подпись раздела</param>
    /// <param name="columns">Столбцы раздела</param>
    [SuppressMessage("Performance", "CA1812",
        Justification = "Объекты настроек создаются System.Text.Json при " +
            "десериализации JSON.")]
    internal sealed class HourlyLayoutGroup(string caption,
        IReadOnlyList<HourlyLayoutColumn> columns)
    {

        /// <summary>
        /// Подпись раздела
        /// </summary>
        public string Caption { get; } = caption;

        /// <summary>
        /// Столбцы раздела
        /// </summary>
        public IReadOnlyList<HourlyLayoutColumn> Columns { get; } = columns;
    }
}
