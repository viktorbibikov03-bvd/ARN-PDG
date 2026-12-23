using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.View.Controls;
using VrdoPdg.View.Theme;

namespace VrdoPdg.View
{
    /// <summary>
    /// Таблица обязательных состояний СКРМ без приоритетов и кнопок
    /// перемещения
    /// </summary>
    internal sealed class MandatoryPositionsForm : BorderlessForm
    {
        /// <summary>
        /// Индекс столбца типа СКРМ
        /// </summary>
        private const int TypeColumn = 0;

        /// <summary>
        /// Индекс столбца номера узла или реактора
        /// </summary>
        private const int NumberColumn = 1;

        /// <summary>
        /// Индекс столбца наименования объекта
        /// </summary>
        private const int NameColumn = 2;

        /// <summary>
        /// Индекс столбца обязательного состояния
        /// </summary>
        private const int PositionColumn = 3;

        /// <summary>
        /// Индекс ячейки снятия обязательного состояния
        /// </summary>
        private const int RemoveColumn = 4;

        /// <summary>
        /// Сообщение Windows о двойном щелчке в неклиентской области
        /// </summary>
        private const int WmNcLButtonDoubleClick = 0x00A3;

        /// <summary>
        /// Сообщение Windows о выполнении системной команды окна
        /// </summary>
        private const int WmSysCommand = 0x0112;

        /// <summary>
        /// Код системной команды разворачивания окна
        /// </summary>
        private const int ScMaximize = 0xF030;

        /// <summary>
        /// Сервис проверки и сохранения обязательных состояний в БД
        /// </summary>
        private readonly MandatoryPositionService _service;

        /// <summary>
        /// Сопоставление введенных номеров с объектами БД и загруженной МТ
        /// </summary>
        private readonly EfficiencyDeviceResolver _resolver;

        /// <summary>
        /// Таблица редактируемых обязательных состояний СКРМ
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly DataGridView _grid = new();

        /// <summary>
        /// Поле фильтрации строк по номеру и наименованию
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly SearchBox _search = new();

        /// <summary>
        /// Строка состояния редактора и сообщений о неверном вводе
        /// </summary>
        [SuppressMessage("Usage", "CA2213",
            Justification = "Дочерний элемент освобождается родительским " +
                "Control.Dispose через Controls.")]
        private readonly Label _status = new();

        /// <summary>
        /// Признак программного обновления ячеек без обработки событий ввода
        /// </summary>
        private bool _updating;

        /// <summary>
        /// Признак успешного сохранения или подтвержденного отказа от правок
        /// </summary>
        private bool _isCloseConfirmed;

        /// <summary>
        /// Копия исходных значений для выявления несохраненных изменений
        /// </summary>
        private readonly
            List<(DeviceType Type, string Number, MandatoryPosition Position)>
            _originalRows;

        /// <summary>
        /// Создает редактор обязательных состояний в оформлении таблицы
        /// эффективности
        /// </summary>
        /// <param name="service">Сервис обязательных состояний СКРМ</param>
        /// <param name="catalog">Каталог открытой МТ или
        /// null для работы только по БД</param>
        public MandatoryPositionsForm(
            MandatoryPositionService service, MegapointCatalog? catalog)
        {
            _service = service
                ?? throw new ArgumentNullException(nameof(service));
            _resolver = service.CreateResolver(catalog);
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = UiText.MandatoryStatesWindowTitle;
            BackColor = Palette.Surface;
            ForeColor = Palette.Text;
            Font = UiFonts.Regular(10f);
            ClientSize = new Size(1120, 660);
            MinimumSize = new Size(940, 520);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            Padding = new Padding(1);
            var header = CreateHeader();
            var headerLine = CreateSeparator(DockStyle.Top);
            var footer = CreateFooter();
            var footerLine = CreateSeparator(DockStyle.Bottom);
            var body = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 12, 24, 0)
            };
            body.SuspendLayout();
            ConfigureGrid();
            var toolbar = CreateToolbar();
            _status.Dock = DockStyle.Bottom;
            _status.Height = 36;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.AutoEllipsis = true;
            _status.Font = UiFonts.Regular(9.5f);
            _status.ForeColor = Palette.TextSecondary;
            body.Controls.Add(_grid);
            body.Controls.Add(_status);
            body.Controls.Add(toolbar);
            body.ResumeLayout(false);
            Controls.Add(body);
            Controls.Add(footerLine);
            Controls.Add(footer);
            Controls.Add(headerLine);
            Controls.Add(header);
            _updating = true;

