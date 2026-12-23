using System;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.View.Controls;
using VrdoPdg.View.Layout;
using VrdoPdg.View.Theme;

namespace VrdoPdg.View
{
    /// <summary>
    /// Редактор основного узла выбранного контрольного пункта
    /// </summary>
    internal sealed class ControlPointNodeForm : BorderlessForm
    {
        /// <summary>
        /// Исходный контрольный пункт
        /// </summary>
        private readonly ControlPoint _point;

        /// <summary>
        /// Согласованное сохранение узла и схемы таблиц
        /// </summary>
        private readonly ControlPointNodeService _service;

        /// <summary>
        /// Каталог МТ для проверки нового узла
        /// </summary>
        private readonly MegapointCatalog? _catalog;

        /// <summary>
        /// Поле ввода нового номера узла
        /// </summary>
        private readonly TextBox _number;

        /// <summary>
        /// Признак сохранения или закрытия без правок
        /// </summary>
        private bool _confirmed;

        /// <summary>
        /// Создает форму смены узла
        /// </summary>
        /// <param name="point">КП, выбранный в таблице эффективности</param>
        /// <param name="service">Сервис изменения БД и JSON</param>
        /// <param name="catalog">Каталог открытой МТ или null</param>
        public ControlPointNodeForm(ControlPoint point,
            ControlPointNodeService service, MegapointCatalog? catalog)
        {
            _point = point;
            _service = service;
            _catalog = catalog;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(620, 292);
            BackColor = Palette.Surface;
            ForeColor = Palette.Text;
            Font = UiFonts.Regular(10.5f);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            Text = UiText.MainNodeTitle;

            var header = new Panel
            {
                Dock = DockStyle.Top, Height = 72,
                Padding = new Padding(24, 14, 16, 14)
            };
            var title = new Label
            {
                Dock = DockStyle.Fill, Text = point.Name,
                Font = UiFonts.Semibold(18), AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var close = new RoundedButton
            {
                Dock = DockStyle.Right, Width = 44,
                AccessibleName = UiText.Close
            };
            UiStyle.ApplyFlat(close, IconFactory.Close);
            close.Click += (_, _) => Close();
            header.Controls.Add(title);
            header.Controls.Add(close);
            EnableWindowDrag(header, title);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom, Height = 72,
                Padding = new Padding(24, 14, 24, 14)
            };
            var save = new RoundedButton
            {
                Dock = DockStyle.Right, Width = 170, Text = UiText.Save
            };
            UiStyle.ApplyPrimary(save, IconFactory.Save);
            save.Click += (_, _) => SaveNode();
            footer.Controls.Add(save);

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 12, 24, 0)
            };
            var row = new Panel { Dock = DockStyle.Top, Height = 84 };
            var current = CreateField("Текущий узел", true, out var old);
            current.Dock = DockStyle.Left;
            old.Text =
                point.MainNode?.Number.ToString(CultureInfo.CurrentCulture)
                    ?? "Не задан";
            var next = CreateField("Новый узел", false, out _number);
            next.Dock = DockStyle.Right;
            var arrow = new Label
            {
                Dock = DockStyle.Fill, Text = UiText.NodeArrow,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiFonts.Regular(24)
            };
            row.Controls.Add(arrow);
            row.Controls.Add(next);
            row.Controls.Add(current);
            var hint = new Label
            {
                Dock = DockStyle.Bottom, Height = 44,
                Text = UiText.MainNodeSaveHint,
                ForeColor = Palette.TextSecondary,
                Font = UiFonts.Regular(9.5f)
            };
            body.Controls.Add(row);
            body.Controls.Add(hint);
            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);
            AcceptButton = save;
            Shown += (_, _) => _number.Focus();
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    Close();
                }
            };
            FormClosing += (_, e) =>
            {
                if (_confirmed || string.IsNullOrWhiteSpace(_number.Text)
                    || (int.TryParse(_number.Text, out int value)
                        && value == _point.MainNode?.Number))
                {
                    return;
                }

                e.Cancel = !ConfirmationForm.Confirm(
                    this, "Отменить изменения?",
                    "Новый номер узла не сохранён. Закрыть окно?",
                    "Отменить", "Продолжить редактирование", true);
            };
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>
        /// Данные КП после успешного сохранения
        /// </summary>
        public ControlPoint? UpdatedPoint { get; private set; }

        /// <summary>
        /// Обновленная схема таблиц для текущего сеанса
        /// </summary>
        public HourlyLayout? UpdatedLayout { get; private set; }

        /// <summary>
        /// Создает подписанное поле номера узла
        /// </summary>
        /// <param name="caption">Подпись над полем</param>
        /// <param name="readOnly">Признак поля текущего узла</param>
        /// <param name="input">Созданное поле ввода</param>
        /// <returns>Панель поля с подписью и скругленной рамкой</returns>
        private static Panel CreateField(
            string caption, bool readOnly, out TextBox input)
        {
            var panel = new Panel { Width = 230 };
            var label = new Label
            {
                Dock = DockStyle.Top, Height = 30, Text = caption,
                ForeColor = Palette.TextSecondary
            };
            var frame = new RoundedPanel
            {
                Dock = DockStyle.Fill, BorderRadius = 8, BorderThickness = 1,
                BorderColor = Palette.Border,
                FillColor = Palette.SurfaceRaised
            };
            var edit = new TextBox
            {
                BorderStyle = BorderStyle.None, ReadOnly = readOnly,
                BackColor = Palette.SurfaceRaised, ForeColor = Palette.Text,
                Font = UiFonts.Monospace(14), MaxLength = 10,
                TabStop = !readOnly
            };
            frame.Controls.Add(edit);
            frame.Layout += (_, _) => edit.SetBounds(
                frame.LogicalToDeviceUnits(12),
                Math.Max(0, (frame.Height - edit.Height) / 2),
                Math.Max(0, frame.Width - frame.LogicalToDeviceUnits(24)),
                edit.Height);
            panel.Controls.Add(frame);
            panel.Controls.Add(label);
            input = edit;

            return panel;
        }

        /// <summary>
        /// Проверяет номер и сохраняет основной узел КП
        /// </summary>
        [SuppressMessage("Design", "CA1031",
            Justification = "Граница интерфейса сообщает об отказе " +
                "операции и восстанавливает состояние формы.")]
        private void SaveNode()
        {
            if (!int.TryParse(_number.Text, out int number) || number <= 0)
            {
                MessageBox.Show(this, "Введите целый номер узла больше нуля",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _number.Focus();
                return;
            }

            if (number == _point.MainNode?.Number)
            {
                _confirmed = true;
                Close();
                return;
            }

            try
            {
                var result = _service.Save(_point.Id, number, _catalog);
                UpdatedPoint = result.Point;
                UpdatedLayout = result.Layout;
                _confirmed = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception exception)
            {
                string details = exception is VrdoException error
                    ? error.Message + Environment.NewLine + error.Details
                    : exception.Message;
                MessageBox.Show(this, details, "Не удалось изменить узел",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// Запрещает разворачивание модальной формы без рамки
        /// </summary>
        /// <param name="m">Сообщение Windows</param>
        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == 0x00A3 &&
                m.WParam == (IntPtr)NativeMethods.HtCaption) ||
                (m.Msg == 0x0112 && (m.WParam.ToInt64() & 0xFFF0) == 0xF030))
            {
                m.Result = IntPtr.Zero;
                return;
            }

            base.WndProc(ref m);
        }
    }
}
