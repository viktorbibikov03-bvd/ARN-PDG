namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// СКРМ действующей таблицы эффективности КП с приоритетом
    /// </summary>
    /// <remarks>
    /// Создает элемент таблицы эффективности
    /// </remarks>
    /// <param name="device">СКРМ</param>
    /// <param name="priority">Действующий приоритет</param>
    /// <param name="defaultPriority">Приоритет согласно ПУР</param>
    public sealed class EfficiencyItem(
        Device device, int priority, int? defaultPriority)
    {

        /// <summary>
        /// СКРМ
        /// </summary>
        public Device Device { get; } = device;

        /// <summary>
        /// Действующий приоритет
        /// </summary>
        public int Priority { get; } = priority;

        /// <summary>
        /// Приоритет согласно ПУР; <c>null</c>, если СКРМ в ПУР не входит
        /// </summary>
        public int? DefaultPriority { get; } = defaultPriority;
    }
}
