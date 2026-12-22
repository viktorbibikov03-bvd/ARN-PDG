namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Режим СКРМ: состояние и загрузка СКРМ в определенном часе суток
    /// </summary>
    /// <remarks>
    /// Создает режим СКРМ
    /// </remarks>
    /// <param name="deviceId">Код СКРМ</param>
    /// <param name="hour">Час суток</param>
    /// <param name="isOn">Признак состояния «Включено»</param>
    /// <param name="reactivePower">Загрузка по реактивной мощности</param>
    /// <param name="minReactivePower">Нижний предел реактивной
    /// мощности</param>
    /// <param name="maxReactivePower">Верхний предел реактивной
    /// мощности</param>
    /// <param name="setVoltage">Заданное напряжение, кВ</param>
    /// <param name="isFixed">Признак состояния,
    /// заданного в файле smp_smzu.csv</param>
    public sealed class DeviceMode(int deviceId, int hour, bool isOn,
        double? reactivePower, double? minReactivePower,
        double? maxReactivePower, double? setVoltage, bool isFixed)
    {

        /// <summary>
        /// Код СКРМ
        /// </summary>
        public int DeviceId { get; } = deviceId;

        /// <summary>
        /// Час суток
        /// </summary>
        public int Hour { get; } = hour;

        /// <summary>
        /// Признак состояния «Включено»
        /// </summary>
        public bool IsOn { get; } = isOn;

        /// <summary>
        /// Загрузка по реактивной мощности, Мвар
        /// </summary>
        public double? ReactivePower { get; } = reactivePower;

        /// <summary>
        /// Нижний предел реактивной мощности, Мвар
        /// </summary>
        public double? MinReactivePower { get; } = minReactivePower;

        /// <summary>
        /// Верхний предел реактивной мощности, Мвар
        /// </summary>
        public double? MaxReactivePower { get; } = maxReactivePower;

        /// <summary>
        /// Заданное напряжение в узле СКРМ или на шинах генератора, кВ
        /// </summary>
        public double? SetVoltage { get; } = setVoltage;

        /// <summary>
        /// Признак состояния, заданного в файле smp_smzu.csv
        /// </summary>
        public bool IsFixed { get; } = isFixed;
    }
}
