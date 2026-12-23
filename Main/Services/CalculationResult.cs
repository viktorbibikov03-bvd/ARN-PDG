using System;
using System.Collections.Generic;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Entities;
using System.Linq;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Завершенный расчет, хранящийся в архиве расчетов текущей сессии
    /// </summary>
    /// <remarks>
    /// Создает результат расчета
    /// </remarks>
    /// <param name="number">Порядковый номер расчета в сессии</param>
    /// <param name="startedAt">Дата и время запуска</param>
    /// <param name="finishedAt">Дата и время окончания</param>
    /// <param name="session">Исходные данные сеанса</param>
    /// <param name="after">Режим после расчета</param>
    /// <param name="unresolvedViolations">КП и часы, в которых
    /// напряжение не введено в допустимую область</param>
    /// <param name="regulationAfter">Режим до итоговой актуализации,
    /// используемый для экспорта воздействий</param>
    /// <param name="actualizedMegapointPath">Путь к МТ после
    /// запуска макроса</param>
    /// <param name="actualizationCsvPath">Путь к CSV принятых
    /// воздействий</param>
    /// <param name="mandatoryStates">Снимок эффективных обязательных
    /// состояний этого расчета</param>
    public sealed class CalculationResult(int number, DateTime startedAt,
        DateTime finishedAt, SessionData session, RegimeSnapshot after,
        IReadOnlyList<UnresolvedViolation> unresolvedViolations,
        RegimeSnapshot? regulationAfter = null,
        string? actualizedMegapointPath = null,
        string? actualizationCsvPath = null,
        IReadOnlyList<MandatoryDeviceState>? mandatoryStates = null)
    {

        /// <summary>
        /// Порядковый номер расчета в сессии (№1, №2, ...)
        /// </summary>
        public int Number { get; } = number;

        /// <summary>
        /// Дата и время запуска расчета
        /// </summary>
        public DateTime StartedAt { get; } = startedAt;

        /// <summary>
        /// Дата и время окончания расчета
        /// </summary>
        public DateTime FinishedAt { get; } = finishedAt;

        /// <summary>
        /// Исходные данные сеанса, на которых выполнен расчет
        /// </summary>
        public SessionData Session { get; } = session;

        /// <summary>
        /// Режим до расчета
        /// </summary>
        public RegimeSnapshot Before => Session.InitialRegime;

        /// <summary>
        /// Режим после расчета
        /// </summary>
        public RegimeSnapshot After { get; } = after;

        /// <summary>
        /// КП и часы, в которых напряжение не введено в допустимую область
        /// </summary>
        public IReadOnlyList<UnresolvedViolation> UnresolvedViolations
            { get; } = unresolvedViolations;

        /// <summary>
        /// Режим воздействий ВРДО до запуска макроса; используется при
        /// формировании CSV.
        /// </summary>
        public RegimeSnapshot RegulationAfter { get; } =
            regulationAfter ?? after;

        /// <summary>
        /// Путь к МТ макроса или null без итоговой актуализации
        /// </summary>
        public string? ActualizedMegapointPath { get; } = actualizedMegapointPath;

        /// <summary>
        /// Путь к CSV макроса или null без итоговой актуализации
        /// </summary>
        public string? ActualizationCsvPath { get; } = actualizationCsvPath;

        /// <summary>
        /// Эффективные состояния на момент запуска, независимые от будущих
        /// правок БД
        /// </summary>
        public IReadOnlyList<MandatoryDeviceState> MandatoryStates { get; } =
            mandatoryStates?.ToArray() ?? [];
    }
}
