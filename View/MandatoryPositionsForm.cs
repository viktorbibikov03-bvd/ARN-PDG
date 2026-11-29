using System;
using System.Collections.Generic;
using System.Drawing;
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
    /// <summary>Таблица обязательных положений СКРМ без приоритетов и кнопок перемещения.</summary>
    internal sealed class MandatoryPositionsForm : BorderlessForm
    {
        private readonly MandatoryPositionService _service;
        private readonly EfficiencyDeviceResolver _resolver;
        private readonly DataGridView _grid = new DataGridView();
        private readonly TextBox _search = new TextBox();
        private readonly Label _status = new Label();
        private bool _updating;
        private bool _dirty;

        public MandatoryPositionsForm(MandatoryPositionService service, MegapointCatalog? catalog)
        {
            _service = service;
            _resolver = service.CreateResolver(catalog);
            Text = "СКРМ — обязательные положения";
            BackColor = Palette.Surface;
            ForeColor = Palette.Text;
            Font = UiFonts.Regular(10f);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(1080, 650);
            MinimumSize = new Size(900, 520);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;

            var title = new Label { Text = "Обязательные положения СКРМ", AutoSize = true,
                Font = UiFonts.Semibold(18), Location = new Point(26, 22) };
            var close = Button(string.Empty, new Size(38, 38));
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            close.Location = new Point(ClientSize.Width - 64, 20);
            UiStyle.ApplyFlat(close, IconGlyph.Close);
            close.Click += (_, _) => Close();
            var hint = new Label { Text = "Положение задаётся на все 24 часа. Команды состояния smp_smzu.csv имеют приоритет.",
                ForeColor = Palette.TextSecondary, Location = new Point(28, 67), Size = new Size(1010, 42),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _search.Location = new Point(28, 112);
            _search.Size = new Size(700, 32);
            _search.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _search.BackColor = Palette.SurfaceRaised;
            _search.ForeColor = Palette.Text;
            _search.PlaceholderText = "Поиск по номеру или наименованию";
            var add = Button("Добавить СКРМ", new Size(220, 36));
            add.Location = new Point(830, 109);
            add.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            UiStyle.ApplyOutlined(add, IconGlyph.Add);
            add.Click += (_, _) => { _search.Clear(); AddRow(new MandatoryPositionRow(DeviceType.Switched, null, MandatoryPosition.Unspecified)); _dirty = true; };

            UiStyle.ApplyGrid(_grid);
            _grid.Location = new Point(28, 163);
            _grid.Size = new Size(1024, 380);
            _grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _grid.ColumnHeadersHeight = 42;
            _grid.RowTemplate.Height = 44;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            _grid.AllowUserToOrderColumns = false;
            _grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "Type", HeaderText = "Тип СКРМ", Width = 185,
                DataSource = new[] { new KeyValuePair<DeviceType,string>(DeviceType.Controlled, "Управляемые"),
                    new KeyValuePair<DeviceType,string>(DeviceType.Switched, "Коммутируемые") },
                DisplayMember = "Value", ValueMember = "Key", ValueType = typeof(DeviceType), FlatStyle = FlatStyle.Flat });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Number", HeaderText = "Узел / реактор", Width = 140 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DeviceName", HeaderText = "Наименование", ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 220 });
            _grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "Position", HeaderText = "Обязательное положение", Width = 205,
                DataSource = new[] { new KeyValuePair<MandatoryPosition,string>(MandatoryPosition.On, "Вкл"),
                    new KeyValuePair<MandatoryPosition,string>(MandatoryPosition.Off, "Откл"),
                    new KeyValuePair<MandatoryPosition,string>(MandatoryPosition.Unspecified, "Не задано") },
                DisplayMember = "Value", ValueMember = "Key", ValueType = typeof(MandatoryPosition), FlatStyle = FlatStyle.Flat });
            _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Remove", HeaderText = "", Text = "Удалить",
                UseColumnTextForButtonValue = true, Width = 90, FlatStyle = FlatStyle.Flat });
            _status.Location = new Point(28, 555);
            _status.Size = new Size(650, 30);
            _status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            _status.ForeColor = Palette.TextSecondary;
            var cancel = Button("Отмена", new Size(140, 42));
            cancel.Location = new Point(748, 585); cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            UiStyle.ApplyOutlined(cancel, null); cancel.Click += (_, _) => Close();
            var save = Button("Сохранить", new Size(150, 42));
            save.Location = new Point(902, 585); save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            UiStyle.ApplyPrimary(save, IconGlyph.Save); save.Click += (_, _) => SaveChanges();
            Controls.AddRange(new Control[] { title, close, hint, _search, add, _grid, _status, cancel, save });
            EnableWindowDrag(title, hint);

            _updating = true;
            foreach (var row in service.GetRows()) AddRow(row);
            _updating = false;
            _dirty = false;
            _grid.CellEndEdit += (_, e) => UpdateRow(e.RowIndex);
            _grid.CurrentCellDirtyStateChanged += (_, _) =>
            { if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewComboBoxCell) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            _grid.CellValueChanged += (_, e) => { if (!_updating && e.RowIndex >= 0) UpdateRow(e.RowIndex); };
            _grid.DataError += (_, e) => { e.ThrowException = false; _status.Text = "Проверьте значение в редактируемой ячейке."; };
            _grid.CellContentClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 4)
                { _grid.Rows.RemoveAt(e.RowIndex); _dirty = true; UpdateStatus(); }
            };
            _search.TextChanged += (_, _) => FilterRows();
            FormClosing += (_, e) =>
            {
                if (!_dirty) return;
                var answer = MessageBox.Show(this, "Закрыть окно без сохранения изменений?", "Обязательные положения",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                e.Cancel = answer != DialogResult.Yes;
            };
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                if (e.Control && e.KeyCode == Keys.S) { SaveChanges(); e.SuppressKeyPress = true; }
            };
            UpdateStatus();
        }

        private static RoundedButton Button(string text, Size size) => new RoundedButton { Text = text, Size = size };
        private void AddRow(MandatoryPositionRow row)
        {
            bool wasUpdating = _updating;
            _updating = true;
            try
            {
                int index = _grid.Rows.Add(row.Type, row.Number?.ToString() ?? "", _resolver.GetName(row.ToEfficiencyRow()), row.Position, "Удалить");
                _grid.Rows[index].Tag = row;
            }
            finally { _updating = wasUpdating; }
            UpdateStatus();
        }
        private void UpdateRow(int index)
        {
            if (_updating || index < 0) return;
            _updating = true;
            try
            {
                var gridRow = _grid.Rows[index]; var row = (MandatoryPositionRow)gridRow.Tag!;
                var type = gridRow.Cells[0].Value is DeviceType value ? value : DeviceType.Switched;
                int? number = int.TryParse(gridRow.Cells[1].Value?.ToString(), out int parsed) ? parsed : (int?)null;
                if (row.Type != type || row.Number != number) row.DeviceId = null;
                row.Type = type; row.Number = number;
                row.Position = gridRow.Cells[3].Value is MandatoryPosition position ? position : MandatoryPosition.Unspecified;
                gridRow.Cells[2].Value = _resolver.GetName(row.ToEfficiencyRow());
                _dirty = true; UpdateStatus();
            }
            finally { _updating = false; }
        }
        private void FilterRows()
        {
            _grid.EndEdit(); _grid.CurrentCell = null;
            string text = _search.Text.Trim();
            foreach (DataGridViewRow row in _grid.Rows)
                row.Visible = text.Length == 0 || ((row.Cells[1].Value?.ToString() ?? "") + " " + row.Cells[2].Value)
                    .Contains(text, StringComparison.CurrentCultureIgnoreCase);
        }
        private void UpdateStatus() => _status.Text = "СКРМ в таблице: " + _grid.Rows.Count
            + ". Удаление строки снимает обязательное положение.";
        private void SaveChanges()
        {
            try
            {
                _grid.EndEdit();
                var rows = _grid.Rows.Cast<DataGridViewRow>().Select(r => (MandatoryPositionRow)r.Tag!).ToList();
                _service.Save(rows, _resolver);
                _dirty = false; DialogResult = DialogResult.OK; Close();
            }
            catch (Exception exception)
            {
                var message = exception is VrdoException error ? error.Message + Environment.NewLine + error.Details : exception.Message;
                MessageBox.Show(this, message, "Обязательные положения не сохранены", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
