namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Напряжение в узле КП в определенном часе суток
    /// </summary>
    /// <remarks>
    /// Создает значение напряжения в узле
    /// </remarks>
    /// <param name="nodeNumber">Номер узла</param>
    /// <param name="hour">Час суток</param>
    /// <param name="voltage">Напряжение, кВ</param>
    public sealed class NodeVoltage(int nodeNumber, int hour, double voltage)
    {

        /// <summary>
        /// Номер узла
        /// </summary>
        public int NodeNumber { get; } = nodeNumber;

        /// <summary>
        /// Час суток
        /// </summary>
        public int Hour { get; } = hour;

        /// <summary>
        /// Напряжение, кВ
        /// </summary>
        public double Voltage { get; } = voltage;
    }
}
