using System;
using System.Collections.Generic;
using System.Linq;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Schedules;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Модуль взаимодействия с ОИК «СК-11»: получение границ графиков
    /// напряжений в КП.
    /// </summary>
    public sealed class CkModel : ICkModel
    {
        /// <summary>
        /// Нижняя граница графика напряжения по умолчанию, кВ.
        /// </summary>
        public const double DefaultLowerBound = 500;

        /// <summary>
        /// Верхняя граница графика напряжения по умолчанию, кВ.
        /// </summary>
        public const double DefaultUpperBound = 525;

        /// <summary>
        /// Нижняя граница графика напряжения, кВ.
        /// </summary>
        private readonly double _lowerBound;

        /// <summary>
        /// Верхняя граница графика напряжения, кВ.
        /// </summary>
        private readonly double _upperBound;

        /// <summary>
        /// Границы графиков отдельных КП по наименованию КП
        /// </summary>
        private readonly Dictionary<string, (string ControlPointName,
            double LowerBound, double UpperBound)> _controlPointBounds;

        /// <summary>
        /// Создает модуль с границами графиков по умолчанию (500–525 кВ).
        /// </summary>
        public CkModel() : this(DefaultLowerBound, DefaultUpperBound) { }

        /// <summary>
        /// Создает модуль с заданными постоянными границами графиков.
        /// </summary>
        /// <param name="lowerBound">Нижняя граница графика, кВ</param>
        /// <param name="upperBound">Верхняя граница графика, кВ</param>
        public CkModel(double lowerBound, double upperBound)
            : this(lowerBound, upperBound,
                new (string, double, double)[0]) { }

        /// <summary>
        /// Создает модуль с заданными постоянными границами графиков и
        /// границами отдельных объектов
        /// </summary>
        /// <param name="lowerBound">Нижняя граница графика объекта</param>
        /// <param name="upperBound">Верхняя граница графика объекта</param>
        /// <param name="controlPointBounds">Границы графиков
        /// отдельных объектов</param>
        /// <exception cref="ArgumentException">Ошибка выхода
        /// за границы</exception>
        /// <exception cref="ArgumentNullException">Ошибка отсутствия
        /// границ графика</exception>
        public CkModel(double lowerBound, double upperBound,
            IEnumerable<(string ControlPointName, double LowerBound,
                double UpperBound)> controlPointBounds)
        {
            if (lowerBound > upperBound)
            {
                throw new ArgumentException(
                    "Нижняя граница графика напряжения больше верхней");
            }

            if (controlPointBounds == null)
            {
                throw new ArgumentNullException(nameof(controlPointBounds));
            }

            _lowerBound = lowerBound;
            _upperBound = upperBound;
            _controlPointBounds = new Dictionary<string,
                (string ControlPointName, double LowerBound,
                    double UpperBound)>(StringComparer.OrdinalIgnoreCase);

            foreach ((string ControlPointName, double LowerBound,
                double UpperBound) bounds in controlPointBounds)
            {
                CheckControlPointBounds(bounds.ControlPointName,
                    bounds.LowerBound, bounds.UpperBound);
                string name = bounds.ControlPointName.Trim();
                _controlPointBounds[name] = (name, bounds.LowerBound,
                    bounds.UpperBound);
            }
        }

        /// <inheritdoc />
        public string SourceName => "Локальные настройки: границы " +
            ValueFormat.ShortPower(_lowerBound) + "–" +
            ValueFormat.ShortPower(_upperBound) + " кВ" +
            (_controlPointBounds.Count == 0
                ? string.Empty
                : ", для КП " +
            string.Join(", ", _controlPointBounds.Values.Select(
                FormatBounds)));

        /// <inheritdoc />
        public bool UseFallbackBounds => false;

        /// <inheritdoc />
        public DateTime? GetScheduleDate()
        {
            return null;
        }

        /// <inheritdoc />
        public IReadOnlyList<VoltageBounds> GetVoltageSchedule(
            IReadOnlyList<ControlPoint> controlPoints, DateTime date)
        {
            if (controlPoints == null)
            {
                throw new ArgumentNullException(nameof(controlPoints));
            }

            DateTime receivedAt = DateTime.Now;
            List<VoltageBounds> result = new List<VoltageBounds>();

            foreach (ControlPoint controlPoint in controlPoints)
            {
                bool hasBounds = _controlPointBounds.TryGetValue(
                    controlPoint.Name.Trim(), out var bounds);
                double lowerBound = hasBounds
                    ? bounds.LowerBound : _lowerBound;
                double upperBound = hasBounds
                    ? bounds.UpperBound : _upperBound;

                for (int hour = 1; hour <= RegimeSnapshot.HourCount; hour++)
                {
                    result.Add(new VoltageBounds(controlPoint.Id, hour,
                        lowerBound, upperBound, receivedAt));
                }
            }
            return result;
        }

        /// <summary>
        /// Проверяет постоянные границы графика отдельного КП.
        /// Используется конструктором и при чтении настроек приложения
        /// </summary>
        /// <param name="controlPointName">Наименование объекта</param>
        /// <param name="lowerBound">Нижняя граница графика, кВ</param>
        /// <param name="upperBound">Верхняя граница графика, кВ</param>
        /// <exception cref="ArgumentException">Ошибка аргумента</exception>
        public static void CheckControlPointBounds(string controlPointName,
            double lowerBound, double upperBound)
        {
            if (string.IsNullOrWhiteSpace(controlPointName))
            {
                throw new ArgumentException("Не задано наименование КП",
                    nameof(controlPointName));
            }

            if (lowerBound > upperBound)
            {
                throw new ArgumentException(
                    "Нижняя граница графика напряжения больше верхней");
            }
        }

        /// <summary>
        /// Форматирует границы графика КП для описания источника
        /// </summary>
        /// <param name="bounds">Границы графика КП</param>
        /// <returns>Наименование КП и границы</returns>
        private static string FormatBounds((string ControlPointName,
            double LowerBound, double UpperBound) bounds)
        {
            return bounds.ControlPointName + " " +
                ValueFormat.ShortPower(bounds.LowerBound) + "–" +
                ValueFormat.ShortPower(bounds.UpperBound) + " кВ";
        }
    }
}
