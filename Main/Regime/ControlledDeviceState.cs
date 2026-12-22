namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Состояние и загрузка управляемого СКРМ по данным таблицы «Узлы» МТ
    /// </summary>
    /// <remarks>
    /// Создает состояние управляемого СКРМ
    /// </remarks>
    /// <param name="isOn">Признак состояния «Включено»</param>
    /// <param name="reactivePower">Загрузка по реактивной мощности</param>
    /// <param name="minReactivePower">Нижний предел
    /// реактивной мощности</param>
    /// <param name="maxReactivePower">Верхний предел
    /// реактивной мощности</param>
    /// <param name="setVoltage">Заданное напряжение в узле</param>
    public sealed class ControlledDeviceState(bool isOn, double reactivePower,
        double minReactivePower, double maxReactivePower,
        double setVoltage)
    {

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; } = isOn;

        /// <summary>
        /// Загрузка по реактивной мощности, Мвар
        /// </summary>
        public double ReactivePower { get; } = reactivePower;

        /// <summary>
        /// Нижний предел реактивной мощности (Qmin), Мвар
        /// </summary>
        public double MinReactivePower { get; } = minReactivePower;

        /// <summary>
        /// Верхний предел реактивной мощности (Qmax), Мвар
        /// </summary>
        public double MaxReactivePower { get; } = maxReactivePower;

        /// <summary>
        /// Заданное напряжение в узле, кВ
        /// </summary>
        public double SetVoltage { get; } = setVoltage;
    }
}
