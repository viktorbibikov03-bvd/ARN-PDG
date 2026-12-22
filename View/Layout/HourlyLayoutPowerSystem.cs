using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// Энергосистема в таблице по часам: блоки КП, выводимые один под другим
    /// </summary>
    /// <remarks>
    /// Создает энергосистему
    /// </remarks>
    /// <param name="name">Наименование энергосистемы</param>
    /// <param name="blocks">Блоки КП</param>
    [SuppressMessage("Performance", "CA1812",
        Justification = "Объекты настроек создаются System.Text.Json при " +
            "десериализации JSON.")]
    internal sealed class HourlyLayoutPowerSystem(string name,
        IReadOnlyList<IReadOnlyList<HourlyLayoutControlPoint>> blocks)
    {

        /// <summary>
        /// Наименование энергосистемы
        /// </summary>
        public string Name { get; } = name;

        /// <summary>
        /// Списки КП отдельных блоков таблицы
        /// </summary>
        public IReadOnlyList<IReadOnlyList<HourlyLayoutControlPoint>>
            Blocks
        { get; } = blocks;
    }
}
