using System;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using VrdoPdg.View.Theme;

namespace VrdoPdg.View.Controls
{
    /// <summary>
    /// Карточка исходного файла окна «Загрузка данных»: формат и имя файла,
    /// путь и статус загрузки. Незагруженный файл — серый фон и пунктирная
    /// рамка, загруженный — зеленые фон и рамка с флажком
    /// </summary>
    internal sealed class FileCard : UserControl
    {
        /// <summary>
        /// Рамка карточки
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly RoundedPanel _frame;

        /// <summary>
        /// Значок карточки
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly RoundedPanel _iconBox;

        /// <summary>
        /// Изображение значка
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly PictureBox _icon;

        /// <summary>
        /// Наименование файла: «Мегаточка» или «Топология сети»
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly Label _titleLabel;

        /// <summary>
        /// Расширение файла
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly Label _extensionLabel;

        /// <summary>
        /// Имя файла или «Файл не выбран»
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly Label _nameLabel;

        /// <summary>
        /// Путь к файлу или статус загрузки
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly Label _statusLabel;

        /// <summary>
        /// Кнопка «Выбрать файл» / «Заменить»
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly RoundedButton _chooseButton;

        /// <summary>
        /// Подсказка: предлагаемый путь к файлу
        /// </summary>
        private string _hintPath = string.Empty;

        /// <summary>
        /// Создает карточку файла
        /// </summary>
        public FileCard()
        {
            BackColor = Palette.Surface;
            Size = new Size(470, 96);
            _frame = new RoundedPanel
            {
                Dock = DockStyle.Fill,
                BorderRadius = 14,
                BorderThickness = 1
            };
            Controls.Add(_frame);
            _iconBox = new RoundedPanel
            {
                Location = new Point(16, 24),
                Size = new Size(46, 46),
                BorderRadius = 10
            };
            _icon = new PictureBox
            {
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            _iconBox.Controls.Add(_icon);
            _titleLabel = CreateLabel(new Point(78, 14),
                UiFonts.Semibold(11.5f), Palette.Text);
            _extensionLabel = CreateLabel(new Point(200, 16),
                UiFonts.Monospace(10f), Palette.TextSecondary);
            _nameLabel = CreateLabel(new Point(78, 40),
                UiFonts.Monospace(9.5f), Palette.TextSecondary);
            _nameLabel.AutoSize = false;
            _nameLabel.AutoEllipsis = true;
            _nameLabel.Size = new Size(230, 18);
            _nameLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left |
                AnchorStyles.Right;
            _statusLabel = CreateLabel(new Point(78, 62), UiFonts.Regular(9f),
                Palette.TextSecondary);
            _statusLabel.AutoSize = false;
            _statusLabel.AutoEllipsis = true;
            _statusLabel.Size = new Size(376, 20);
            _statusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left |
                AnchorStyles.Right;
            _chooseButton = new RoundedButton
            {
                Size = new Size(180, 36),
                Location = new Point(276, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Text = UiText.ChooseFile
            };
            UiStyle.ApplyOutlined(_chooseButton, IconFactory.Upload);
            _chooseButton.Click += ChooseButton_Click;
            _frame.Controls.Add(_chooseButton);
            _frame.Controls.Add(_statusLabel);
            _frame.Controls.Add(_nameLabel);
            _frame.Controls.Add(_extensionLabel);
            _frame.Controls.Add(_titleLabel);
            _frame.Controls.Add(_iconBox);
            UpdateView();
            PerformLayout();
        }

        /// <summary>
        /// Размещает элементы карточки с учетом ширины и масштаба Windows
        /// </summary>
        /// <param name="e">Аргументы изменения компоновки</param>
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);

            if (_frame == null || _iconBox == null || _icon == null
                || _chooseButton == null || _titleLabel == null
                || _extensionLabel == null || _nameLabel == null
                || _statusLabel == null)
            {
                return;
            }

            int D(int value) => LogicalToDeviceUnits(value);
            int width = _frame.ClientSize.Width;
            int textLeft = D(78);
            int iconSize = D(46);
            _iconBox.SetBounds(D(16), Math.Max(D(12),
                (_frame.ClientSize.Height - iconSize) / 2), iconSize,
                iconSize);
            _icon.SetBounds(D(8), D(8), iconSize - D(16), iconSize - D(16));
            _chooseButton.SetBounds(
                width - D(16) - D(180), D(16), D(180), D(36));
            _titleLabel.Location = new Point(textLeft, D(12));
            _extensionLabel.Location =
                new Point(_titleLabel.Right + D(12), D(14));

            _nameLabel.SetBounds(textLeft, D(38),
                Math.Max(0, _chooseButton.Left - textLeft - D(12)), D(22));
            _statusLabel.SetBounds(textLeft, D(64),
                Math.Max(0, width - textLeft - D(16)), D(24));
        }

