using System;

namespace VrdoPdg.Model.Schedules
{
    /// <summary>
    /// Источник графиков, для которого обязательна дата суток ПДГ.
    /// Сохраненные границы других суток использовать нельзя.
    /// </summary>
    public interface IDatedCkModel : ICkModel
    {
        /// <summary>
        /// Определяет дату ПДГ из рабочего файла или явной настройки.
        /// </summary>
        /// <returns>
        /// Календарная дата графиков напряжения.
        /// </returns>
        DateTime GetScheduleDate();
    }
}
