using System.Globalization;
using PmSchedule.Desktop.Import;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

/// <summary>
/// Настройка учебного года, семестра, опорной недели (числитель/знаменатель) и стандартных звонков.
/// </summary>
internal sealed class TermSettingsForm : Form
{
    private sealed record WeekOption(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly TextBox _yearBox = new() { Width = 220, PlaceholderText = "Например: 2026-2027" };
    private readonly NumericUpDown _semesterBox = new() { Minimum = 1, Maximum = 12, Width = 90 };
    private readonly DateTimePicker _termStartPicker = new() { Format = DateTimePickerFormat.Short, Width = 140 };
    private readonly DateTimePicker _termEndPicker = new() { Format = DateTimePickerFormat.Short, Width = 140 };
    private readonly DateTimePicker _anchorDatePicker = new() { Format = DateTimePickerFormat.Short, Width = 140 };
    private readonly ComboBox _anchorWeekBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly CheckBox _fillBellsCheck = new() { AutoSize = true, Text = "Заполнить стандартные звонки ПК БГТУ (пары 0–5, Пн–Сб)" };
    private readonly Label _infoLabel = new() { AutoSize = true, ForeColor = Color.DimGray, MaximumSize = new Size(510, 0) };

    public Dictionary<string, List<Dictionary<string, string>>> UpdatedPackage { get; private set; }
    public int AddedBellsCount { get; private set; }

    public TermSettingsForm(Dictionary<string, List<Dictionary<string, string>>> package)
    {
        UpdatedPackage = ClonePackage(package);

        Text = "Параметры семестра и расписание звонков";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AutoScaleMode = AutoScaleMode.Font;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(580, 395);
        Font = new Font("Segoe UI", 9.5F);

        _anchorWeekBox.Items.AddRange([
            new WeekOption("NUMERATOR", "Числитель"),
            new WeekOption("DENOMINATOR", "Знаменатель")
        ]);
        _anchorWeekBox.SelectedIndex = 0;

        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(16)
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddRow(string label, Control control)
        {
            var r = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 10, 6) }, 0, r);
            control.Margin = new Padding(0, 4, 0, 4);
            table.Controls.Add(control, 1, r);
        }

        AddRow("Учебный год:", _yearBox);
        AddRow("Семестр:", _semesterBox);
        AddRow("Начало семестра:", _termStartPicker);
        AddRow("Конец семестра:", _termEndPicker);
        AddRow("Опорная дата недели:", _anchorDatePicker);
        AddRow("Тип опорной недели:", _anchorWeekBox);

        var hintRow = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var parityHint = new Label
        {
            AutoSize = true,
            ForeColor = Color.DimGray,
            MaximumSize = new Size(530, 0),
            Margin = new Padding(0, 4, 0, 4),
            Text = "От опорной недели автоматически отсчитывается чередование Числителя и Знаменателя для расчёта замен."
        };
        table.Controls.Add(parityHint, 0, hintRow);
        table.SetColumnSpan(parityHint, 2);

        var bellRow = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _fillBellsCheck.Margin = new Padding(0, 8, 0, 4);
        table.Controls.Add(_fillBellsCheck, 0, bellRow);
        table.SetColumnSpan(_fillBellsCheck, 2);

        var infoRow = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _infoLabel.Margin = new Padding(0, 2, 0, 4);
        table.Controls.Add(_infoLabel, 0, infoRow);
        table.SetColumnSpan(_infoLabel, 2);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 52),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(16, 9, 16, 9),
            BackColor = UiTheme.SurfaceBg
        };
        var cancel = new Button { Text = "Отмена", Width = 100, Height = 30, Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var save = new Button { Text = "Сохранить", Width = 125, Height = 30, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(save, UiTone.Primary, bold: true);
        save.Click += (_, _) => OnSave();
        buttons.Controls.AddRange([save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        Controls.Add(table);
        Controls.Add(buttons);

        LoadCurrentValues();
    }

    private void LoadCurrentValues()
    {
        var manifest = UpdatedPackage["Manifest"].FirstOrDefault();
        var today = DateTime.Today;
        var defaultYear = today.Month >= 8 ? $"{today.Year}-{today.Year + 1}" : $"{today.Year - 1}-{today.Year}";
        var defaultSemester = today.Month >= 8 || today.Month == 1 ? 1 : 2;
        var defaultStart = defaultSemester == 1
            ? new DateTime(today.Month >= 8 ? today.Year : today.Year - 1, 9, 1)
            : new DateTime(today.Year, 1, 12);
        var defaultEnd = defaultSemester == 1
            ? new DateTime(defaultStart.Year, 12, 31)
            : new DateTime(defaultStart.Year, 6, 30);

        _yearBox.Text = string.IsNullOrWhiteSpace(V(manifest, "AcademicYear")) ? defaultYear : V(manifest, "AcademicYear");
        _semesterBox.Value = int.TryParse(V(manifest, "Semester"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sem) && sem is >= 1 and <= 12
            ? sem
            : defaultSemester;

        _termStartPicker.Value = DateTime.TryParseExact(V(manifest, "TermStartDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ts)
            ? ts
            : defaultStart;
        _termEndPicker.Value = DateTime.TryParseExact(V(manifest, "TermEndDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var te)
            ? te
            : defaultEnd;
        _anchorDatePicker.Value = DateTime.TryParseExact(V(manifest, "WeekAnchorDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ad)
            ? ad
            : _termStartPicker.Value;

        var anchorWeek = V(manifest, "AnchorWeekType");
        _anchorWeekBox.SelectedIndex = anchorWeek == "DENOMINATOR" ? 1 : 0;

        var existingBells = UpdatedPackage["BellSchedule"].Count;
        _fillBellsCheck.Checked = existingBells == 0;
        _infoLabel.Text = existingBells == 0
            ? "Расписание звонков пока пусто — отметьте пункт выше для автозаполнения."
            : $"Сейчас в пакете заполнено слотов звонков: {existingBells} (из 36 стандартных).";
    }

    private void OnSave()
    {
        var year = _yearBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(year))
        {
            MessageBox.Show(this, "Укажите учебный год (например, 2026-2027).", "Параметры семестра", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_termStartPicker.Value.Date > _termEndPicker.Value.Date)
        {
            MessageBox.Show(this, "Дата начала семестра не может быть позже даты окончания.", "Параметры семестра", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (UpdatedPackage["Manifest"].Count == 0)
        {
            UpdatedPackage["Manifest"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["SchemaVersion"] = Data.PackageSchema.Version,
                ["DatasetId"] = Guid.NewGuid().ToString("D"),
                ["PublishedAt"] = ""
            });
        }

        var manifest = UpdatedPackage["Manifest"][0];
        if (string.IsNullOrWhiteSpace(manifest.GetValueOrDefault("SchemaVersion")))
        {
            manifest["SchemaVersion"] = Data.PackageSchema.Version;
        }

        if (string.IsNullOrWhiteSpace(manifest.GetValueOrDefault("DatasetId")))
        {
            manifest["DatasetId"] = Guid.NewGuid().ToString("D");
        }

        manifest["AcademicYear"] = year;
        manifest["Semester"] = ((int)_semesterBox.Value).ToString(CultureInfo.InvariantCulture);
        manifest["TermStartDate"] = _termStartPicker.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        manifest["TermEndDate"] = _termEndPicker.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        manifest["WeekAnchorDate"] = _anchorDatePicker.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        manifest["AnchorWeekType"] = (_anchorWeekBox.SelectedItem as WeekOption)?.Id ?? "NUMERATOR";

        AddedBellsCount = _fillBellsCheck.Checked ? LegacyScheduleImporter.EnsureDefaultBellSchedule(UpdatedPackage) : 0;

        DialogResult = DialogResult.OK;
        Close();
    }

    private static string V(Dictionary<string, string>? row, string key) =>
        row is not null && row.TryGetValue(key, out var val) ? val.Trim() : "";

    private static Dictionary<string, List<Dictionary<string, string>>> ClonePackage(
        Dictionary<string, List<Dictionary<string, string>>> source) =>
        source.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(),
            StringComparer.Ordinal);
}