        /// <summary>
        /// Возникает при нажатии кнопки «Выбрать файл» / «Заменить»
        /// </summary>
        public event EventHandler? ChooseRequested;

        /// <summary>
        /// Наименование файла: «Мегаточка» или «Топология сети»
        /// </summary>
        public string Title
        {
            get
            {
                return _titleLabel.Text;
            }

            set
            {
                _titleLabel.Text = value;
                PerformLayout();
            }
        }

        /// <summary>
        /// Расширение файла, например «.mptsmz»
        /// </summary>
        public string Extension
        {
            get
            {
                return _extensionLabel.Text;
            }

            set
            {
                _extensionLabel.Text = value;
            }
        }

        /// <summary>
        /// Путь к загруженному файлу; <c>null</c> , если файл не выбран
        /// </summary>
        public string? FilePath { get; private set; }

        /// <summary>
        /// Признак загруженного файла
        /// </summary>
        public bool IsLoaded => FilePath != null;

        /// <summary>
        /// Предлагаемый путь к файлу
        /// </summary>
        public string HintPath => _hintPath;

        /// <summary>
        /// Устанавливает предлагаемый путь к файлу, выводимый для
        /// незагруженного файла
        /// </summary>
        /// <param name="path">Предлагаемый путь</param>
        public void SetHint(string? path)
        {
            _hintPath = path ?? string.Empty;
            UpdateView();
        }

        /// <summary>
        /// Отмечает файл как загруженный
        /// </summary>
        /// <param name="path">Путь к файлу</param>
        public void SetLoaded(string path)
        {
            FilePath = path;
            UpdateView();
        }

        /// <summary>
        /// Создает надпись карточки
        /// </summary>
        /// <param name="location">Положение</param>
        /// <param name="font">Шрифт</param>
        /// <param name="color">Цвет текста</param>
        /// <returns>Надпись</returns>
        private static Label CreateLabel(
            Point location, Font font, Color color)
        {
            return new Label
            {
                AutoSize = true,
                Location = location,
                Font = font,
                ForeColor = color,
                BackColor = Color.Transparent
            };
        }

        /// <summary>
        /// Обновляет оформление карточки по состоянию загрузки
        /// </summary>
        private void UpdateView()
        {
            if (IsLoaded)
            {
                _frame.FillColor = Palette.AccentDark;
                _frame.BorderColor = Palette.Accent;
                _frame.BorderDashStyle = DashStyle.Solid;
                _iconBox.FillColor = Palette.Accent;
                _icon.Image = IconFactory.Create(
                    IconFactory.CheckMark, Palette.OnAccent, 64);
                _extensionLabel.ForeColor = Palette.Accent;
                _nameLabel.Text = Path.GetFileName(FilePath);
                _nameLabel.ForeColor = Palette.Text;
                _statusLabel.Text = "Загружено · " + FilePath;
                _chooseButton.Text = UiText.ReplaceFile;
            }
            else
            {
                _frame.FillColor = Palette.Surface;
                _frame.BorderColor = Palette.Border;
                _frame.BorderDashStyle = DashStyle.Dash;
                _iconBox.FillColor = Palette.SurfaceSunken;
                _icon.Image = IconFactory.Create(
                    IconFactory.Document, Palette.TextSecondary, 64);
                _extensionLabel.ForeColor = Palette.TextSecondary;
                _nameLabel.Text = UiText.NoFileSelected;
                _nameLabel.ForeColor = Palette.TextSecondary;
                _statusLabel.Text = _hintPath;
                _chooseButton.Text = UiText.ChooseFile;
            }
        }

        /// <summary>
        /// Передает запрос выбора файла окну
        /// </summary>
        /// <param name="sender">Кнопка</param>
        /// <param name="e">Аргументы события</param>
        private void ChooseButton_Click(object? sender, EventArgs e)
        {
            ChooseRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
