using System.Collections.Generic;
using VrdoPdg.Model.Regime;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Результат итоговой актуализации и контроля графиков напряжения
    /// </summary>
    /// <remarks>
    /// Создает результат актуализации
    /// </remarks>
    /// <param name="regime">Сохраненные точки после запуска макроса</param>
    /// <param name="violations">Выходы за границы графиков
    /// после актуализации</param>
    /// <param name="megapointPath">Путь к МТ штатного макроса или
    /// null без итогового этапа</param>
    /// <param name="csvPath">Путь к CSV, прочитанному макросом, или
    /// null без этого этапа</param>
    public sealed class FinalActualizationOutcome(RegimeSnapshot regime,
        IReadOnlyList<UnresolvedViolation> violations,
        string? megapointPath, string? csvPath)
    {

        /// <summary>
        /// Режим после актуализации
        /// </summary>
        public RegimeSnapshot Regime { get; } = regime;

        /// <summary>
        /// Нарушения после актуализации
        /// </summary>
        public IReadOnlyList<UnresolvedViolation> Violations { get; } =
            violations;

        /// <summary>
        /// Путь к МТ, сохраненной макросом, или null без этого этапа
        /// </summary>
        public string? MegapointPath { get; } = megapointPath;

        /// <summary>
        /// Путь к CSV макроса или null без итоговой актуализации
        /// </summary>
        public string? CsvPath { get; } = csvPath;
    }
}
