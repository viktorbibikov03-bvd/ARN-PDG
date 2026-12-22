namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Строка таблицы эффективности: СКРМ, влияющее на напряжение в КП, с
    /// действующим приоритетом и приоритетом по умолчанию (согласно ПУР)
    /// </summary>
    /// <remarks>
    /// Создает строку таблицы эффективности.
    /// </remarks>
    /// <param name="controlPointId">Код КП</param>
    /// <param name="deviceId">Код СКРМ</param>
    /// <param name="priority">Действующий приоритет</param>
    /// <param name="defaultPriority">Приоритет согласно ПУР</param>
    public sealed class EfficiencyEntry(int controlPointId, int deviceId,
        int? priority, int? defaultPriority)
    {

        /// <summary>
        /// Код КП
        /// </summary>
        public int ControlPointId { get; } = controlPointId;

        /// <summary>
        /// Код СКРМ
        /// </summary>
        public int DeviceId { get; } = deviceId;

        /// <summary>
        /// Действующий приоритет; <c>null</c>, если СКРМ исключено
        /// технологом из действующей таблицы
        /// </summary>
        public int? Priority { get; } = priority;

        /// <summary>
        /// Приоритет согласно ПУР; <c>null</c>, если СКРМ добавлено
        /// технологом и в ПУР не входит
        /// </summary>
        public int? DefaultPriority { get; } = defaultPriority;
    }
}
