namespace VrdoPdg.Model.Schedules
{
    /// <summary>
    /// Источник, допускающий отсутствие действующих графиков отдельных КП.
    /// Пропуски заполняются последними значениями БД, затем диапазонами
    /// 500–525 или 220–252 кВ по номинальному напряжению узла МТ.
    /// </summary>
    public interface IVoltageScheduleFallbackSource : IDatedCkModel
    {
    }
}
