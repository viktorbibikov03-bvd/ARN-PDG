using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Редактируемая строка обязательных состояний
    /// </summary>
    /// <remarks>
    /// Создает строку
    /// </remarks>
    /// <param name="type">Тип СКРМ</param>
    /// <param name="number">Номер узла или реактора</param>
    /// <param name="position">Состояние</param>
    /// <param name="deviceId">Код в БД</param>
    public sealed class MandatoryPositionRow(DeviceType type, int? number,
        MandatoryPosition position, int? deviceId = null)
    {

        /// <summary>
        /// Тип
        /// </summary>
        public DeviceType Type { get; set; } = type;

        /// <summary>
        /// Номер узла/реактора
        /// </summary>
        public int? Number { get; set; } = number;

        /// <summary>
        /// Обязательное состояние
        /// </summary>
        public MandatoryPosition Position { get; set; } = position;

        /// <summary>
        /// Код в БД
        /// </summary>
        public int? DeviceId { get; set; } = deviceId;

        /// <summary>
        /// Строка для существующего сопоставления с МТ
        /// </summary>
        /// <returns>Строка сопоставления типа и
        /// номера устройства без приоритета</returns>
        public EfficiencyRow ToEfficiencyRow() => new(null,
            Type, Number, DeviceId);
    }
}
