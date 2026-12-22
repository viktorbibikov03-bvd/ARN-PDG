namespace VrdoPdg.Model.Regime
{
    /// <summary>
    /// Состояние и загрузка генератора: таблица «Генераторы УР» и строка узла
    /// подключения в таблице «Узлы» МТ
    /// </summary>
    /// <remarks>
    /// Создает состояние генератора
    /// </remarks>
    /// <param name="isOn">Признак состояния «Включено»</param>
    /// <param name="nodeNumber">Номер узла подключения генератора</param>
    /// <param name="reactivePower">Реактивная мощность
    /// генерации узла (qg)</param>
    /// <param name="setVoltage">Заданное напряжение узла (vzd)</param>
    /// <param name="minReactivePower">Минимальная генерация
    /// Q узла (qmin)</param>
    /// <param name="maxReactivePower">Максимальная генерация
    /// Q узла (qmax)</param>
    public sealed class GeneratorState(bool isOn, int nodeNumber, double reactivePower,
        double setVoltage, double minReactivePower, double maxReactivePower)
    {

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; } = isOn;

        /// <summary>
        /// Номер узла подключения генератора
        /// </summary>
        public int NodeNumber { get; } = nodeNumber;

        /// <summary>
        /// Реактивная мощность, Мвар.
        /// </summary>
        public double ReactivePower { get; } = reactivePower;

        /// <summary>
        /// Заданное напряжение на шинах генератора, кВ.
        /// </summary>
        public double SetVoltage { get; } = setVoltage;

        /// <summary>
        /// Минимальная генерация Q узла подключения (qmin), Мвар.
        /// </summary>
        public double MinReactivePower { get; } = minReactivePower;

        /// <summary>
        /// Максимальная генерация Q узла подключения (qmax), Мвар.
        /// </summary>
        public double MaxReactivePower { get; } = maxReactivePower;
    }
}
