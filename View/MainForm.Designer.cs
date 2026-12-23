#nullable disable
namespace VrdoPdg.View
{
    /// <summary>
    /// Определяет элементы интерфейса окна главного окна приложения
    /// </summary>
    partial class MainForm
    {
        /// <summary>
        /// Контейнер компонентов формы
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Освобождает ресурсы формы
        /// </summary>
        /// <param name="disposing">Признак освобождения
        /// управляемых ресурсов</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <summary>
        /// Создает элементы управления формы
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            System.ComponentModel.ComponentResourceManager resources =
                new System.ComponentModel.ComponentResourceManager(
                    typeof(MainForm));
            _toolbarPanel = new System.Windows.Forms.Panel();
            _rightToolbar = new System.Windows.Forms.FlowLayoutPanel();
            _megapointIndicator = new VrdoPdg.View.Controls.RoundedButton();
            _smpSmzuIndicator = new VrdoPdg.View.Controls.RoundedButton();
            _settingsButton = new VrdoPdg.View.Controls.RoundedButton();
            _leftToolbar = new System.Windows.Forms.FlowLayoutPanel();
            _loadButton = new VrdoPdg.View.Controls.RoundedButton();
            _saveButton = new VrdoPdg.View.Controls.RoundedButton();
            _helpButton = new VrdoPdg.View.Controls.RoundedButton();
            _separatorPanel = new System.Windows.Forms.Panel();
            _runButton = new VrdoPdg.View.Controls.RoundedButton();
            _previewButton = new VrdoPdg.View.Controls.RoundedButton();
            _archiveButton = new VrdoPdg.View.Controls.RoundedButton();
            _mandatoryButton = new VrdoPdg.View.Controls.RoundedButton();
            _toolbarLine = new System.Windows.Forms.Panel();
            _progressPanel = new System.Windows.Forms.Panel();
            _progressBar = new VrdoPdg.View.Controls.SlimProgressBar();
            _progressPercentLabel = new System.Windows.Forms.Label();
            _progressLabel = new System.Windows.Forms.Label();
            _progressTextPanel = new System.Windows.Forms.Panel();
            _calculationTimeLabel = new System.Windows.Forms.Label();
            _calculationTimer = new System.Windows.Forms.Timer(components);
            _progressIcon = new System.Windows.Forms.PictureBox();
            _contentPanel = new System.Windows.Forms.Panel();
            _protocolPanel = new VrdoPdg.View.Controls.ProtocolPanel();
            _toolbarPanel.SuspendLayout();
            _rightToolbar.SuspendLayout();
            _leftToolbar.SuspendLayout();
            _progressPanel.SuspendLayout();
            _progressTextPanel.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)_progressIcon).BeginInit();
            _contentPanel.SuspendLayout();
            SuspendLayout();
            // 
            // _toolbarPanel
            // 
            _toolbarPanel.BackColor = System.Drawing.Color.FromArgb(17, 17, 17);
            _toolbarPanel.Controls.Add(_rightToolbar);
            _toolbarPanel.Controls.Add(_leftToolbar);
            _toolbarPanel.Dock = System.Windows.Forms.DockStyle.Top;
            _toolbarPanel.Location = new System.Drawing.Point(0, 0);
            _toolbarPanel.Margin = new System.Windows.Forms.Padding(4);
            _toolbarPanel.Name = "_toolbarPanel";
            _toolbarPanel.Padding =
                new System.Windows.Forms.Padding(24, 18, 24, 18);
            _toolbarPanel.Size = new System.Drawing.Size(2178, 99);
            _toolbarPanel.TabIndex = 0;
            // 
            // _rightToolbar
            // 
            _rightToolbar.AutoSize = true;
            _rightToolbar.Controls.Add(_megapointIndicator);
            _rightToolbar.Controls.Add(_smpSmzuIndicator);
            _rightToolbar.Controls.Add(_settingsButton);
            _rightToolbar.Dock = System.Windows.Forms.DockStyle.Right;
            _rightToolbar.Location = new System.Drawing.Point(1686, 18);
            _rightToolbar.Margin = new System.Windows.Forms.Padding(4);
            _rightToolbar.Name = "_rightToolbar";
            _rightToolbar.Size = new System.Drawing.Size(468, 63);
            _rightToolbar.TabIndex = 1;
            _rightToolbar.WrapContents = false;
            // 
            // _megapointIndicator
            // 
            _megapointIndicator.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _megapointIndicator.Location = new System.Drawing.Point(0, 9);
            _megapointIndicator.Margin =
                new System.Windows.Forms.Padding(0, 9, 12, 0);
            _megapointIndicator.Name = "_megapointIndicator";
            _megapointIndicator.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _megapointIndicator.Size = new System.Drawing.Size(150, 45);
            _megapointIndicator.TabIndex = 0;
            _megapointIndicator.TabStop = false;
            _megapointIndicator.Text = "mptsmz";
            // 
            // _smpSmzuIndicator
            // 
            _smpSmzuIndicator.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _smpSmzuIndicator.Location = new System.Drawing.Point(162, 9);
            _smpSmzuIndicator.Margin =
                new System.Windows.Forms.Padding(0, 9, 24, 0);
            _smpSmzuIndicator.Name = "_smpSmzuIndicator";
            _smpSmzuIndicator.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _smpSmzuIndicator.Size = new System.Drawing.Size(150, 45);
            _smpSmzuIndicator.TabIndex = 1;
            _smpSmzuIndicator.TabStop = false;
            _smpSmzuIndicator.Text = "csv";
            // 
            // _settingsButton
            // 
            _settingsButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _settingsButton.AutoSize = true;
            _settingsButton.Location = new System.Drawing.Point(336, 0);
            _settingsButton.Margin = new System.Windows.Forms.Padding(0);
            _settingsButton.Name = "_settingsButton";
            _settingsButton.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _settingsButton.Size = new System.Drawing.Size(132, 60);
            _settingsButton.TabIndex = 2;
            _settingsButton.Text = "Настройка";
            _settingsButton.Click += SettingsButton_Click;
            // 
            // _leftToolbar
            // 
            _leftToolbar.AutoSize = true;
            _leftToolbar.Controls.Add(_loadButton);
            _leftToolbar.Controls.Add(_saveButton);
            _leftToolbar.Controls.Add(_helpButton);
            _leftToolbar.Controls.Add(_separatorPanel);
            _leftToolbar.Controls.Add(_runButton);
            _leftToolbar.Controls.Add(_previewButton);
            _leftToolbar.Controls.Add(_archiveButton);
            _leftToolbar.Controls.Add(_mandatoryButton);
            _leftToolbar.Dock = System.Windows.Forms.DockStyle.Left;
            _leftToolbar.Location = new System.Drawing.Point(24, 18);
            _leftToolbar.Margin = new System.Windows.Forms.Padding(4);
            _leftToolbar.Name = "_leftToolbar";
            _leftToolbar.Size = new System.Drawing.Size(1003, 63);
            _leftToolbar.TabIndex = 0;
            _leftToolbar.WrapContents = false;
            // 
            // _loadButton
            // 
            _loadButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _loadButton.AutoSize = true;
            _loadButton.Location = new System.Drawing.Point(0, 0);
            _loadButton.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            _loadButton.Name = "_loadButton";
            _loadButton.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _loadButton.Size = new System.Drawing.Size(125, 60);
            _loadButton.TabIndex = 0;
            _loadButton.Text = "Загрузить";
            _loadButton.Click += LoadButton_Click;
            // 
            // _saveButton
            // 
            _saveButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _saveButton.AutoSize = true;
            _saveButton.Location = new System.Drawing.Point(131, 0);
            _saveButton.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            _saveButton.Name = "_saveButton";
            _saveButton.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _saveButton.Size = new System.Drawing.Size(131, 60);
            _saveButton.TabIndex = 1;
            _saveButton.Text = "Сохранить";
            _saveButton.Click += SaveButton_Click;
            // 
            // _helpButton
            // 
            _helpButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _helpButton.AutoSize = true;
            _helpButton.Location = new System.Drawing.Point(268, 0);
            _helpButton.Margin = new System.Windows.Forms.Padding(0, 0, 6, 0);
            _helpButton.Name = "_helpButton";
            _helpButton.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _helpButton.Size = new System.Drawing.Size(114, 60);
            _helpButton.TabIndex = 2;
            _helpButton.Text = "Справка";
            _helpButton.Click += HelpButton_Click;
            // 
            // _separatorPanel
            // 
            _separatorPanel.BackColor =
                System.Drawing.Color.FromArgb(48, 48, 48);
            _separatorPanel.Location = new System.Drawing.Point(406, 6);
            _separatorPanel.Margin =
                new System.Windows.Forms.Padding(18, 6, 24, 6);
            _separatorPanel.Name = "_separatorPanel";
            _separatorPanel.Size = new System.Drawing.Size(2, 48);
            _separatorPanel.TabIndex = 3;
            // 
            // _runButton
            // 
            _runButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _runButton.Location = new System.Drawing.Point(432, 0);
            _runButton.Margin = new System.Windows.Forms.Padding(0, 0, 12, 0);
            _runButton.Name = "_runButton";
            _runButton.Padding = new System.Windows.Forms.Padding(21, 0, 21, 0);
            _runButton.Size = new System.Drawing.Size(225, 60);
            _runButton.TabIndex = 4;
            _runButton.Text = "Запустить";
            _runButton.Click += RunButton_Click;
            // 
            // _previewButton
            // 
            _previewButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _previewButton.AutoSize = true;
            _previewButton.Location = new System.Drawing.Point(669, 0);
            _previewButton.Margin =
                new System.Windows.Forms.Padding(0, 0, 12, 0);
            _previewButton.Name = "_previewButton";
            _previewButton.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _previewButton.Size = new System.Drawing.Size(122, 60);
            _previewButton.TabIndex = 5;
            _previewButton.Text = "Результат";
            _previewButton.Click += PreviewButton_Click;
            // 
            // _archiveButton
            // 
            _archiveButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _archiveButton.AutoSize = true;
            _archiveButton.Location = new System.Drawing.Point(803, 0);
            _archiveButton.Margin = new System.Windows.Forms.Padding(0);
            _archiveButton.Name = "_archiveButton";
            _archiveButton.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _archiveButton.Size = new System.Drawing.Size(96, 60);
            _archiveButton.TabIndex = 6;
            _archiveButton.Text = "Архив";
            _archiveButton.Click += ArchiveButton_Click;
            // 
            // _mandatoryButton
            // 
            _mandatoryButton.AccessibleRole =
                System.Windows.Forms.AccessibleRole.PushButton;
            _mandatoryButton.AutoSize = true;
            _mandatoryButton.Location = new System.Drawing.Point(911, 0);
            _mandatoryButton.Margin =
                new System.Windows.Forms.Padding(12, 0, 0, 0);
            _mandatoryButton.Name = "_mandatoryButton";
            _mandatoryButton.Padding =
                new System.Windows.Forms.Padding(21, 0, 21, 0);
            _mandatoryButton.Size = new System.Drawing.Size(92, 60);
            _mandatoryButton.TabIndex = 7;
            _mandatoryButton.Text = "СКРМ";
            _mandatoryButton.Click += MandatoryButton_Click;
            // 
            // _toolbarLine
            // 
            _toolbarLine.BackColor = System.Drawing.Color.FromArgb(48, 48, 48);
            _toolbarLine.Dock = System.Windows.Forms.DockStyle.Top;
            _toolbarLine.Location = new System.Drawing.Point(0, 99);
            _toolbarLine.Margin = new System.Windows.Forms.Padding(4);
            _toolbarLine.Name = "_toolbarLine";
            _toolbarLine.Size = new System.Drawing.Size(2178, 2);
            _toolbarLine.TabIndex = 1;
            // 
            // _progressPanel
            // 
            _progressPanel.BackColor =
                System.Drawing.Color.FromArgb(24, 24, 24);
            _progressPanel.Controls.Add(_progressBar);
            _progressPanel.Controls.Add(_progressPercentLabel);
            _progressPanel.Controls.Add(_progressTextPanel);
            _progressPanel.Controls.Add(_progressIcon);
            _progressPanel.Dock = System.Windows.Forms.DockStyle.Top;
            _progressPanel.Location = new System.Drawing.Point(0, 101);
            _progressPanel.Margin = new System.Windows.Forms.Padding(4);
            _progressPanel.Name = "_progressPanel";
            _progressPanel.Padding =
                new System.Windows.Forms.Padding(30, 18, 30, 18);
            _progressPanel.Size = new System.Drawing.Size(2178, 105);
            _progressPanel.TabIndex = 2;
            _progressPanel.Visible = false;
            // 
            // _progressBar
            // 
            _progressBar.AccessibleRole =
                System.Windows.Forms.AccessibleRole.ProgressBar;
            _progressBar.Dock = System.Windows.Forms.DockStyle.Fill;
            _progressBar.Location = new System.Drawing.Point(300, 18);
            _progressBar.Margin = new System.Windows.Forms.Padding(4);
            _progressBar.Name = "_progressBar";
            _progressBar.ProgressColor =
                System.Drawing.Color.FromArgb(176, 150, 255);
            _progressBar.Size = new System.Drawing.Size(1758, 33);
            _progressBar.TabIndex = 0;
            _progressBar.TabStop = false;
            _progressBar.TrackColor =
                System.Drawing.Color.FromArgb(40, 40, 40);
            // 
            // _progressPercentLabel
            // 
            _progressPercentLabel.Dock = System.Windows.Forms.DockStyle.Right;
            _progressPercentLabel.Font =
                new System.Drawing.Font("Consolas", 10F);
            _progressPercentLabel.ForeColor =
                System.Drawing.Color.FromArgb(176, 150, 255);
            _progressPercentLabel.Location =
                new System.Drawing.Point(2058, 18);
            _progressPercentLabel.Margin =
                new System.Windows.Forms.Padding(4, 0, 4, 0);
            _progressPercentLabel.Name = "_progressPercentLabel";
            _progressPercentLabel.Size = new System.Drawing.Size(90, 33);
            _progressPercentLabel.TabIndex = 1;
            _progressPercentLabel.Text = "0%";
            _progressPercentLabel.TextAlign =
                System.Drawing.ContentAlignment.MiddleRight;
            // 
            // _progressLabel
            // 
            _progressLabel.Dock = System.Windows.Forms.DockStyle.Top;
            _progressLabel.Font =
                new System.Drawing.Font("Segoe UI Semibold", 10.5F);
            _progressLabel.ForeColor =
                System.Drawing.Color.FromArgb(236, 236, 236);
            _progressLabel.Location = new System.Drawing.Point(75, 18);
            _progressLabel.Margin =
                new System.Windows.Forms.Padding(4, 0, 4, 0);
            _progressLabel.Name = "_progressLabel";
            _progressLabel.Size = new System.Drawing.Size(225, 33);
            _progressLabel.TabIndex = 2;
            _progressLabel.Text = "Идет расчет…";
            _progressLabel.TextAlign =
                System.Drawing.ContentAlignment.MiddleLeft;
            //
            // _progressTextPanel
            //
            _progressTextPanel.Controls.Add(_calculationTimeLabel);
            _progressTextPanel.Controls.Add(_progressLabel);
            _progressTextPanel.Dock = System.Windows.Forms.DockStyle.Left;
            _progressTextPanel.Name = "_progressTextPanel";
            _progressTextPanel.Size = new System.Drawing.Size(225, 69);
            _progressTextPanel.TabIndex = 4;
            //
            // _calculationTimeLabel
            //
            _calculationTimeLabel.Dock = System.Windows.Forms.DockStyle.Fill;
            _calculationTimeLabel.Font =
                new System.Drawing.Font("Consolas", 9.5F);
            _calculationTimeLabel.ForeColor =
                System.Drawing.Color.FromArgb(176, 150, 255);
            _calculationTimeLabel.Name = "_calculationTimeLabel";
            _calculationTimeLabel.Text = "00:00:00";
            _calculationTimeLabel.TextAlign =
                System.Drawing.ContentAlignment.MiddleLeft;
            _calculationTimeLabel.TabIndex = 0;
            //
            // _calculationTimer
            //
            _calculationTimer.Interval = 250;
            _calculationTimer.Tick += CalculationTimer_Tick;
            // 
            // _progressIcon
            // 
            _progressIcon.Dock = System.Windows.Forms.DockStyle.Left;
            _progressIcon.Location = new System.Drawing.Point(30, 18);
            _progressIcon.Margin = new System.Windows.Forms.Padding(4);
            _progressIcon.Name = "_progressIcon";
            _progressIcon.Size = new System.Drawing.Size(45, 33);
            _progressIcon.SizeMode =
                System.Windows.Forms.PictureBoxSizeMode.CenterImage;
            _progressIcon.TabIndex = 3;
            _progressIcon.TabStop = false;
            // 
            // _contentPanel
            // 
            _contentPanel.BackColor = System.Drawing.Color.FromArgb(17, 17, 17);
            _contentPanel.Controls.Add(_protocolPanel);
            _contentPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            _contentPanel.Location = new System.Drawing.Point(0, 170);
            _contentPanel.Margin = new System.Windows.Forms.Padding(4);
            _contentPanel.Name = "_contentPanel";
            _contentPanel.Padding = new System.Windows.Forms.Padding(30);
            _contentPanel.Size = new System.Drawing.Size(2178, 852);
            _contentPanel.TabIndex = 3;
            // 
            // _protocolPanel
            // 
            _protocolPanel.BackColor =
                System.Drawing.Color.FromArgb(17, 17, 17);
            _protocolPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            _protocolPanel.Location = new System.Drawing.Point(30, 30);
            _protocolPanel.Margin = new System.Windows.Forms.Padding(4);
            _protocolPanel.Name = "_protocolPanel";
            _protocolPanel.Size = new System.Drawing.Size(2118, 792);
            _protocolPanel.TabIndex = 0;
            // 
            // MainForm
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(144F, 144F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            BackColor = System.Drawing.Color.FromArgb(17, 17, 17);
            ClientSize = new System.Drawing.Size(2178, 1022);
            Controls.Add(_contentPanel);
            Controls.Add(_progressPanel);
            Controls.Add(_toolbarLine);
            Controls.Add(_toolbarPanel);
            ForeColor = System.Drawing.Color.FromArgb(236, 236, 236);
            Icon = (System.Drawing.Icon)resources.GetObject("$this.Icon");
            Margin = new System.Windows.Forms.Padding(4);
            MinimumSize = new System.Drawing.Size(1500, 600);
            Name = "MainForm";
            StartPosition =
                System.Windows.Forms.FormStartPosition.CenterScreen;
            Text = "ВРДО ПДГ";
            FormClosing += MainForm_FormClosing;
            _toolbarPanel.ResumeLayout(false);
            _toolbarPanel.PerformLayout();
            _rightToolbar.ResumeLayout(false);
            _rightToolbar.PerformLayout();
            _leftToolbar.ResumeLayout(false);
            _leftToolbar.PerformLayout();
            _progressPanel.ResumeLayout(false);
            _progressTextPanel.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)_progressIcon).EndInit();
            _contentPanel.ResumeLayout(false);
            ResumeLayout(false);
        }

        /// <summary>
        /// Панель инструментов
        /// </summary>
        private System.Windows.Forms.Panel _toolbarPanel;

        /// <summary>
        /// Левая группа панели инструментов: файловые операции, справка,
        /// расчет и просмотр
        /// </summary>
        private System.Windows.Forms.FlowLayoutPanel _leftToolbar;

        /// <summary>
        /// Правая группа панели инструментов: индикаторы файлов и настройка
        /// </summary>
        private System.Windows.Forms.FlowLayoutPanel _rightToolbar;

        /// <summary>
        /// Кнопка «Загрузить»
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _loadButton;

        /// <summary>
        /// Кнопка «Сохранить»
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _saveButton;

        /// <summary>
        /// Кнопка «Справка»
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _helpButton;

        /// <summary>
        /// Вертикальный разделитель панели инструментов
        /// </summary>
        private System.Windows.Forms.Panel _separatorPanel;

        /// <summary>
        /// Кнопка «Запустить» / «Остановить»
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _runButton;

        /// <summary>
        /// Кнопка «Предпросмотр»
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _previewButton;

        /// <summary>
        /// Кнопка «Архив»
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _archiveButton;

        /// <summary>
        /// Обязательные состояния СКРМ
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _mandatoryButton;

        /// <summary>
        /// Индикатор загрузки файла МТ
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _megapointIndicator;

        /// <summary>
        /// Индикатор загрузки файла smp_smzu.csv
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _smpSmzuIndicator;

        /// <summary>
        /// Кнопка «Настройка»
        /// </summary>
        private VrdoPdg.View.Controls.RoundedButton _settingsButton;

        /// <summary>
        /// Линия под панелью инструментов
        /// </summary>
        private System.Windows.Forms.Panel _toolbarLine;

        /// <summary>
        /// Строка хода расчета
        /// </summary>
        private System.Windows.Forms.Panel _progressPanel;

        /// <summary>
        /// Значок строки хода расчета
        /// </summary>
        private System.Windows.Forms.PictureBox _progressIcon;

        /// <summary>
        /// Надпись «Идёт расчёт…»
        /// </summary>
        private System.Windows.Forms.Label _progressLabel;

        /// <summary>
        /// Две строки подписи и прошедшего времени расчета
        /// </summary>
        private System.Windows.Forms.Panel _progressTextPanel;

        /// <summary>
        /// Прошедшее время текущего расчета в формате ЧЧ:ММ:СС
        /// </summary>
        private System.Windows.Forms.Label _calculationTimeLabel;

        /// <summary>
        /// Таймер обновления интерфейса; освобождается контейнером формы
        /// </summary>
        private System.Windows.Forms.Timer _calculationTimer;

        /// <summary>
        /// Процент выполнения расчета
        /// </summary>
        private System.Windows.Forms.Label _progressPercentLabel;

        /// <summary>
        /// Полоса хода расчета
        /// </summary>
        private VrdoPdg.View.Controls.SlimProgressBar _progressBar;

        /// <summary>
        /// Область панели протокола
        /// </summary>
        private System.Windows.Forms.Panel _contentPanel;

        /// <summary>
        /// Панель «Протокол расчета»
        /// </summary>
        private VrdoPdg.View.Controls.ProtocolPanel _protocolPanel;
    }
}
