using System.Collections.Generic;

using VrdoPdg.Model.Regime;

namespace VrdoPdg.Model.Services
{
    /// <summary>
    /// Результат итоговой актуализации и контроля графиков напряжения
    /// </summary>
    public sealed class FinalActualizationOutcome
    {
        /// <summary>
        /// Создает результат актуализации
        /// </summary>
        /// <param name="regime">
        /// Сохраненные точки после запуска штатного макроса.
        /// </param>
        /// <param name="violations">
        /// Выходы за границы графиков после актуализации.
        /// </param>
        /// <param name="megapointPath">
        /// Путь к МТ штатного макроса или null без итогового этапа.
        /// </param>
        /// <param name="csvPath">
        /// Путь к CSV, прочитанному макросом, или null без этого этапа.
        /// </param>
        public FinalActualizationOutcome(RegimeSnapshot regime,
            IReadOnlyList<UnresolvedViolation> violations,
            string? megapointPath, string? csvPath)
        {
            Regime = regime;
            Violations = violations;
            MegapointPath = megapointPath;
            CsvPath = csvPath;
        }

        /// <summary>
        /// Режим после актуализации
        /// </summary>
        public RegimeSnapshot Regime { get; }

        /// <summary>
        /// Нарушения после актуализации
        /// </summary>
        public IReadOnlyList<UnresolvedViolation> Violations { get; }

        /// <summary>
        /// Путь к МТ, сохраненной макросом, или null без этого этапа.
        /// </summary>
        public string? MegapointPath { get; }

        /// <summary>
        /// Путь к CSV макроса или null без итоговой актуализации.
        /// </summary>
        public string? CsvPath { get; }
    }
}
