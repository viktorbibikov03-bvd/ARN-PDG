namespace VrdoPdg.View.Layout
{
    /// <summary>
    /// Столбец таблицы по часам: вид значения и номер узла или реактора в МТ
    /// </summary>
    /// <remarks>
    /// Создает столбец
    /// </remarks>
    /// <param name="kind">Вид значения</param>
    /// <param name="number">Номер узла (ny) или реактора (Id)</param>
    internal sealed class HourlyLayoutColumn(
        Model.Storage.HourlyLayoutColumnKind kind, int number)
    {

        /// <summary>
        /// Вид значения
        /// </summary>
        public Model.Storage.HourlyLayoutColumnKind Kind { get; } = kind;

        /// <summary>
        /// Номер узла (ny) или реактора (Id)
        /// </summary>
        public int Number { get; } = number;

        /// <summary>
        /// Признак столбца реактора
        /// </summary>
        public bool IsReactor => Kind ==
            Model.Storage.HourlyLayoutColumnKind.Reactor;
    }
}
