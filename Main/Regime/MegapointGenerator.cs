namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Генератор таблицы «Генераторы УР» МТ
    /// </summary>
    /// <remarks>
    /// Создает генератор
    /// </remarks>
    /// <param name="number">Номер генератора (Num)</param>
    /// <param name="nodeNumber">Номер узла подключения (Node) —
    /// номер узла ny таблицы «Узлы»</param>
    /// <param name="name">Наименование генератора</param>
    public sealed class MegapointGenerator(
        int number, int nodeNumber, string name)
    {

        /// <summary>
        /// Номер генератора (Num)
        /// </summary>
        public int Number { get; } = number;

        /// <summary>
        /// Номер узла подключения (Node) — номер узла ny таблицы «Узлы»
        /// </summary>
        public int NodeNumber { get; } = nodeNumber;

        /// <summary>
        /// Наименование генератора
        /// </summary>
        public string Name { get; } = name ?? string.Empty;
    }
}
