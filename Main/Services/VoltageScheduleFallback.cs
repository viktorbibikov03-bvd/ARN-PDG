using System;
using System.Collections.Generic;
using System.Linq;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Формирует график с приоритетом API, последних границ БД и класса
    /// напряжения. Резервные значения не выдаются за новый ответ API.
    /// </summary>
    public sealed class VoltageScheduleFallback
    {
        /// <summary>
        /// Протокол с источником каждого резервного диапазона.
        /// </summary>
        private readonly CalculationProtocol _protocol;

        /// <summary>
        /// Создает сервис резервного заполнения графиков.
        /// </summary>
        /// <param name="protocol">
        /// Протокол загрузки и принятых границ напряжений.
        /// </param>
        public VoltageScheduleFallback(CalculationProtocol protocol)
        {
            _protocol = protocol;
        }

        /// <summary>
        /// Заполняет недостающие часы из БД независимо от даты сохранения,
        /// затем назначает границы по uhom основного узла КП.
        /// </summary>
        /// <param name="controlPoints">
        /// Контрольные пункты с номинальными напряжениями узлов МТ.
        /// </param>
        /// <param name="date">
        /// Дата суток ПДГ, прочитанная из tDATE.txt.
        /// </param>
        /// <param name="current">
        /// Однозначные действующие ограничения Public API.
        /// </param>
        /// <param name="saved">
        /// Последние сохраненные в БД границы, включая более ранние сутки.
        /// </param>
        /// <returns>
        /// Почасовой график с сохранением происхождения данных БД.
        /// </returns>
        public IReadOnlyList<VoltageBounds> Merge(
            IReadOnlyList<ControlPoint> controlPoints, DateTime date,
            IReadOnlyList<VoltageBounds> current,
            IReadOnlyList<VoltageBounds> saved)
        {
            var api = new VoltageSchedule(current.Where(Valid));
            var cache = new VoltageSchedule(saved.Where(Valid));
            var result = new List<VoltageBounds>();
            int apiHours = 0;
            int cacheHours = 0;
            int defaultHours = 0;
            foreach (ControlPoint cp in controlPoints)
            {
                double? nominal = cp.NominalVoltage;
                double? low = nominal.HasValue
                    && Math.Abs(nominal.Value - 500) < 0.01 ? 500
                    : nominal.HasValue
                    && Math.Abs(nominal.Value - 220) < 0.01 ? 220 : null;
                double high = low == 220 ? 252 : 525;
                var fromCache = new List<VoltageBounds>();
                var fromDefault = new List<int>();
                var missing = new List<int>();
                for (int hour = 1; hour <= RegimeSnapshot.HourCount; hour++)
                {
                    VoltageBounds? bounds = api.GetBounds(cp.Id, hour);
                    if (bounds != null)
                    {
                        apiHours++;
                    }
                    else
                    {
                        bounds = cache.GetBounds(cp.Id, hour);
                        if (bounds != null)
                        {
                            fromCache.Add(bounds);
                            cacheHours++;
                        }
                        else if (low.HasValue)
                        {
                            bounds = new VoltageBounds(cp.Id, hour,
                                low.Value, high, DateTime.Now, date.Date);
                            fromDefault.Add(hour);
                            defaultHours++;
                        }
                    }

                    if (bounds == null)
                    {
                        missing.Add(hour);
                    }
                    else
                    {
                        result.Add(bounds);
                    }
                }

                if (fromCache.Count > 0)
                {
                    _protocol.Add(ProtocolTag.Info,
                        "Использованы последние границы КП из БД",
                        cp.Name + "; часы: " + string.Join(", ",
                        fromCache.Select(item => item.Hour))
                        + "; даты графиков: " + string.Join(", ",
                        fromCache.Select(item => item.ScheduleDate?
                        .ToString("dd.MM.yyyy") ?? "без даты").Distinct())
                        + "; получены: " + fromCache.Max(item =>
                        item.ReceivedAt).ToString("dd.MM.yyyy HH:mm:ss"));
                }

                if (fromDefault.Count > 0)
                {
                    _protocol.Add(ProtocolTag.Info,
                        "Границы КП назначены по классу напряжения",
                        cp.Name + "; uhom: " + nominal + "; "
                        + low + "–" + high + " кВ; часы: "
                        + string.Join(", ", fromDefault));
                }

                if (missing.Count > 0)
                {
                    _protocol.Add(ProtocolTag.Warning,
                        "Не определены границы напряжения КП",
                        cp.Name + "; нет данных API/БД; uhom: "
                        + (nominal?.ToString() ?? "неизвестно")
                        + "; часы: " + string.Join(", ", missing));
                }
            }

            _protocol.Add(ProtocolTag.Info,
                "Источники почасовых границ напряжения",
                "API: " + apiHours + "; последние из БД: " + cacheHours
                + "; по классу: " + defaultHours);
            return result;
        }

        /// <summary>
        /// Исключает некорректные часы и недостоверные числовые диапазоны.
        /// </summary>
        /// <param name="bounds">
        /// Границы API или ранее сохраненная запись БД.
        /// </param>
        /// <returns>
        /// Запись может использоваться как допустимый диапазон.
        /// </returns>
        private static bool Valid(VoltageBounds bounds)
        {
            return bounds.Hour >= 1
                && bounds.Hour <= RegimeSnapshot.HourCount
                && double.IsFinite(bounds.LowerBound)
                && double.IsFinite(bounds.UpperBound)
                && bounds.LowerBound > 0
                && bounds.LowerBound <= bounds.UpperBound;
        }
    }
}
