using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Формирует график с приоритетом API, последних границ БД и класса
    /// напряжения. Резервные значения не выдаются за новый ответ API
    /// </summary>
    /// <remarks>
    /// Создает сервис резервного заполнения графиков
    /// </remarks>
    /// <param name="protocol">Протокол загрузки и
    /// принятых границ напряжений</param>
    public sealed class VoltageScheduleFallback(CalculationProtocol protocol)
    {
        /// <summary>
        /// Протокол с источником каждого резервного диапазона
        /// </summary>
        private readonly CalculationProtocol _protocol = protocol;

        /// <summary>
        /// Заполняет недостающие часы из БД независимо от даты сохранения,
        /// затем назначает границы по uhom основного узла КП
        /// </summary>
        /// <param name="controlPoints">Контрольные пункты с номинальными
        /// напряжениями узлов МТ</param>
        /// <param name="date">Дата суток ПДГ, прочитанная из tDATE.txt</param>
        /// <param name="current">Однозначные действующие
        /// ограничения Public API</param>
        /// <param name="saved">Последние сохраненные в БД границы,
        /// включая более ранние сутки</param>
        /// <param name="parent">Запись протокола о текущей
        /// загрузке исходных данных</param>
        /// <returns>Почасовой график с сохранением
        /// происхождения данных БД</returns>
        public IReadOnlyList<VoltageBounds> Merge(
            IReadOnlyList<ControlPoint> controlPoints, DateTime date,
            IReadOnlyList<VoltageBounds> current,
            IReadOnlyList<VoltageBounds> saved,
            ProtocolEntry? parent = null)
        {
            ArgumentNullException.ThrowIfNull(controlPoints);

            var api = new VoltageSchedule(current.Where(Valid));
            var cache = new VoltageSchedule(saved.Where(Valid));
            var result = new List<VoltageBounds>();
            int apiHours = 0;
            int cacheHours = 0;
            int defaultHours = 0;
            ProtocolEntry? cacheGroup = null;
            ProtocolEntry? defaultGroup = null;
            ProtocolEntry? missingGroup = null;

            foreach (ControlPoint cp in controlPoints)
            {
                var (Api, Cache, Default) = MergePoint(cp, date, api, cache,
                    result, parent, ref cacheGroup, ref defaultGroup,
                    ref missingGroup);

                apiHours += Api;
                cacheHours += Cache;
                defaultHours += Default;
            }

            _protocol.Add(ProtocolTag.Info,
                "Источники почасовых границ напряжения",
                "API: " + apiHours + "; последние из БД: " + cacheHours +
                "; по классу: " + defaultHours, parent);

            return result;
        }

        /// <summary>
        /// Заполняет часы одного КП и сохраняет происхождение границ в протоколе
        /// </summary>
        private (int Api, int Cache, int Default) MergePoint(ControlPoint cp,
            DateTime date, VoltageSchedule api, VoltageSchedule cache,
            List<VoltageBounds> result, ProtocolEntry? parent,
            ref ProtocolEntry? cacheGroup, ref ProtocolEntry? defaultGroup,
            ref ProtocolEntry? missingGroup)
        {
            int apiHours = 0;
            int cacheHours = 0;
            int defaultHours = 0;
            double? nominal = cp.NominalVoltage;
            double? low = GetDefaultLowerBound(nominal);
            double high = low == 220
                ? 252
                : 525;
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
                _protocol.AddGrouped(ref cacheGroup, ProtocolTag.Info,
                    "Последние границы из БД", cp.Name,
                    "часы: " + string.Join(", ",
                    fromCache.Select(item => item.Hour)) +
                    "; даты графиков: " + string.Join(", ",
                    fromCache.Select(item => item.ScheduleDate?.
                        ToString("dd.MM.yyyy",
                            CultureInfo.CurrentCulture) ?? "без даты").Distinct()) +
                        "; получены: " + fromCache.Max(item =>
                            item.ReceivedAt).
                                ToString("dd.MM.yyyy HH:mm:ss",
                                    CultureInfo.CurrentCulture), parent);
            }

            if (fromDefault.Count > 0)
            {
                _protocol.AddGrouped(ref defaultGroup, ProtocolTag.Info,
                    "Границы по классу напряжений", cp.Name,
                    "Uном: " + nominal + "; " + low + "–" + high +
                    " кВ; часы: " + string.Join(", ", fromDefault), parent);
            }

            if (missing.Count > 0)
            {
                _protocol.AddGrouped(ref missingGroup,
                    ProtocolTag.Warning,
                    "Не определены границы напряжения КП", cp.Name,
                    "нет данных API/БД; Uном: " +
                    (nominal?.ToString(CultureInfo.CurrentCulture) ?? "неизвестно") +
                    "; часы: " + string.Join(", ", missing), parent);
            }
            return (apiHours, cacheHours, defaultHours);
        }

        /// <summary>
        /// Возвращает нижнюю границу только поддерживаемого класса Uном
        /// </summary>
        private static double? GetDefaultLowerBound(double? nominal)
        {
            return nominal.HasValue &&
                Math.Abs(nominal.Value - 500) < 0.01
                    ? 500
                    : nominal.HasValue &&
                Math.Abs(nominal.Value - 220) < 0.01
                    ? 220
                    : null;
        }

        /// <summary>
        /// Исключает некорректные часы и недостоверные числовые диапазоны
        /// </summary>
        /// <param name="bounds">Границы API или ранее
        /// сохраненная запись БД</param>
        /// <returns>Запись может использоваться как допустимый диапазон</returns>
        private static bool Valid(VoltageBounds bounds)
        {
            return bounds.Hour >= 1 &&
                bounds.Hour <= RegimeSnapshot.HourCount &&
                double.IsFinite(bounds.LowerBound) &&
                double.IsFinite(bounds.UpperBound) &&
                bounds.LowerBound > 0 &&
                bounds.LowerBound <= bounds.UpperBound;
        }
    }
}
