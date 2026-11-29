namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Неизменяемое эффективное положение устройства в конкретном часе
    /// расчета.
    /// </summary>
    public sealed class MandatoryDeviceState
    {
        /// <summary>
        /// Создает эффективное положение.
        /// </summary>
        /// <param name="device">
        /// СКРМ.
        /// </param>
        /// <param name="hour">
        /// Час.
        /// </param>
        /// <param name="isOn">
        /// Включенное состояние.
        /// </param>
        /// <param name="fromCsv">
        /// Приоритетная команда состояния из smp_smzu.csv.
        /// </param>
        public MandatoryDeviceState(Device device, int hour, bool isOn,
            bool fromCsv)
        {
            Device = device;
            Hour = hour;
            IsOn = isOn;
            FromCsv = fromCsv;
        }

        /// <summary>
        /// СКРМ.
        /// </summary>
        public Device Device { get; }

        /// <summary>
        /// Час.
        /// </summary>
        public int Hour { get; }

        /// <summary>
        /// Требуемое состояние.
        /// </summary>
        public bool IsOn { get; }

        /// <summary>
        /// Источник — приоритетная команда CSV.
        /// </summary>
        public bool FromCsv { get; }
    }
}
