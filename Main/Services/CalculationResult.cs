using System;
using System.Collections.Generic;

using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Entities;

using System.Linq;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Завершенный расчет, хранящийся в архиве расчетов текущей сессии.
    /// </summary>
    public sealed class CalculationResult
    {
        /// <summary>
        /// Создает результат расчета.
        /// </summary>
        /// <param name="number">
        /// Порядковый номер расчета в сессии.
        /// </param>
        /// <param name="startedAt">
        /// Дата и время запуска.
        /// </param>
        /// <param name="finishedAt">
        /// Дата и время окончания.
        /// </param>
        /// <param name="session">
        /// Исходные данные сеанса.
        /// </param>
        /// <param name="after">
        /// Режим после расчета.
        /// </param>
        /// <param name="unresolvedViolations">
        /// КП и часы, в которых напряжение не введено в допустимую область.
        /// </param>
        /// <param name="regulationAfter">
        /// Режим до итоговой актуализации, используемый для экспорта
        /// воздействий.
        /// </param>
        /// <param name="actualizedMegapointPath">
        /// Путь к МТ после запуска штатного макроса.
        /// </param>
        /// <param name="actualizationCsvPath">
        /// Путь к CSV принятых воздействий.
        /// </param>
        /// <param name="mandatoryStates">
        /// Снимок эффективных обязательных положений этого расчета.
        /// </param>
        public CalculationResult(int number, DateTime startedAt,
            DateTime finishedAt, SessionData session, RegimeSnapshot after,
            IReadOnlyList<UnresolvedViolation> unresolvedViolations,
            RegimeSnapshot? regulationAfter = null,
            string? actualizedMegapointPath = null,
            string? actualizationCsvPath = null,
            IReadOnlyList<MandatoryDeviceState>? mandatoryStates = null)
        {
            Number = number;
            StartedAt = startedAt;
            FinishedAt = finishedAt;
            Session = session;
            After = after;
            UnresolvedViolations = unresolvedViolations;
            RegulationAfter = regulationAfter ?? after;
            ActualizedMegapointPath = actualizedMegapointPath;
            ActualizationCsvPath = actualizationCsvPath;
            MandatoryStates = mandatoryStates?.ToArray()
                ?? Array.Empty<MandatoryDeviceState>();
        }

        /// <summary>
        /// Порядковый номер расчета в сессии (№1, №2, ...).
        /// </summary>
        public int Number { get; }

        /// <summary>
        /// Дата и время запуска расчета.
        /// </summary>
        public DateTime StartedAt { get; }

        /// <summary>
        /// Дата и время окончания расчета.
        /// </summary>
        public DateTime FinishedAt { get; }

        /// <summary>
        /// Исходные данные сеанса, на которых выполнен расчет.
        /// </summary>
        public SessionData Session { get; }

        /// <summary>
        /// Режим до расчета.
        /// </summary>
        public RegimeSnapshot Before => Session.InitialRegime;

        /// <summary>
        /// Режим после расчета.
        /// </summary>
        public RegimeSnapshot After { get; }

        /// <summary>
        /// Режим воздействий ВРДО до запуска макроса; используется при
        /// формировании CSV.
        /// </summary>
        public RegimeSnapshot RegulationAfter { get; }

        /// <summary>
        /// Путь к МТ макроса или null без итоговой актуализации.
        /// </summary>
        public string? ActualizedMegapointPath { get; }

        /// <summary>
        /// Путь к CSV макроса или null без итоговой актуализации.
        /// </summary>
        public string? ActualizationCsvPath { get; }

        /// <summary>
        /// Эффективные положения на момент запуска, независимые от будущих
        /// правок БД.
        /// </summary>
        public IReadOnlyList<MandatoryDeviceState> MandatoryStates { get; }

        /// <summary>
        /// КП и часы, в которых напряжение не введено в допустимую область.
        /// </summary>
        public IReadOnlyList<UnresolvedViolation> UnresolvedViolations
        {
            get;
        }
    }
}
