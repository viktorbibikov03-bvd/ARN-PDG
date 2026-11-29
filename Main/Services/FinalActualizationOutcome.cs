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
        /// Сохраненные точки после Actualize.
        /// </param>
        /// <param name="violations">
        /// Выходы за границы графиков после актуализации.
        /// </param>
        /// <param name="megapointPath">
        /// Необязательный путь к МТ; при актуализации в памяти равен null.
        /// </param>
        /// <param name="csvPath">
        /// Необязательный путь к CSV; автоматический расчет возвращает null.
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
        /// Путь к ранее сохраненной МТ или null при работе в памяти.
        /// </summary>
        public string? MegapointPath { get; }

        /// <summary>
        /// Путь к ранее сохраненному CSV или null при работе в памяти.
        /// </summary>
        public string? CsvPath { get; }
    }
}
