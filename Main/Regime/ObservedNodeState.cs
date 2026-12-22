namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Значения наблюдаемого узла таблицы «Узлы» МТ в определенном часе суток
    /// </summary>
    /// <remarks>
    /// Создает значения узла
    /// </remarks>
    /// <param name="nodeNumber">Номер узла</param>
    /// <param name="hour">Час суток</param>
    /// <param name="isOn">Признак включенного узла</param>
    /// <param name="voltage">Расчетное напряжение, кВ</param>
    /// <param name="setVoltage">Заданное напряжение, кВ</param>
    /// <param name="minReactivePower">Минимальная генерация Q</param>
    public sealed class ObservedNodeState(int nodeNumber, int hour, bool isOn,
        double voltage, double setVoltage, double minReactivePower)
    {

        /// <summary>
        /// Номер узла
        /// </summary>
        public int NodeNumber { get; } = nodeNumber;

        /// <summary>
        /// Час суток
        /// </summary>
        public int Hour { get; } = hour;

        /// <summary>
        /// Признак включенного узла
        /// </summary>
        public bool IsOn { get; } = isOn;

        /// <summary>
        /// Расчетное напряжение, кВ; 0 для отключенного узла
        /// </summary>
        public double Voltage { get; } = voltage;

        /// <summary>
        /// Заданное напряжение, кВ
        /// </summary>
        public double SetVoltage { get; } = setVoltage;

        /// <summary>
        /// Минимальная генерация Q, Мвар
        /// </summary>
        public double MinReactivePower { get; } = minReactivePower;
    }
}
