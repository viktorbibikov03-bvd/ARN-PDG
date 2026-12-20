using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using VrdoPdg.Infrastructure;
using VrdoPdg.Infrastructure.Bars;
using VrdoPdg.Model;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Model.Storage;
using VrdoPdg.Model.Schedules;
using VrdoPdg.View.Layout;
using VrdoPdg.View.Threading;

namespace VrdoPdg.View
{
    /// <summary>
    /// Точка входа АС «ВРДО ПДГ»: создание модулей инфраструктуры, сервисов
    /// прикладного уровня и главной формы
    /// </summary>
    internal static class Program
    {
        /// <summary>
        /// Время ожидания освобождения ASTRALib при завершении программы
        /// </summary>
        private static readonly TimeSpan _shutdownTimeout =
            TimeSpan.FromSeconds(10);

        /// <summary>
        /// Запускает приложение
        /// </summary>
        [STAThread]
        private static void Main()
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            AppSettings settings = AppSettings.Load(Path.Combine(
                AppContext.BaseDirectory, AppSettings.FileName));
            ModelDataRepository repository = new ModelDataRepository(
                settings.GetDatabasePath());

            try
            {
                repository.CheckDatabase();
            }
            catch (Exception exception)
            {
                string details = exception is VrdoException vrdoException
                    ? exception.Message + Environment.NewLine +
                        vrdoException.Details
                    : exception.Message;
                MessageBox.Show("Не удалось открыть базу данных "
                    + repository.DatabasePath + Environment.NewLine + details,
                    "АС «ВРДО ПДГ»", MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            string layoutPath = settings.GetHourlyLayoutPath();
            var layoutStorage = new HourlyLayoutStorage(layoutPath);
            HourlyLayout hourlyLayout = LoadHourlyLayout(
                layoutStorage, layoutPath);

            ObservedObjects observedObjects =
                hourlyLayout.GetObservedObjects();

            using (StaWorker worker = new StaWorker())
            {
                RastrAdapter rastrAdapter = new RastrAdapter();

                try
                {
                    CalculationProtocol protocol = new CalculationProtocol();

                    CalculationArchiveService archive =
                        new CalculationArchiveService();

                    SmpSmzuCsvWriter csvWriter =
                        new SmpSmzuCsvWriter(settings.GetCsvDecimalSeparator());

                    FinalActualizationService finalActualization =
                        new FinalActualizationService(rastrAdapter, csvWriter,
                            protocol, observedObjects);

                    ICkModel ckModel = CreateCkModel(settings, protocol);
                    using IDisposable? apiScope = ckModel as IDisposable;

                    AppServices services = new AppServices(settings, worker,
                        protocol, archive, new DataLoadService(rastrAdapter,
                            repository, ckModel, new SmpSmzuCsvReader(),
                            protocol, observedObjects),
                        new VoltageRegulationService(rastrAdapter, repository,
                        archive, protocol, observedObjects,
                            new SmpVzdCsvWriter(), finalActualization),
                        new ResultExportService(csvWriter, protocol),
                        new EfficiencyTableService(repository, protocol),
                        hourlyLayout, new MandatoryPositionService(repository,
                            protocol), new ControlPointNodeService(repository,
                            layoutStorage, protocol),
                        observedObjects);

                    Application.Run(new MainForm(services));
                }
                finally
                {
                    worker.Run(rastrAdapter.Dispose).Wait(_shutdownTimeout);
                }
            }
        }

        /// <summary>
        /// Создает источник графиков Public API. При явном отключении API
        /// использует локальные границы из настроек приложения
        /// </summary>
        /// <param name="settings">Настройки системы</param>
        /// <param name="protocol">Протокол загрузки и
        /// предупреждений Public API</param>
        /// <returns>Модуль взаимодействия с ОИК «СК-11»</returns>
        private static ICkModel CreateCkModel(AppSettings settings,
            CalculationProtocol protocol)
        {
            PublicApiSettings api = settings.PublicApi
                ?? new PublicApiSettings();

            if (api.Enabled)
            {
                return new PublicApiCkModel(api, protocol);
            }

            List<(string ControlPointName, double LowerBound,
                double UpperBound)> controlPointBounds =
                    new List<(string ControlPointName, double LowerBound,
                        double UpperBound)>();
            List<string> errors = new List<string>();

            foreach (ControlPointBoundsSetting setting in
                settings.ControlPointBounds)
            {
                try
                {
                    CkModel.CheckControlPointBounds(setting.ControlPoint,
                        setting.LowerBound, setting.UpperBound);
                    controlPointBounds.Add((setting.ControlPoint,
                        setting.LowerBound, setting.UpperBound));
                }
                catch (ArgumentException exception)
                {
                    errors.Add("«" + setting.ControlPoint + "»: " +
                        exception.Message);
                }
            }

            if (errors.Count > 0)
            {
                MessageBox.Show("Границы графиков отдельных объектов в " +
                    AppSettings.FileName +
                    " заполнены неправильно и пропущены:" +
                    Environment.NewLine + string.Join(Environment.NewLine,
                        errors), "АС «ВРДО ПДГ»", MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            return new CkModel(settings.LowerVoltageBound,
                settings.UpperVoltageBound, controlPointBounds);
        }

        /// <summary>
        /// Загружает схему таблиц по часам. Если файл не найден или заполнен
        /// неправильно, выводится предупреждение и таблицы форм просмотра
        /// режима остаются пустыми
        /// </summary>
        /// <param name="storage">Хранилище схемы таблиц</param>
        /// <param name="path">Путь схемы для сообщения об ошибке</param>
        /// <returns>Схема таблиц</returns>
        private static HourlyLayout LoadHourlyLayout(
            IHourlyLayoutStorage storage, string path)
        {
            try
            {
                return HourlyLayout.Parse(storage.Read());
            }
            catch (InvalidDataException exception)
            {
                MessageBox.Show("Не удалось загрузить схему таблиц по часам "
                    + path + Environment.NewLine + exception.Message
                    + Environment.NewLine + Environment.NewLine
                    + ("Таблицы форм «Напряжение по часам» и «Сравнение "
                    + "расчётов» будут пустыми."), "АС «ВРДО ПДГ»",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return HourlyLayout.Empty;
            }
        }
    }
}
