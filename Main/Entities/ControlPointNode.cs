namespace VrdoPdg.Model.Entities
{
    /// <summary>
    /// Узел расчетной модели, напряжение в котором контролируется для КП.
    /// </summary>
    /// <remarks>
    /// Создает узел КП
    /// </remarks>
    /// <param name="number">Номер узла в таблице «Узлы» МТ</param>
    /// <param name="isMain">Признак основного узла</param>
    public sealed class ControlPointNode(int number, bool isMain)
    {

        /// <summary>
        /// Номер узла в таблице «Узлы» МТ
        /// </summary>
        public int Number { get; } = number;

        /// <summary>
        /// Признак основного узла, в котором осуществляется ввод режима по
        /// напряжению в допустимую область
        /// </summary>
        public bool IsMain { get; } = isMain;
    }
}
