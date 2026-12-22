using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using VrdoPdg.Model;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Services;
using VrdoPdg.View.Theme;
using VrdoPdg.View.Layout;

namespace VrdoPdg.View
{
    /// <summary>
    /// Главная форма: панель инструментов, строка хода расчета и панель
    /// протокола расчета. Загрузка данных и расчет выполняются асинхронно в
    /// рабочем потоке ASTRALib
    /// </summary>
    internal sealed partial class MainForm : Form
    {
        /// <summary>
        /// Заголовок окон сообщений
        /// </summary>
        private const string MessageCaption = "АС «ВРДО ПДГ»";

        /// <summary>
        /// Сервисы прикладного уровня
        /// </summary>
        private readonly AppServices _services;

        /// <summary>
        /// Исходные данные текущего сеанса
        /// </summary>
        private SessionData? _session;

        /// <summary>
        /// Последний завершенный расчет на текущих исходных данных
        /// </summary>
        private CalculationResult? _lastResult;

        /// <summary>
        /// Источник токена остановки расчета
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Источник отмены освобождается в finally " +
                "операции расчета.")]
        private CancellationTokenSource? _cancellation;

        /// <summary>
        /// Признак выполнения загрузки данных
        /// </summary>
        private bool _isLoading;

        /// <summary>
        /// Признак выполнения расчета
        /// </summary>
        private bool _isCalculating;

        /// <summary>
        /// Признак запроса закрытия программы во время расчета
        /// </summary>
        private bool _isCloseRequested;

        /// <summary>
        /// Признак завершения начального масштабирования панели команд
        /// </summary>
        private bool _isToolbarReady;

        /// <summary>
        /// Защита от повторной раскладки при изменении высоты панели команд
        /// </summary>
        private bool _isToolbarLayoutUpdating;

        /// <summary>
        /// Монотонные часы расчета; доступ из UI и рабочего потока защищен
        /// блокировкой этого закрытого объекта
        /// </summary>
        private readonly Stopwatch _calculationClock = new();

        /// <summary>
        /// Открытая форма «Напряжение по часам»
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Форма открывается через Show(this) и " +
                "освобождается владельцем Form.")]
        private HourlyVoltageForm? _previewForm;

        /// <summary>
        /// Открытая форма «Архив расчетов»
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Форма открывается через Show(this) и " +
                "освобождается владельцем Form.")]
        private ArchiveForm? _archiveForm;

        /// <summary>
        /// Открытое окно справки
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Форма открывается через Show(this) и " +
                "освобождается владельцем Form.")]
        private HelpForm? _helpForm;

        /// <summary>
        /// Создает главную форму
        /// </summary>
        /// <param name="services">Сервисы прикладного уровня</param>
        public MainForm(AppServices services)
        {
            InitializeComponent();
            _services = services
                ?? throw new ArgumentNullException(nameof(services));
            ApplyTheme();
            _protocolPanel.Attach(services.Protocol);
            UpdateCommands();
        }

        /// <summary>
        /// Включает темный заголовок окна
        /// </summary>
        /// <param name="e">Аргументы события</param>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            WindowTheme.ApplyDarkTitleBar(this);
        }

        /// <summary>
        /// Подбирает панель команд после DPI-масштабирования и устанавливает
        /// минимальную ширину окна, вмещающую все команды в одной строке
        /// </summary>
        /// <param name="e">Аргументы события</param>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            foreach (FlowLayoutPanel panel in new[]
                { _leftToolbar, _rightToolbar })
            {
                panel.AutoSize = false;
                panel.Dock = DockStyle.None;
                panel.WrapContents = false;

                foreach (Control control in panel.Controls)
                {
                    if (control is Controls.RoundedButton button)
                    {
                        button.Height = LogicalToDeviceUnits(40);
                        button.Padding = new Padding(
                            LogicalToDeviceUnits(12), 0,
                            LogicalToDeviceUnits(12), 0);
                        button.Margin = new Padding(0, 0,
                            LogicalToDeviceUnits(6), 0);
                        button.AutoSize = true;
                    }
                }
            }

            int runWidth = LogicalToDeviceUnits(140);

            foreach (string text in new[]
                { UiText.Run, UiText.Stop, UiText.Stopping })
            {
                runWidth = Math.Max(runWidth,
                    _runButton.GetContentSize(text, UiStyle.IconSize).Width);
            }

            _runButton.MinimumSize = new Size(runWidth, 0);
            _megapointIndicator.MinimumSize = new Size(
                _megapointIndicator.GetContentSize("mptsmz", 24).Width, 0);

            _smpSmzuIndicator.MinimumSize = new Size(
                _smpSmzuIndicator.GetContentSize("csv", 24).Width, 0);

            _separatorPanel.Size = new Size(LogicalToDeviceUnits(1),
                LogicalToDeviceUnits(28));

            _separatorPanel.Margin = new Padding(LogicalToDeviceUnits(8),
                LogicalToDeviceUnits(6), LogicalToDeviceUnits(12), 0);

            _toolbarPanel.Padding = new Padding(LogicalToDeviceUnits(16),
                LogicalToDeviceUnits(12), LogicalToDeviceUnits(16),
                LogicalToDeviceUnits(12));

            _leftToolbar.Layout += Toolbar_Layout;
            _rightToolbar.Layout += Toolbar_Layout;
            _isToolbarReady = true;
            ArrangeToolbar();
            Rectangle area = Screen.FromControl(this).WorkingArea;

            Size = new Size(Math.Min(Width, area.Width),
                Math.Min(Height, area.Height));

            Location = new Point(area.Left + Math.Max(0,
                (area.Width - Width) / 2), area.Top +
                Math.Max(0, (area.Height - Height) / 2));
            _progressLabel.Height = TextRenderer.MeasureText(
                _progressLabel.Text, _progressLabel.Font).Height +
                LogicalToDeviceUnits(2);

            _progressPanel.Height = _progressPanel.Padding.Vertical
                + _progressLabel.Height + TextRenderer.MeasureText(
                UiText.EmptyElapsedTime, _calculationTimeLabel.Font).Height
                + LogicalToDeviceUnits(2);

            ArrangeToolbar();
        }

        /// <summary>
        /// Удерживает команды в одной строке при изменении размера окна
        /// </summary>
        /// <param name="e">Аргументы раскладки формы</param>
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);

            if (_isToolbarReady)
            {
                ArrangeToolbar();
            }
        }

        /// <summary>
        /// Пересчитывает группы после смены текста или значков команд,
        /// включая загрузку файлов и переключение на кнопку «Остановить»
        /// </summary>
        /// <param name="sender">Группа команд</param>
        /// <param name="e">Аргументы раскладки группы</param>
        private void Toolbar_Layout(object? sender, LayoutEventArgs e)
        {
            if (_isToolbarReady)
            {
                ArrangeToolbar();
            }
        }

        /// <summary>
        /// Размещает группы в одной строке по фактическим размерам кнопок.
        /// Минимальная ширина учитывает рамку окна и зазор между группами
        /// </summary>
        private void ArrangeToolbar()
        {
            if (_isToolbarLayoutUpdating)
            {
                return;
            }

            _isToolbarLayoutUpdating = true;

            try
            {
                Size left = _leftToolbar.GetPreferredSize(
                    new Size(int.MaxValue, 0));

                Size right = _rightToolbar.GetPreferredSize(
                    new Size(int.MaxValue, 0));

                int gap = LogicalToDeviceUnits(8);

                int required = left.Width + gap + right.Width
                    + _toolbarPanel.Padding.Horizontal;

                MinimumSize = new Size(required + Width - ClientSize.Width,
                    LogicalToDeviceUnits(600));

                int available = Math.Max(required,
                    _toolbarPanel.ClientSize.Width)
                    - _toolbarPanel.Padding.Horizontal;

                int top = _toolbarPanel.Padding.Top;

                _leftToolbar.SetBounds(_toolbarPanel.Padding.Left, top,
                    left.Width, left.Height);

                _rightToolbar.SetBounds(_toolbarPanel.Padding.Left
                    + available - right.Width, top, right.Width,
                    right.Height);

                _toolbarPanel.Height = top + Math.Max(left.Height,
                    right.Height) + _toolbarPanel.Padding.Bottom;
            }
            finally
            {
                _isToolbarLayoutUpdating = false;
            }
        }

        /// <summary>
        /// Оформляет элементы панели инструментов
        /// </summary>
        private void ApplyTheme()
        {
            UiStyle.ApplyFlat(_loadButton, IconFactory.Upload);
            UiStyle.ApplyFlat(_saveButton, IconFactory.Save);
            UiStyle.ApplyFlat(_helpButton, IconFactory.Help);
            UiStyle.ApplyOutlined(_previewButton, IconFactory.View);
            UiStyle.ApplyOutlined(_archiveButton, IconFactory.Archive);
            UiStyle.ApplyOutlined(_mandatoryButton, IconFactory.List);
            UiStyle.ApplyFlat(_settingsButton, IconFactory.Settings);
            _progressIcon.Image = IconFactory.Create(
                IconFactory.Refresh, Palette.Purple, 32);
            SetRunButtonState(false);
            UpdateIndicators();
        }

        /// <summary>
        /// Заменяет кнопку «Запустить» кнопкой «Остановить» и обратно
        /// </summary>
        /// <param name="isCalculating">Признак выполнения расчета</param>
        private void SetRunButtonState(bool isCalculating)
        {
            if (isCalculating)
            {
                _runButton.Text = UiText.Stop;
                UiStyle.ApplyDanger(_runButton, IconFactory.Stop);
            }
            else
            {
                _runButton.Text = UiText.Run;
                UiStyle.ApplyPrimary(_runButton, IconFactory.Play);
            }
        }

        /// <summary>
        /// Обновляет индикаторы загруженных файлов: зеленый с флажком — файл
        /// загружен, серый — не загружен
        /// </summary>
        private void UpdateIndicators()
        {
            bool isLoaded = _session != null;
            Color foreColor = isLoaded
                ? Palette.Accent
                : Palette.TextMuted;

            Color fillColor = isLoaded
                ? Palette.AccentDark
                : Palette.SurfaceRaised;

            char? glyph = isLoaded
                ? IconFactory.CheckMark
                : (char?)null;

            UiStyle.ApplyPill(_megapointIndicator, foreColor, fillColor, glyph);
            UiStyle.ApplyPill(_smpSmzuIndicator, foreColor, fillColor, glyph);
        }

        /// <summary>
        /// Устанавливает доступность команд по состоянию системы
        /// </summary>
        private void UpdateCommands()
        {
            bool isBusy = _isLoading || _isCalculating;
            bool isLoaded = _session != null;
            _loadButton.Enabled = !isBusy;
            _saveButton.Enabled = !isBusy && _lastResult != null;
            _runButton.Enabled = _isCalculating
                ? _cancellation != null &&
                    !_cancellation.IsCancellationRequested
                : !_isLoading && isLoaded;

            _previewButton.Enabled = isLoaded && !_isLoading;
            _archiveButton.Enabled = true;
            _settingsButton.Enabled = !isBusy;
            _mandatoryButton.Enabled = !isBusy;
        }

        /// <summary>
        /// Показывает или скрывает строку хода расчета
        /// </summary>
        /// <param name="isVisible">Признак отображения</param>
        private void ShowProgress(bool isVisible)
        {
            UpdateProgress(0);
            _progressPanel.Visible = isVisible;
        }

        /// <summary>
        /// Возвращает прошедшее время с защитой от остановки часов в STA
        /// </summary>
        /// <returns>Длительность текущего или последнего расчета</returns>
        private TimeSpan GetCalculationElapsed()
        {
            lock (_calculationClock)
            {
                return _calculationClock.Elapsed;
            }
        }

        /// <summary>
        /// Останавливает отсчет сразу после завершения рабочего вызова,
        /// включая отмену и ошибку. Время чтения окна ошибки не учитывается
        /// </summary>
        private void StopCalculationClock()
        {
            lock (_calculationClock)
            {
                _calculationClock.Stop();
            }
        }

        /// <summary>
        /// Обновляет время расчета под надписью о ходе выполнения.
        /// </summary>
        /// <param name="sender">Таймер интерфейса</param>
        /// <param name="e">Аргументы события</param>
        private void CalculationTimer_Tick(object? sender, EventArgs e)
        {
            _calculationTimeLabel.Text = TextFormat.ElapsedTime(
                GetCalculationElapsed());
        }

        /// <summary>
        /// Обновляет процент выполнения расчета
        /// </summary>
        /// <param name="percent">Процент выполнения</param>
        private void UpdateProgress(int percent)
        {
            int value = Math.Max(0, Math.Min(100, percent));
            _progressBar.Value = value;
            _progressPercentLabel.Text = value + "%";
        }

        /// <summary>
        /// Выводит сообщение об ошибке
        /// </summary>
        /// <param name="message">Сообщение</param>
        /// <param name="details">Пояснение</param>
        private void ShowError(string message, string? details)
        {
            string text = string.IsNullOrEmpty(details)
                ? message
                : message +
                    Environment.NewLine + Environment.NewLine + details;
            MessageBox.Show(this, text, MessageCaption, MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        /// <summary>
        /// Запрашивает подтверждение и останавливает расчет после текущего
        /// расчета УР
        /// </summary>
        private void RequestStop()
        {
            if (_cancellation == null || _cancellation.IsCancellationRequested)
            {
                return;
            }

            bool isConfirmed = ConfirmationForm.Confirm(this,
                "Остановить расчёт?",
                ("Расчёт будет остановлен после завершения текущего " +
                "расчёта установившегося режима. ") +
                ("Результаты незавершённого расчёта в архив не сохраняются."),
                UiText.Stop, "Продолжить расчёт", true);

            if (isConfirmed && _cancellation != null)
            {
                _cancellation.Cancel();
                _runButton.Text = UiText.Stopping;
                UpdateCommands();
            }
        }

        /// <summary>
        /// Открывает таблицу обязательных состояний СКРМ
        /// </summary>
        /// <param name="sender">Элемент управления, вызвавший событие</param>
        /// <param name="e">Данные события интерфейса</param>
        [SuppressMessage("Design", "CA1031",
            Justification = "Граница интерфейса сообщает об отказе " +
                "операции и восстанавливает состояние формы.")]
        private void MandatoryButton_Click(object? sender, EventArgs e)
        {
            if (_isLoading || _isCalculating)
            {
                return;
            }

            try
            {
                using var form = new MandatoryPositionsForm(
                    _services.MandatoryPositions, _session?.Catalog);
                form.ShowDialog(this);
            }
            catch (Exception exception)
            {
                ShowError("Не удалось открыть обязательные состояния СКРМ",
                    exception is VrdoException error
                        ? error.Message + Environment.NewLine + error.Details
                        : exception.Message);
            }
        }

        /// <summary>
        /// Загружает исходные данные: открывает окно «Загрузка данных» и
        /// передает пути к файлам сервису загрузки данных
        /// </summary>
        /// <param name="sender">Кнопка «Загрузить»</param>
        /// <param name="e">Аргументы события</param>
        [SuppressMessage("Design", "CA1031",
            Justification = "Граница интерфейса сообщает об отказе " +
                "операции и восстанавливает состояние формы.")]
        private async void LoadButton_Click(object? sender, EventArgs e)
        {
            if (_isLoading || _isCalculating)
            {
                return;
            }

            string? megapointPath;
            string? smpSmzuPath;
            string? smpVzdPath;
            using (LoadDataForm form =
                new(_session?.MegapointPath,
                _session?.SmpSmzuPath, _services.Settings.ResultsDirectory,
                _services.Settings.FilesRegimDirectory,
                _services.Settings.SmzuDateFile))
            {
                if (form.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                megapointPath = form.MegapointPath;
                smpSmzuPath = form.SmpSmzuPath;
                smpVzdPath = form.SmpVzdPath;
            }

            if (megapointPath == null || smpSmzuPath == null ||
                smpVzdPath == null)
            {
                return;
            }

            _isLoading = true;
            UpdateCommands();
            UseWaitCursor = true;

            try
            {
                SessionData session = await _services.Worker.Run(() =>
                    _services.DataLoad.Load(megapointPath, smpSmzuPath,
                    smpVzdPath)).ConfigureAwait(true);
                _session = session;
                _lastResult = null;
                _previewForm?.Close();
            }
            catch (VrdoException exception)
            {
                ShowError(exception.Message, exception.Details);
            }
            catch (Exception exception)
            {
                ShowError("Ошибка загрузки исходных данных",
                    exception.Message);
            }
            finally
            {
                _isLoading = false;
                UseWaitCursor = false;
                UpdateIndicators();
                UpdateCommands();
            }
        }

        /// <summary>
        /// Запускает расчет или останавливает выполняющийся расчет
        /// </summary>
        /// <param name="sender">Кнопка «Запустить» / «Остановить»</param>
        /// <param name="e">Аргументы события</param>
        [SuppressMessage("Design", "CA1031",
            Justification = "Граница интерфейса сообщает об отказе " +
                "операции и восстанавливает состояние формы.")]
        private async void RunButton_Click(object? sender, EventArgs e)
        {
            if (_isCalculating)
            {
                RequestStop();
                return;
            }

            SessionData? session = _session;

            if (session == null)
            {
                MessageBox.Show(this,
                    "Необходимо загрузить данные форматов .csv и .mptsmz.",
                    MessageCaption, MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                LoadButton_Click(sender, e);

                return;
            }

            CancellationTokenSource cancellation =
                new();
            CancellationToken token = cancellation.Token;
            _cancellation = cancellation;
            _isCalculating = true;
            SetRunButtonState(true);
            ShowProgress(true);
            UpdateCommands();
            Progress<int> progress = new(UpdateProgress);
            lock (_calculationClock)
            {
                _calculationClock.Restart();
            }

            _calculationTimeLabel.Text = UiText.EmptyElapsedTime;
            _calculationTimer.Start();

            try
            {
                CalculationResult result = await _services.Worker.Run(() =>
                {
                    try
                    {
                        return _services.Regulation.Run(
                            session, progress, token);
                    }
                    finally
                    {
                        StopCalculationClock();
                    }
                }).ConfigureAwait(true);
                _lastResult = result;

                if (_previewForm != null && !_previewForm.IsDisposed)
                {
                    _previewForm.SetResult(result);
                }

                if (_archiveForm != null && !_archiveForm.IsDisposed)
                {
                    _archiveForm.RefreshResults();
                }
            }
            catch (OperationCanceledException)
            {
                StopCalculationClock();
            }
            catch (VrdoException exception)
            {
                StopCalculationClock();
                ShowError(exception.Message, exception.Details);
            }
            catch (Exception exception)
            {
                StopCalculationClock();
                ShowError("Ошибка расчета", exception.Message);
            }
            finally
            {
                StopCalculationClock();
                _calculationTimer.Stop();
                _services.Protocol.Add(ProtocolTag.Info,
                    "Время расчета: " + TextFormat.Duration(
                        GetCalculationElapsed()));
                _isCalculating = false;
                _cancellation = null;
                cancellation.Dispose();
                SetRunButtonState(false);
                ShowProgress(false);
                UpdateCommands();
            }

            if (_isCloseRequested)
            {
                Close();
            }
        }

        /// <summary>
        /// Сохраняет результаты последнего завершенного расчета в файл
        /// smp_smzu.csv
        /// </summary>
        /// <param name="sender">Кнопка «Сохранить»</param>
        /// <param name="e">Аргументы события</param>
        private void SaveButton_Click(object? sender, EventArgs e)
        {
            CalculationResult? result = _lastResult;

            if (result == null)
            {
                MessageBox.Show(this,
                    ("Результаты для сохранения отсутствуют: расчёт" +
                    " не выполнялся."), MessageCaption, MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            string defaultPath = ResultExportService.GetDefaultPath(result);
            using SaveFileDialog dialog = new();
            dialog.Title = "Сохранение результатов расчёта №" +
                result.Number;
            dialog.Filter = UiText.TopologyFileFilter;
            dialog.DefaultExt = "csv";
            dialog.AddExtension = true;
            dialog.OverwritePrompt = true;
            string? directory = Path.GetDirectoryName(defaultPath);

            if (!string.IsNullOrEmpty(directory)
                && Directory.Exists(directory))
            {
                dialog.InitialDirectory = directory;
            }

            dialog.FileName = Path.GetFileName(defaultPath);

            while (dialog.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    int count = _services.ResultExport.Export(result,
                        dialog.FileName);
                    MessageBox.Show(this, "Результаты расчёта №" +
                        result.Number + " сохранены." +
                        Environment.NewLine + dialog.FileName +
                        Environment.NewLine + "Добавлено записей: " +
                        count, MessageCaption, MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }
                catch (DataFileException exception)
                {
                    ShowError(exception.Message, exception.Details);
                }
            }
        }

        /// <summary>
        /// Открывает окно справки
        /// </summary>
        /// <param name="sender">Кнопка «Справка»</param>
        /// <param name="e">Аргументы события</param>
        private void HelpButton_Click(object? sender, EventArgs e)
        {
            if (_helpForm == null || _helpForm.IsDisposed)
            {
                _helpForm = new HelpForm();
                _helpForm.Show(this);
            }
            else
            {
                _helpForm.Activate();
            }
        }

        /// <summary>
        /// Открывает форму «Напряжение по часам»
        /// </summary>
        /// <param name="sender">Кнопка «Предпросмотр»</param>
        /// <param name="e">Аргументы события</param>
        [SuppressMessage("Design", "CA1031",
            Justification = "Граница интерфейса сообщает об отказе " +
                "операции и восстанавливает состояние формы.")]
        private void PreviewButton_Click(object? sender, EventArgs e)
        {
            SessionData? session = _session;

            if (session == null)
            {
                return;
            }

            if (_previewForm != null && !_previewForm.IsDisposed)
            {
                _previewForm.Activate();
                return;
            }

            try
            {
                _previewForm = new HourlyVoltageForm(session, _lastResult,
                    _services.HourlyLayout);
                _previewForm.Show(this);
            }
            catch (Exception exception)
            {
                ShowError(DataLoadService.DatabaseErrorMessage,
                    exception.Message);
            }
        }

        /// <summary>
        /// Открывает форму «Архив расчетов»
        /// </summary>
        /// <param name="sender">Кнопка «Архив»</param>
        /// <param name="e">Аргументы события</param>
        private void ArchiveButton_Click(object? sender, EventArgs e)
        {
            if (_archiveForm != null && !_archiveForm.IsDisposed)
            {
                _archiveForm.RefreshResults();
                _archiveForm.Activate();
                return;
            }

            _archiveForm = new ArchiveForm(_services.Archive,
                _services.HourlyLayout);
            _archiveForm.Show(this);
        }

        /// <summary>
        /// Открывает окно «Таблица эффективности»
        /// </summary>
        /// <param name="sender">Кнопка «Настройка»</param>
        /// <param name="e">Аргументы события</param>
        [SuppressMessage("Design", "CA1031",
            Justification = "Граница интерфейса сообщает об отказе " +
                "операции и восстанавливает состояние формы.")]
        private async void SettingsButton_Click(object? sender, EventArgs e)
        {
            if (_isCalculating || _isLoading)
            {
                return;
            }

            try
            {
                HourlyLayout? layout;
                using (var form = new EfficiencyTableForm(
                    _services.EfficiencyTable, _session?.Catalog,
                    _services.ControlPointNodes))
                {
                    form.ShowDialog(this);
                    layout = form.UpdatedLayout;
                }

                if (layout == null)
                {
                    return;
                }

                _services.UpdateHourlyLayout(layout);
                _previewForm?.Close();
                _archiveForm?.Close();
                _lastResult = null;
                SessionData? previous = _session;
                _session = null;

                if (previous != null)
                {
                    _isLoading = true;
                    UseWaitCursor = true;
                    UpdateCommands();
                    _session = await _services.Worker.Run(() =>
                        _services.DataLoad.Load(
                            previous.MegapointPath, previous.SmpSmzuPath,
                            previous.SmpVzdPath)).ConfigureAwait(true);
                }
            }
            catch (VrdoException exception)
            {
                ShowError(exception.Message, exception.Details);
            }
            catch (Exception exception)
            {
                ShowError("Не удалось обновить данные после смены узла",
                    exception.Message);
            }
            finally
            {
                _isLoading = false;
                UseWaitCursor = false;
                UpdateIndicators();
                UpdateCommands();
            }
        }

        /// <summary>
        /// При закрытии во время расчета запрашивает подтверждение и
        /// останавливает расчет
        /// </summary>
        /// <param name="sender">Форма</param>
        /// <param name="e">Аргументы события</param>
        private void MainForm_FormClosing(object? sender,
            FormClosingEventArgs e)
        {
            if (!_isCalculating && !_isLoading)
            {
                return;
            }

            e.Cancel = true;

            if (_isCalculating && !_isCloseRequested)
            {
                bool isConfirmed = ConfirmationForm.Confirm(this,
                    "Закрыть программу?",
                    ("Идёт расчёт. Расчёт будет остановлен, результаты " +
                    "незавершённого расчёта не сохранятся."), UiText.Close,
                    "Продолжить расчёт", true);

                if (isConfirmed)
                {
                    _isCloseRequested = true;
                    _cancellation?.Cancel();
                    UpdateCommands();
                }
            }
        }
    }
}
