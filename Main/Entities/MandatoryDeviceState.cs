namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Неизменяемое эффективное состояние устройства в конкретном часе
    /// </summary>
    /// <remarks>
    /// Создает эффективное состояние
    /// </remarks>
    /// <param name="device">СКРМ</param>
    /// <param name="hour">Час</param>
    /// <param name="isOn">Включенное состояние</param>
    /// <param name="fromCsv">Приоритетная команда
    /// состояния из smp_smzu.csv</param>
    public sealed class MandatoryDeviceState(
        Device device, int hour, bool isOn, bool fromCsv)
    {

        /// <summary>
        /// СКРМ
        /// </summary>
        public Device Device { get; } = device;

        /// <summary>
        /// Час
        /// </summary>
        public int Hour { get; } = hour;

        /// <summary>
        /// Требуемое состояние
        /// </summary>
        public bool IsOn { get; } = isOn;

        /// <summary>
        /// Источник — приоритетная команда CSV
        /// </summary>
        public bool FromCsv { get; } = fromCsv;
    }
}
