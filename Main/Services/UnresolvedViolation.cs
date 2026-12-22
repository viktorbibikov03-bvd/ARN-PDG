using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// КП и час, в которых напряжение не введено в допустимую область
    /// </summary>
    /// <remarks>
    /// Создает сведения о невведенном режиме
    /// </remarks>
    /// <param name="controlPoint">КП</param>
    /// <param name="hour">Час суток</param>
    /// <param name="voltage">Напряжение после расчета, кВ</param>
    /// <param name="bounds">Границы графика напряжения</param>
    public sealed class UnresolvedViolation(ControlPoint controlPoint, int hour,
        double voltage, VoltageBounds bounds)
    {

        /// <summary>
        /// КП
        /// </summary>
        public ControlPoint ControlPoint { get; } = controlPoint;

        /// <summary>
        /// Час суток
        /// </summary>
        public int Hour { get; } = hour;

        /// <summary>
        /// Напряжение после расчета, кВ
        /// </summary>
        public double Voltage { get; } = voltage;

        /// <summary>
        /// Границы графика напряжения
        /// </summary>
        public VoltageBounds Bounds { get; } = bounds;
    }
}
