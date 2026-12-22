using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using VrdoPdg.Model.Entities;

namespace VrdoPdg.Model.Schedules
{
    /// <summary>
    /// Источник графиков напряжений: ОИК «СК-11» или локальные настройки
    /// </summary>
    public interface ICkModel
    {
        /// <summary>
        /// Наименование источника границ графиков для протокола
        /// </summary>
        string SourceName { get; }

        /// <summary>
        /// Применять последние границы БД и класс напряжения узла МТ,
        /// если источник не вернул действующий график
        /// </summary>
        bool UseFallbackBounds { get; }

        /// <summary>
        /// Определяет дату суток ПДГ из рабочего файла или настройки
        /// </summary>
        /// <returns>Дата графиков; null для постоянных локальных границ.
        /// Ошибка чтения обязательной даты прерывает загрузку</returns>
        DateTime? GetScheduleDate();

        /// <summary>
        /// Запрашивает границы графиков напряжений КП на 24 часа
        /// </summary>
        /// <param name="controlPoints">контрольные пункты,
        /// для которых запрашиваются графики</param>
        /// <param name="date">Дата, на которую запрашиваются графики</param>
        /// <returns>Границы графиков по КП и часам</returns>
        [SuppressMessage("Naming", "CA1716",
            Justification = "Имя параметра сохраняется для существующих " +
                "именованных вызовов интерфейса C#.")]
        IReadOnlyList<VoltageBounds> GetVoltageSchedule(
            IReadOnlyList<ControlPoint> controlPoints, DateTime date);
    }
}
