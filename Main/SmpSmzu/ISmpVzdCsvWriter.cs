namespace VrdoPdg.Model.SmpSmzu
{
    /// <summary>
    /// Сохранение почасового задания напряжения в существующем CSV
    /// </summary>
    public interface ISmpVzdCsvWriter
    {
        /// <summary>
        /// Обновляет записи узла и часа, сохраняя остальные данные и формат.
        /// Внешнее изменение файла отклоняется. При отсутствии изменений
        /// возвращается исходный документ
        /// </summary>
        /// <param name="path">Путь к существующему smp_vzd.csv</param>
        /// <param name="source">Последнее известное содержимое файла</param>
        /// <param name="nodeNumber">Узел задания</param>
        /// <param name="hour">Час задания</param>
        /// <param name="voltage">Принятое напряжение, кВ</param>
        /// <returns>Документ после успешного сохранения</returns>
        SmpSmzuDocument WriteVoltage(string path, SmpSmzuDocument source,
            int nodeNumber, int hour, double voltage);
    }
}
