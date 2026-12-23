using System;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Services;
using VrdoPdg.View.Layout;
using VrdoPdg.View.Threading;

namespace VrdoPdg.View
{
    /// <summary>
    /// Сервисы прикладного уровня и общие объекты, передаваемые формам
    /// </summary>
    /// <remarks>
    /// Создает набор сервисов
    /// </remarks>
    /// <param name="settings">Настройки системы</param>
    /// <param name="worker">Рабочий поток обращений к ASTRALib</param>
    /// <param name="protocol">Протокол расчета</param>
    /// <param name="archive">Сеанс и архив расчетов</param>
    /// <param name="dataLoad">Сервис загрузки данных</param>
    /// <param name="regulation">Сервис ввода режима по напряжению в
    /// допустимую область</param>
    /// <param name="resultExport">Сервис сохранения результатов</param>
    /// <param name="efficiencyTable">Сервис таблицы эффективности</param>
    /// <param name="hourlyLayout">Схема таблиц форм «Напряжение по
    /// часам» и «Сравнение расчетов»</param>
    /// <param name="mandatoryPositions">Сервис обязательных
    /// состояний СКРМ</param>
    /// <param name="controlPointNodes">Сервис смены узла КП</param>
    /// <param name="observed">Общий перечень объектов чтения режима</param>
    internal sealed class AppServices(AppSettings settings, StaWorker worker,
        CalculationProtocol protocol, CalculationArchiveService archive,
        DataLoadService dataLoad, VoltageRegulationService regulation,
        ResultExportService resultExport,
        EfficiencyTableService efficiencyTable, HourlyLayout hourlyLayout,
        MandatoryPositionService mandatoryPositions,
        ControlPointNodeService controlPointNodes,
        VrdoPdg.Model.Regime.ObservedObjects observed)
    {

        /// <summary>
        /// Сервис изменения основного узла КП
        /// </summary>
        public ControlPointNodeService ControlPointNodes { get; } = controlPointNodes;
        /// <summary>
        /// Общий изменяемый перечень наблюдаемых объектов МТ
        /// </summary>
        private readonly Model.Regime.ObservedObjects _observed = observed;

        /// <summary>
        /// Сервис обязательных состояний СКРМ
        /// </summary>
        public MandatoryPositionService MandatoryPositions { get; } =
            mandatoryPositions
                ?? throw new ArgumentNullException(nameof(mandatoryPositions));

        /// <summary>
        /// Настройки системы
        /// </summary>
        public AppSettings Settings { get; } = settings
                ?? throw new ArgumentNullException(nameof(settings));

        /// <summary>
        /// Рабочий поток обращений к ASTRALib
        /// </summary>
        public StaWorker Worker { get; } = worker
                ?? throw new ArgumentNullException(nameof(worker));

        /// <summary>
        /// Протокол расчета
        /// </summary>
        public CalculationProtocol Protocol { get; } = protocol
                ?? throw new ArgumentNullException(nameof(protocol));

        /// <summary>
        /// Сеанс и архив расчетов
        /// </summary>
        public CalculationArchiveService Archive { get; } = archive
                ?? throw new ArgumentNullException(nameof(archive));

        /// <summary>
        /// Сервис загрузки данных
        /// </summary>
        public DataLoadService DataLoad { get; } = dataLoad
                ?? throw new ArgumentNullException(nameof(dataLoad));

        /// <summary>
        /// Сервис ввода режима по напряжению в допустимую область
        /// </summary>
        public VoltageRegulationService Regulation { get; } = regulation
                ?? throw new ArgumentNullException(nameof(regulation));

        /// <summary>
        /// Сервис сохранения результатов
        /// </summary>
        public ResultExportService ResultExport { get; } = resultExport
                ?? throw new ArgumentNullException(nameof(resultExport));

        /// <summary>
        /// Сервис таблицы эффективности
        /// </summary>
        public EfficiencyTableService EfficiencyTable { get; } = efficiencyTable
                ?? throw new ArgumentNullException(nameof(efficiencyTable));

        /// <summary>
        /// Схема таблиц форм «Напряжение по часам» и «Сравнение расчетов»
        /// </summary>
        public HourlyLayout HourlyLayout { get; private set; } = hourlyLayout
                ?? throw new ArgumentNullException(nameof(hourlyLayout));

        /// <summary>
        /// Обновляет схему и перечень объектов всех сервисов
        /// </summary>
        /// <param name="layout">Сохраненная схема таблиц</param>
        public void UpdateHourlyLayout(HourlyLayout layout)
        {
            _observed.ReplaceWith(layout.GetObservedObjects());
            HourlyLayout = layout;
        }
    }
}
