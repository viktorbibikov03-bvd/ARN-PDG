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
        /// <param name="regime">Сохраненные точки после Actualize.</param>
        /// <param name="violations">Выходы за границы графиков после актуализации.</param>
        /// <param name="megapointPath">Путь к сохраненной актуализированной МТ.</param>
        /// <param name="csvPath">Путь к CSV принятых воздействий ВРДО.</param>
        public FinalActualizationOutcome(RegimeSnapshot regime,
            IReadOnlyList<UnresolvedViolation> violations,
            string? megapointPath, string csvPath)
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
        /// Путь к сохраненной МТ
        /// </summary>
        public string? MegapointPath { get; }

        /// <summary>
        /// Путь к CSV принятых воздействий
        /// </summary>
        public string CsvPath { get; }
    }
}
