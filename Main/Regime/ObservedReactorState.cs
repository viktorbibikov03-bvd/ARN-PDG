namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Состояние наблюдаемого реактора таблицы «Реакторы» МТ в определенном
    /// часе суток
    /// </summary>
    /// <remarks>
    /// Создает состояние реактора
    /// </remarks>
    /// <param name="reactorNumber">Номер реактора</param>
    /// <param name="hour">Час суток</param>
    /// <param name="isOn">Признак состояния «Включено»</param>
    public sealed class ObservedReactorState(int reactorNumber, int hour, bool isOn)
    {

        /// <summary>
        /// Номер реактора
        /// </summary>
        public int ReactorNumber { get; } = reactorNumber;

        /// <summary>
        /// Час суток
        /// </summary>
        public int Hour { get; } = hour;

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; } = isOn;
    }
}
