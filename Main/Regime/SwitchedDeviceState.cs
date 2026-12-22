namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Состояние коммутируемого СКРМ по данным таблицы «Реакторы» МТ
    /// </summary>
    /// <remarks>
    /// Создает состояние коммутируемого СКРМ
    /// </remarks>
    /// <param name="isOn">Признак состояния «Включено»</param>
    /// <param name="reactivePower">Расчетная реактивная мощность</param>
    public sealed class SwitchedDeviceState(bool isOn, double reactivePower)
    {

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; } = isOn;

        /// <summary>
        /// Расчетная реактивная мощность, Мвар
        /// </summary>
        public double ReactivePower { get; } = reactivePower;
    }
}
