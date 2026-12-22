using System;

using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Изменение состояния или загрузки СКРМ, выбранное алгоритмом
    /// </summary>
    /// <remarks>
    /// Создает изменение СКРМ
    /// </remarks>
    /// <param name="device">СКРМ</param>
    /// <param name="direction">Направление ввода режима</param>
    /// <param name="description">Описание изменения для протокола</param>
    /// <param name="apply">Действие, применяющее изменение к МТ</param>
    /// <param name="reactivePowerBefore">Загрузка генератора
    /// до изменения</param>
    internal sealed class DeviceChange(Device device, RegulationDirection direction,
        string description, Action apply, double? reactivePowerBefore)
    {

        /// <summary>
        /// СКРМ
        /// </summary>
        public Device Device { get; } = device;

        /// <summary>
        /// Направление ввода режима
        /// </summary>
        public RegulationDirection Direction { get; } = direction;

        /// <summary>
        /// Описание изменения для протокола
        /// </summary>
        public string Description { get; } = description;
        /// <summary>
        /// Действие, применяющее изменение к МТ
        /// </summary>
        private readonly Action _apply = apply;

        /// <summary>
        /// Загрузка генератора по реактивной мощности до изменения, Мвар; для
        /// остальных типов СКРМ не задана
        /// </summary>
        public double? ReactivePowerBefore { get; } = reactivePowerBefore;

        /// <summary>
        /// Применяет изменение к МТ
        /// </summary>
        public void Apply()
        {
            _apply();
        }
    }
}
