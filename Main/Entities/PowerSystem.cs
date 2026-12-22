namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Энергосистема. По энергосистемам КП распределяются по вкладкам форм
    /// «Напряжение по часам» и «Сравнение расчетов»
    /// </summary>
    /// <remarks>
    /// Создает энергосистему
    /// </remarks>
    /// <param name="id">Код энергосистемы</param>
    /// <param name="name">Наименование энергосистемы</param>
    public sealed class PowerSystem(int id, string name)
    {

        /// <summary>
        /// Код энергосистемы. Задает порядок вкладок
        /// </summary>
        public int Id { get; } = id;

        /// <summary>
        /// Наименование энергосистемы
        /// </summary>
        public string Name { get; } = name ?? string.Empty;
    }
}
