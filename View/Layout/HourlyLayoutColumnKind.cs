namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// Вид столбца таблицы по часам: какое значение МТ выводится в столбце
    /// </summary>
    internal enum HourlyLayoutColumnKind
    {
        /// <summary>
        /// Напряжение на шинах
        /// </summary>
        BusVoltage,

        /// <summary>
        /// Заданное напряжение узла управляемого СКРМ
        /// </summary>
        SetVoltage,

        /// <summary>
        /// Загрузка управляемого СКРМ
        /// </summary>
        ReactivePower,

        /// <summary>
        /// Состояние реактора (sta таблицы «Реакторы»): «Вкл» или «Откл»
        /// </summary>
        Reactor,

        /// <summary>
        /// Напряжение генератора
        /// </summary>
        GeneratorVoltage
    }
}
