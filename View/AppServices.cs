using System;

using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Services;
using VrdoPdg.View.Layout;
using VrdoPdg.View.Threading;

namespace VrdoPdg.View
{
    /// <summary>
    /// Сервисы прикладного уровня и общие объекты, передаваемые формам.
    /// </summary>
    internal sealed class AppServices
    {
        /// <summary>
        /// Общий изменяемый перечень наблюдаемых объектов МТ.
        /// </summary>
        private readonly VrdoPdg.Model.Regime.ObservedObjects _observed;

        /// <summary>
        /// Создает набор сервисов.
        /// </summary>
        /// <param name="settings">
        /// Настройки системы.
        /// </param>
        /// <param name="worker">
        /// Рабочий поток обращений к ASTRALib.
        /// </param>
        /// <param name="protocol">
        /// Протокол расчета.
        /// </param>
        /// <param name="archive">
        /// Сеанс и архив расчетов.
        /// </param>
        /// <param name="dataLoad">
        /// Сервис загрузки данных.
        /// </param>
        /// <param name="regulation">
        /// Сервис ввода режима по напряжению в допустимую область.
        /// </param>
        /// <param name="resultExport">
        /// Сервис сохранения результатов.
        /// </param>
        /// <param name="efficiencyTable">
        /// Сервис таблицы эффективности.
        /// </param>
        /// <param name="hourlyLayout">
        /// Схема таблиц форм «Напряжение по часам» и «Сравнение расчетов».
        /// </param>
        /// <param name="mandatoryPositions">
        /// Сервис обязательных положений СКРМ.
        /// </param>
        /// <param name="controlPointNodes">Сервис смены узла КП.</param>
        /// <param name="observed">
        /// Общий перечень объектов чтения режима.
        /// </param>
        public AppServices(AppSettings settings, StaWorker worker,
            CalculationProtocol protocol, CalculationArchiveService archive,
            DataLoadService dataLoad, VoltageRegulationService regulation,
            ResultExportService resultExport,
            EfficiencyTableService efficiencyTable, HourlyLayout hourlyLayout,
            MandatoryPositionService mandatoryPositions,
            ControlPointNodeService controlPointNodes,
            VrdoPdg.Model.Regime.ObservedObjects observed)
        {
            ControlPointNodes = controlPointNodes;
            _observed = observed;
            MandatoryPositions = mandatoryPositions
                ?? throw new ArgumentNullException(
                nameof(mandatoryPositions));
            Settings = settings ?? throw new ArgumentNullException(
                nameof(settings));
            Worker = worker ?? throw new ArgumentNullException(
                nameof(worker));
            Protocol = protocol ?? throw new ArgumentNullException(
                nameof(protocol));
            Archive = archive ?? throw new ArgumentNullException(
                nameof(archive));
            DataLoad = dataLoad ?? throw new ArgumentNullException(
                nameof(dataLoad));
            Regulation = regulation ?? throw new ArgumentNullException(
                nameof(regulation));
            ResultExport = resultExport ?? throw new ArgumentNullException(
                nameof(resultExport));
            EfficiencyTable = efficiencyTable
                ?? throw new ArgumentNullException(nameof(efficiencyTable));
            HourlyLayout = hourlyLayout ?? throw new ArgumentNullException(
                nameof(hourlyLayout));
        }

        /// <summary>
        /// Настройки системы.
        /// </summary>
        public AppSettings Settings { get; }

        /// <summary>
        /// Сервис обязательных положений СКРМ.
        /// </summary>
        public MandatoryPositionService MandatoryPositions { get; }

        /// <summary>
        /// Рабочий поток обращений к ASTRALib.
        /// </summary>
        public StaWorker Worker { get; }

        /// <summary>
        /// Протокол расчета.
        /// </summary>
        public CalculationProtocol Protocol { get; }

        /// <summary>
        /// Сеанс и архив расчетов.
        /// </summary>
        public CalculationArchiveService Archive { get; }

        /// <summary>
        /// Сервис загрузки данных.
        /// </summary>
        public DataLoadService DataLoad { get; }

        /// <summary>
        /// Сервис ввода режима по напряжению в допустимую область.
        /// </summary>
        public VoltageRegulationService Regulation { get; }

        /// <summary>
        /// Сервис сохранения результатов.
        /// </summary>
        public ResultExportService ResultExport { get; }

        /// <summary>
        /// Сервис таблицы эффективности.
        /// </summary>
        public EfficiencyTableService EfficiencyTable { get; }

        /// <summary>
        /// Схема таблиц форм «Напряжение по часам» и «Сравнение расчетов».
        /// </summary>
        public HourlyLayout HourlyLayout { get; private set; }

        /// <summary>Сервис изменения основного узла КП.</summary>
        public ControlPointNodeService ControlPointNodes { get; }

        /// <summary>
        /// Обновляет схему и перечень объектов всех сервисов.
        /// </summary>
        /// <param name="layout">Сохраненная схема таблиц.</param>
        public void UpdateHourlyLayout(HourlyLayout layout)
        {
            _observed.ReplaceWith(layout.GetObservedObjects());
            HourlyLayout = layout;
        }
    }
}
