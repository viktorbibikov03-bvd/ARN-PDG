using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Редактируемая строка обязательных положений
    /// </summary>
    public sealed class MandatoryPositionRow
    {
        /// <summary>
        /// Создает строку
        /// </summary>
        /// <param name="type">
        /// Тип СКРМ.
        /// </param>
        /// <param name="number">
        /// Номер узла или реактора.
        /// </param>
        /// <param name="position">
        /// Положение.
        /// </param>
        /// <param name="deviceId">
        /// Код в БД.
        /// </param>
        public MandatoryPositionRow(DeviceType type, int? number,
            MandatoryPosition position, int? deviceId = null)
        {
            Type = type;
            Number = number;
            Position = position;
            DeviceId = deviceId;
        }

        /// <summary>
        /// Тип
        /// </summary>
        public DeviceType Type { get; set; }

        /// <summary>
        /// Номер узла/реактора
        /// </summary>
        public int? Number { get; set; }

        /// <summary>
        /// Обязательное положение
        /// </summary>
        public MandatoryPosition Position { get; set; }

        /// <summary>
        /// Код в БД
        /// </summary>
        public int? DeviceId { get; set; }

        /// <summary>
        /// Строка для существующего сопоставления с МТ
        /// </summary>
        /// <returns>
        /// Строка сопоставления типа и номера устройства без приоритета.
        /// </returns>
        public EfficiencyRow ToEfficiencyRow() => new EfficiencyRow(null,
            Type, Number, DeviceId);
    }
}
