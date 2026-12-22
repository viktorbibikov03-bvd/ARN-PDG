namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Значения строки узла таблицы «Узлы» МТ
    /// </summary>
    /// <remarks>
    /// Создает значения строки узла
    /// </remarks>
    /// <param name="isOn">Признак включенного узла</param>
    /// <param name="voltage">Расчетное напряжение (vras), кВ</param>
    /// <param name="setVoltage">Заданное напряжение (vzd), кВ</param>
    /// <param name="minReactivePower">Минимальная генерация
    /// Q (qmin)</param>
    /// <param name="nominalVoltage">Номинальное напряжение</param>
    public sealed class NodeState(bool isOn, double voltage, double setVoltage,
        double minReactivePower, double? nominalVoltage = null)
    {

        /// <summary>
        /// Признак включенного узла
        /// </summary>
        public bool IsOn { get; } = isOn;

        /// <summary>
        /// Расчетное напряжение (vras), кВ
        /// </summary>
        public double Voltage { get; } = voltage;

        /// <summary>
        /// Заданное напряжение (vzd), кВ
        /// </summary>
        public double SetVoltage { get; } = setVoltage;

        /// <summary>
        /// Минимальная генерация Q (qmin), Мвар
        /// </summary>
        public double MinReactivePower { get; } = minReactivePower;

        /// <summary>
        /// Номинальное напряжение узла Uном из расчетной модели
        /// </summary>
        public double? NominalVoltage { get; } = nominalVoltage;
    }
}