            foreach (var row in service.GetRows())
            {
                AddRow(row);
            }

            _updating = false;
            _originalRows = CaptureRows();
            _grid.CellEndEdit += (_, e) => UpdateRow(e.RowIndex);
            _grid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (_grid.IsCurrentCellDirty &&
                    _grid.CurrentCell is DataGridViewComboBoxCell)
                {
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
                }
            };
            _grid.CellValueChanged += (_, e) =>
            {
                if (!_updating && e.RowIndex >= 0)
                {
                    UpdateRow(e.RowIndex);
                }
            };
            _grid.DataError += (_, e) =>
            {
                e.ThrowException = false;
                _status.Text = "Проверьте значение в редактируемой ячейке.";
            };
            _grid.CellClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == RemoveColumn)
                {
                    RemoveRow(e.RowIndex);
                }
            };
            _grid.KeyDown += (_, e) =>
            {
                if (_grid.CurrentCell?.ColumnIndex == RemoveColumn
                    && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
                {
                    RemoveRow(_grid.CurrentCell.RowIndex);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            _grid.CellMouseEnter += (_, e) => _grid.Cursor =
                e.RowIndex >= 0 && e.ColumnIndex == RemoveColumn
                ? Cursors.Hand
                : Cursors.Default;
            _grid.CellMouseLeave += (_, _) => _grid.Cursor = Cursors.Default;
            _grid.CellPainting += Grid_CellPainting;
            _grid.EditingControlShowing += (_, e) =>
            {
                e.Control.BackColor = Palette.SurfaceRaised;
                e.Control.ForeColor = Palette.Text;

                if (e.Control is ComboBox combo)
                {
                    combo.Font = UiFonts.Regular(10f);
                    combo.DropDownWidth = Math.Max(combo.Width,
                        LogicalToDeviceUnits(200));
                }
            };
            _search.TextChanged += (_, _) => FilterRows();
            FormClosing += (_, e) =>
            {
                if (_isCloseConfirmed)
                {
                    return;
                }

                _grid.EndEdit();

                if (!ConfirmDiscard())
                {
                    e.Cancel = true;
                }
                else
                {
                    _isCloseConfirmed = true;
                }
            };
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Close();
                }

                if (e.Control && e.KeyCode == Keys.S)
                {
                    SaveChanges();
                    e.SuppressKeyPress = true;
                }
            };
            UpdateStatus();
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>
        /// Создает шапку редактора с заголовком, пояснением и кнопкой
        /// закрытия
        /// </summary>
        /// <returns>Панель шапки с фиксированной логической высотой</returns>
        private Panel CreateHeader()
        {
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 74,
                Padding = new Padding(20, 14, 16, 14)
            };
            header.SuspendLayout();
            var iconBox = new RoundedPanel
            {
                Dock = DockStyle.Left,
                Width = 46,
                FillColor = Palette.PurpleDark,
                BorderRadius = 10
            };
            var icon = new PictureBox
            {
                Dock = DockStyle.Fill,
                Image = IconFactory.Create(
                    IconFactory.List, Palette.Purple, 32),
                SizeMode = PictureBoxSizeMode.CenterImage,
                BackColor = Color.Transparent,
                TabStop = false
            };
            iconBox.Controls.Add(icon);
            var titles = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 0, 12, 0)
            };
            titles.SuspendLayout();
            var title = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Text = UiText.MandatoryStatesTitle,
                Font = UiFonts.Semibold(15),
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var hint = new Label
            {
                Dock = DockStyle.Fill,
                Text = UiText.MandatoryStatesHint,
                Font = UiFonts.Regular(9.5f),
                ForeColor = Palette.TextSecondary,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            titles.Controls.Add(hint);
            titles.Controls.Add(title);
            titles.ResumeLayout(false);
            var close = new RoundedButton
            {
                Dock = DockStyle.Right,
                Size = new Size(46, 46),
                AutoSize = false,
                AccessibleName = UiText.Close
            };
            UiStyle.ApplyFlat(close, IconFactory.Close);
            close.Click += (_, _) => Close();
            header.Controls.Add(titles);
            header.Controls.Add(close);
            header.Controls.Add(iconBox);
            header.ResumeLayout(false);
            EnableWindowDrag(header, iconBox, icon, titles, title, hint);

            return header;
        }

        /// <summary>
        /// Создает строку поиска и кнопку добавления СКРМ
        /// </summary>
        /// <returns>Панель поиска и добавления строк</returns>
        private Panel CreateToolbar()
        {
            var toolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 60,
                Padding = new Padding(0, 0, 0, 14)
            };
            toolbar.SuspendLayout();
            _search.Dock = DockStyle.Fill;
            _search.AutoSize = false;
            _search.Height = 46;
            _search.BorderRadius = 8;
            _search.FillColor = Palette.Surface;
            _search.BorderColor = Palette.Border;
            _search.ForeColor = Palette.Text;
            _search.Font = UiFonts.Regular(10.5f);
            _search.PlaceholderText = "Поиск по номеру или наименованию...";
            _search.Image = IconFactory.Create(
                IconFactory.Search, Palette.TextSecondary, 32);
            _search.FocusedBorderColor = Palette.Accent;
            _search.HoverBorderColor = Palette.TextMuted;
            var add = CreateButton("Добавить СКРМ", 200, 46);
            UiStyle.ApplyOutlined(add, IconFactory.Add);
            add.Click += (_, _) =>
            {
                _grid.EndEdit();
                _search.Text = string.Empty;
                AddRow(new MandatoryPositionRow(DeviceType.Switched, null,
                    MandatoryPosition.Unspecified));
                var added = _grid.Rows[^1];
                _grid.CurrentCell = added.Cells[NumberColumn];
                _grid.BeginEdit(true);
            };
            var spacer = new Panel
            {
                Dock = DockStyle.Right,
                Width = 16
            };
            toolbar.Controls.Add(_search);
            toolbar.Controls.Add(spacer);
            toolbar.Controls.Add(add);
            toolbar.ResumeLayout(false);

            return toolbar;
        }

        /// <summary>
        /// Создает нижнюю панель отмены и сохранения правок
        /// </summary>
        /// <returns>Панель команд завершения редактирования</returns>
        private Panel CreateFooter()
        {
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 72,
                Padding = new Padding(20, 14, 20, 14)
            };
            footer.SuspendLayout();
            var cancel = CreateButton("Отмена", 130, 44);
            UiStyle.ApplyOutlined(cancel, null);
            cancel.Click += (_, _) => Close();
            var save = CreateButton(UiText.Save, 170, 44);
            UiStyle.ApplyPrimary(save, IconFactory.Save);
            save.Click += (_, _) => SaveChanges();
            var spacer = new Panel
            {
                Dock = DockStyle.Right,
                Width = 12
            };
            footer.Controls.Add(cancel);
            footer.Controls.Add(spacer);
            footer.Controls.Add(save);
            footer.ResumeLayout(false);

            return footer;
        }

        /// <summary>
        /// Создает кнопку заданного логического размера без AutoSize
        /// </summary>
        /// <param name="text">Текст, отображаемый в элементе управления</param>
        /// <param name="width">Ширина в логических пикселях при DPI 96</param>
        /// <param name="height">Высота в логических пикселях при DPI 96</param>
        /// <returns>Кнопка с фиксированными шириной и высотой</returns>
        private static RoundedButton CreateButton(
            string text, int width, int height) => new()
            {
                Text = text,
                AutoSize = false,
                Dock = DockStyle.Right,
                Size = new Size(width, height),
                MinimumSize = Size.Empty,
                Padding = Padding.Empty
            };

        /// <summary>
        /// Создает горизонтальный разделитель у заданного края окна
        /// </summary>
        /// <param name="dock"> Край окна, к которому
        /// прикрепляется разделитель</param>
        /// <returns>Панель-разделитель высотой один логический пиксель</returns>
        private static Panel CreateSeparator(DockStyle dock) => new()
        {
            Dock = dock,
            Height = 1,
            BackColor = Palette.Border
        };

        /// <summary>
        /// Настраивает столбцы, редактирование и оформление таблицы СКРМ
        /// </summary>
        private void ConfigureGrid()
        {
            UiStyle.ApplyGrid(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.ColumnHeadersHeight = 44;
            _grid.RowTemplate.Height = 58;
            _grid.CellBorderStyle = DataGridViewCellBorderStyle.None;
            _grid.ColumnHeadersDefaultCellStyle.WrapMode =
                DataGridViewTriState.False;
            _grid.DefaultCellStyle.SelectionBackColor = Palette.Background;
            _grid.DefaultCellStyle.SelectionForeColor = Palette.Text;
            _grid.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            _grid.AllowUserToOrderColumns = false;
            _grid.ShowCellToolTips = true;
            _grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Type",
                HeaderText = UiText.DeviceTypeHeader,
                Width = 200,
                DataSource = new[]
                {
                    new KeyValuePair<DeviceType, string>(
                        DeviceType.Controlled, "Управляемые"),
                    new KeyValuePair<DeviceType, string>(
                        DeviceType.Switched, "Коммутируемые")
                },
                DisplayMember = "Value",
                ValueMember = "Key",
                ValueType = typeof(DeviceType),
                DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing,
                FlatStyle = FlatStyle.Flat
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Number",
                HeaderText = UiText.NodeReactorHeader,
                Width = 160,
                MaxInputLength = 9,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Font = UiFonts.Monospace(11f),
                    Padding = new Padding(8, 0, 8, 0)
                }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "DeviceName",
                HeaderText = UiText.DeviceNameHeader,
                ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                MinimumWidth = 220
            });
            _grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Position",
                HeaderText = UiText.MandatoryStateHeader,
                Width = 240,
                DataSource = new[]
                {
                    new KeyValuePair<MandatoryPosition, string>(
                        MandatoryPosition.On, "Вкл"),
                    new KeyValuePair<MandatoryPosition, string>(
                        MandatoryPosition.Off, "Откл"),
                    new KeyValuePair<MandatoryPosition, string>(
                        MandatoryPosition.Unspecified, "Не задано")
                },
                DisplayMember = "Value",
                ValueMember = "Key",
                ValueType = typeof(MandatoryPosition),
                DisplayStyle = DataGridViewComboBoxDisplayStyle.Nothing,
                FlatStyle = FlatStyle.Flat
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Remove",
                HeaderText = "",
                ReadOnly = true,
                Width = 44,
                ToolTipText = UiText.RemoveMandatoryState,
                Resizable = DataGridViewTriState.False
            });

            foreach (DataGridViewColumn column in _grid.Columns)
            {
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            }
        }

        /// <summary>
        /// Рисует цветные метки типов и красную кнопку снятия состояния
        /// </summary>
        /// <param name="sender">Элемент управления, вызвавший событие</param>
        /// <param name="e">Данные события интерфейса</param>
        [SuppressMessage("Usage", "CA2000",
            Justification = "Изображение принадлежит общему кэшу " +
                "IconFactory и повторно используется при " +
                "рисовании.")]
        private void Grid_CellPainting(
            object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.Graphics == null || e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            if (_grid.IsCurrentCellInEditMode &&
                _grid.CurrentCell?.RowIndex == e.RowIndex &&
                _grid.CurrentCell.ColumnIndex == e.ColumnIndex)
            {
                return;
            }

            if (_grid.Rows[e.RowIndex].Tag is not MandatoryPositionRow row)
            {
                return;
            }

            e.PaintBackground(e.CellBounds, true);
            var bounds = e.CellBounds;
            using (var pen = new Pen(Palette.Border))
            {
                e.Graphics.DrawLine(pen, bounds.Left, bounds.Bottom - 1,
                    bounds.Right, bounds.Bottom - 1);
            }

            if (e.ColumnIndex == TypeColumn)
            {
                bool controlled = row.Type == DeviceType.Controlled;
                DrawBadge(e.Graphics, bounds,
                    controlled
                        ? "Управляемые"
                        : "Коммутируемые",
                    controlled
                        ? Palette.Accent
                        : Palette.Purple,
                    controlled
                        ? Palette.AccentDark
                        : Palette.PurpleDark);
            }
            else if (e.ColumnIndex == RemoveColumn)
            {
                int size = LogicalToDeviceUnits(24);
                var image = IconFactory.Create(
                    IconFactory.Delete, Palette.Danger, size);

                if (image != null)
                {
                    e.Graphics.DrawImage(image,
                        new Rectangle(bounds.Left + (bounds.Width - size) / 2,
                        bounds.Top + (bounds.Height - size) / 2, size, size));
                }
                else
                {
                    TextRenderer.DrawText(e.Graphics, "×", UiFonts.Bold(12f),
                        bounds, Palette.Danger,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.
                            VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
            else
            {
                e.PaintContent(bounds);
            }

            e.Handled = true;
        }

        /// <summary>
        /// Рисует скругленную метку типа СКРМ внутри ячейки
        /// </summary>
        /// <param name="graphics">Поверхность рисования ячейки</param>
        /// <param name="bounds">Границы области рисования в пикселях</param>
        /// <param name="text">Текст, отображаемый в элементе управления</param>
        /// <param name="foreground">Цвет текста метки</param>
        /// <param name="background">Цвет заливки метки</param>
        private void DrawBadge(Graphics graphics, Rectangle bounds,
            string text, Color foreground, Color background)
        {
            int inset = LogicalToDeviceUnits(6);
            int height = Math.Min(LogicalToDeviceUnits(30),
                bounds.Height - inset);
            int width = Math.Min(TextRenderer.MeasureText(graphics, text,
                UiFonts.Semibold(10f)).Width + LogicalToDeviceUnits(22),
                bounds.Width - inset * 2);

            if (height <= 0 || width <= 0)
            {
                return;
            }

            var badge = new Rectangle(bounds.Left + inset,
                bounds.Top + (bounds.Height - height) / 2, width, height);

            UiDrawing.FillRoundedRectangle(
                graphics, background, badge, height / 2);

            TextRenderer.DrawText(graphics, text, UiFonts.Semibold(10f),
                badge, foreground, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix);
        }

        /// <summary>
        /// Двойной щелчок не должен разворачивать модальный редактор без
        /// системной рамки
        /// </summary>
        /// <param name="m">Сообщение Windows, поступившее окну</param>
        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == WmNcLButtonDoubleClick &&
                m.WParam == (IntPtr)NativeMethods.HtCaption) ||
                (m.Msg == WmSysCommand && (m.WParam.ToInt64() &
                0xFFF0) == ScMaximize))
            {
                m.Result = IntPtr.Zero;
                return;
            }

            base.WndProc(ref m);
        }

        /// <summary>
        /// Задает ширину столбцов из логических размеров с учетом текущего
        /// DPI
        /// </summary>
        private void ApplyGridDpi()
        {
            if (_grid.Columns.Count <= RemoveColumn)
            {
                return;
            }

            _grid.SuspendLayout();

            try
            {
                _grid.Columns[TypeColumn].Width = LogicalToDeviceUnits(200);
                _grid.Columns[NumberColumn].Width = LogicalToDeviceUnits(160);
                _grid.Columns[PositionColumn].Width =
                    LogicalToDeviceUnits(240);
                _grid.Columns[RemoveColumn].Width = LogicalToDeviceUnits(44);
                _grid.Columns[NameColumn].MinimumWidth =
                    LogicalToDeviceUnits(220);
            }
            finally
            {
                _grid.ResumeLayout(true);
            }
        }

        /// <summary>
        /// Сохраняет читаемость заголовков при переносе окна на монитор с
        /// другим DPI
        /// </summary>
        /// <param name="e">Данные события интерфейса</param>
        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            ApplyGridDpi();
        }

        /// <summary>
        /// Учитывает рабочую область монитора при открытии с высоким
        /// масштабом Windows
        /// </summary>
        /// <param name="e">Данные события интерфейса</param>
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyGridDpi();
            var area = Screen.FromControl(Owner ?? this).WorkingArea;
            int gap = LogicalToDeviceUnits(12);
            int width = Math.Min(Width, Math.Max(1, area.Width - gap * 2));
            int height = Math.Min(Height, Math.Max(1, area.Height - gap * 2));

            if (width == Width && height == Height)
            {
                return;
            }

            MinimumSize = new Size(Math.Min(MinimumSize.Width, width),
                Math.Min(MinimumSize.Height, height));
            Size = new Size(width, height);
            var center = Owner?.Bounds ?? area;
            Location = new Point(Math.Clamp(center.Left +
                (center.Width - Width) / 2, area.Left, area.Right - Width),
                Math.Clamp(center.Top + (center.Height - Height) / 2,
                area.Top, area.Bottom - Height));
        }

        /// <summary>
        /// Добавляет строку без запуска обработчиков пользовательского ввода
        /// </summary>
        /// <param name="row">Редактируемое состояние добавляемого СКРМ</param>
        private void AddRow(MandatoryPositionRow row)
        {
            bool wasUpdating = _updating;
            _updating = true;

            try
            {
                int index = _grid.Rows.Add(row.Type, row.Number?.ToString(
                    CultureInfo.CurrentCulture)
                        ?? "", _resolver.GetName(row.ToEfficiencyRow()),
                    row.Position, "");
                _grid.Rows[index].Tag = row;
            }
            finally
            {
                _updating = wasUpdating;
            }

            UpdateStatus();
        }

        /// <summary>
        /// Удаляет строку редактора, снимая требование после сохранения
        /// </summary>
        /// <param name="index">Индекс строки редактора, начиная с нуля</param>
        private void RemoveRow(int index)
        {
            _grid.EndEdit();
            _grid.Rows.RemoveAt(index);
            UpdateStatus();
        }

        /// <summary>
        /// Переносит введенные значения ячеек в модель строки и обновляет имя
        /// объекта
        /// </summary>
        /// <param name="index">Индекс строки редактора, начиная с нуля</param>
        private void UpdateRow(int index)
        {
            if (_updating || index < 0 || _grid.Rows[index].Tag is not
                MandatoryPositionRow row)
            {
                return;
            }

            _updating = true;
            try
            {
                var gridRow = _grid.Rows[index];
                var type = gridRow.Cells[TypeColumn].Value is DeviceType value
                    ? value
                    : row.Type;

                int? number = int.TryParse(gridRow.Cells[NumberColumn].
                    Value?.ToString(), out int parsed)
                        ? parsed
                        : (int?)null;

                if (row.Type != type || row.Number != number)
                {
                    row.DeviceId = null;
                }

                row.Type = type;
                row.Number = number;
                row.Position = gridRow.Cells[PositionColumn].Value is
                    MandatoryPosition position
                        ? position
                        : row.Position;

                gridRow.Cells[NameColumn].Value =
                    _resolver.GetName(row.ToEfficiencyRow());
                _grid.InvalidateRow(index);
                UpdateStatus();
            }
            finally
            {
                _updating = false;
            }
        }

        /// <summary>
        /// Показывает строки, номер или наименование которых соответствует
        /// поиску
        /// </summary>
        private void FilterRows()
        {
            _grid.EndEdit();
            _grid.CurrentCell = null;
            string text = _search.Text.Trim();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                row.Visible = text.Length == 0 ||
                    ((row.Cells[NumberColumn].Value?.ToString() ?? "") +
                    " " + row.Cells[NameColumn].Value).Contains(text,
                        StringComparison.CurrentCultureIgnoreCase);
            }
        }

        /// <summary>
        /// Считывает только редактируемые значения; поиск, названия и фокус
        /// не являются изменениями
        /// </summary>
        /// <returns>Копия типов, нормализованных номеров и состояний
        /// видимых и скрытых строк</returns>
        private
            List<(DeviceType Type, string Number, MandatoryPosition Position)>
            CaptureRows()
        {
            var result = new List<(DeviceType Type, string Number,
                MandatoryPosition Position)>();

            foreach (DataGridViewRow gridRow in _grid.Rows)
            {
                if (gridRow.Tag is not MandatoryPositionRow row)
                {
                    continue;
                }

                var type = gridRow.Cells[TypeColumn].Value is DeviceType value
                    ? value
                    : row.Type;

                var position = gridRow.Cells[PositionColumn].Value is
                    MandatoryPosition selected
                        ? selected
                        : row.Position;

                string number = gridRow.Cells[NumberColumn].Value?.
                    ToString()?.Trim() ?? string.Empty;

                if (int.TryParse(number, out int parsed))
                {
                    number = parsed.ToString(CultureInfo.CurrentCulture);
                }

                result.Add((type, number, position));
            }

            return result;
        }

        /// <summary>
        /// Сравнивает состав и значения строк независимо от порядка и событий
        /// привязки данных
        /// </summary>
        private int UnsavedChangeCount
        {
            get
            {
                var remaining = new List<(DeviceType Type, string Number,
                    MandatoryPosition Position)>(_originalRows);
                int changedOrAdded = 0;

                foreach (var row in CaptureRows())
                {
                    if (!remaining.Remove(row))
                    {
                        changedOrAdded++;
                    }
                }

                return Math.Max(changedOrAdded, remaining.Count);
            }
        }

        /// <summary>
        /// Запрашивает отказ от правок только при отличии от исходной
        /// таблицы
        /// </summary>
        /// <returns>True, если отличий нет или пользователь
        /// подтвердил их отмену</returns>
        private bool ConfirmDiscard()
        {
            int count = UnsavedChangeCount;

            if (count == 0)
            {
                return true;
            }

            string changes = TextFormat.Plural(count,
                "несохраненное изменение", "несохраненных изменения",
                "несохраненных изменений");
            return ConfirmationForm.Confirm(this, "Отменить изменения?",
                "В таблице обязательных состояний СКРМ есть " + changes
                + ". Если закрыть окно, они будут потеряны.", "Отменить",
                "Продолжить редактирование", true);
        }

        /// <summary>
        /// Обновляет количество СКРМ и пояснение действия кнопки удаления
        /// </summary>
        private void UpdateStatus() => _status.Text =
            "СКРМ в таблице: " + _grid.Rows.Count +
            ". Удаление строки снимает обязательное состояние.";

        /// <summary>
        /// Проверяет и сохраняет состояния, затем закрывает редактор без
        /// нового вопроса
        /// </summary>
        [SuppressMessage("Design", "CA1031",
            Justification = "Граница интерфейса сообщает об отказе " +
                "операции и восстанавливает состояние формы.")]
        private void SaveChanges()
        {
            try
            {
                _grid.EndEdit();
                var rows = _grid.Rows.Cast<DataGridViewRow>().Select(r =>
                    (MandatoryPositionRow)r.Tag!).ToList();

                _service.Save(rows, _resolver);
                _isCloseConfirmed = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception exception)
            {
                var message = exception is VrdoException error
                    ? error.Message + Environment.NewLine + error.Details
                    : exception.Message;
                MessageBox.Show(this, message,
                    "Обязательные состояния не сохранены",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
