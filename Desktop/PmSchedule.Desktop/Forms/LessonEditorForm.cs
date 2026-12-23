using System.Globalization;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

/// <summary>
/// Диалог добавления или редактирования занятия в основном расписании.
/// </summary>
internal sealed class LessonEditorForm : Form
{
    private sealed record Item(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly Dictionary<string, List<Dictionary<string, string>>> _package;
    private readonly string? _editingScheduleId;
    private bool _initializing = true;
    private bool _suppressCheckGuard;

    private readonly ComboBox _dayBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _weekBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _pairBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly TextBox _startBox = new() { Width = 78, ReadOnly = true };
    private readonly TextBox _endBox = new() { Width = 78, ReadOnly = true };
    private readonly ComboBox _groupBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _subgroupBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _subjectBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _lessonTypeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly CheckBox _streamCheck = new() { Text = "Потоковое занятие (без закрепления аудитории)", AutoSize = true };
    private readonly Label _streamIdLabel = new() { Text = "Код потока:", AutoSize = true, Margin = new Padding(0, 6, 8, 6), Visible = false };
    private readonly TextBox _streamIdBox = new() { Dock = DockStyle.Top, Visible = false };
    private readonly TextBox _commentBox = new() { Dock = DockStyle.Top, PlaceholderText = "Необязательное примечание..." };
    private readonly CheckedListBox _teachersList = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly CheckedListBox _roomsList = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly Label _validationLabel = new()
    {
        AutoSize = false,
        Height = 44,
        Dock = DockStyle.Bottom,
        Padding = new Padding(12, 4, 12, 4),
        TextAlign = ContentAlignment.MiddleLeft
    };

    public Dictionary<string, List<Dictionary<string, string>>> UpdatedPackage { get; private set; }

    public LessonEditorForm(
        Dictionary<string, List<Dictionary<string, string>>> package,
        string? scheduleId = null,
        string? presetDay = null,
        string? presetPair = null,
        string? presetGroupId = null)
    {
        _package = ClonePackage(package);
        UpdatedPackage = _package;
        _editingScheduleId = string.IsNullOrWhiteSpace(scheduleId) ? null : scheduleId;

        Text = _editingScheduleId is null ? "Добавить занятие" : "Редактировать занятие";
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(680, 560);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(800, 630);
        Font = new Font("Segoe UI", 9.5F);
        BackColor = UiTheme.SurfaceBg;

        BuildLayout();
        PopulateLookups();

        if (_editingScheduleId is not null)
        {
            LoadExisting(_editingScheduleId);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(presetDay))
            {
                SelectById(_dayBox, presetDay);
            }

            if (!string.IsNullOrWhiteSpace(presetPair))
            {
                SelectById(_pairBox, presetPair);
            }

            if (!string.IsNullOrWhiteSpace(presetGroupId))
            {
                SelectById(_groupBox, presetGroupId);
            }

            UpdateBellTimes();
            RefreshSlotAnnotations();
        }

        _initializing = false;
        UpdateValidationBanner();
    }

    private void BuildLayout()
    {
        var slotBox = new GroupBox
        {
            Text = "Время, группа и предмет",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10, 6, 10, 8),
            BackColor = UiTheme.CardBg
        };
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddRow(string label, Control control)
        {
            var r = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 8, 4) }, 0, r);
            control.Margin = new Padding(0, 2, 0, 2);
            grid.Controls.Add(control, 1, r);
        }

        var timePanel = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
        timePanel.Controls.AddRange(
        [
            _pairBox,
            new Label { Text = "Начало:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) },
            _startBox,
            new Label { Text = "Конец:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) },
            _endBox
        ]);

        AddRow("День недели:", _dayBox);
        AddRow("Чётность недели:", _weekBox);
        AddRow("Пара и время:", timePanel);
        AddRow("Учебная группа:", _groupBox);
        AddRow("Подгруппа:", _subgroupBox);
        AddRow("Дисциплина:", _subjectBox);
        AddRow("Тип занятия:", _lessonTypeBox);
        AddRow("Формат:", _streamCheck);

        var streamRow = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(_streamIdLabel, 0, streamRow);
        _streamIdBox.Margin = new Padding(0, 2, 0, 2);
        grid.Controls.Add(_streamIdBox, 1, streamRow);

        AddRow("Примечание:", _commentBox);
        slotBox.Controls.Add(grid);

        var resBox = new GroupBox
        {
            Text = "Преподаватели и аудитории (свободность в выбранный слот)",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 6, 10, 8),
            BackColor = UiTheme.CardBg
        };
        var listsPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2
        };
        listsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        listsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        listsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        listsPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        listsPanel.Controls.Add(new Label { Text = "Преподаватели (макс. 2 — подгруппы):", AutoSize = true, Margin = new Padding(0, 0, 8, 4) }, 0, 0);
        listsPanel.Controls.Add(new Label { Text = "Аудитории (макс. 2 — подгруппы):", AutoSize = true, Margin = new Padding(8, 0, 0, 4) }, 1, 0);
        _teachersList.Margin = new Padding(0, 0, 8, 0);
        _roomsList.Margin = new Padding(8, 0, 0, 0);
        listsPanel.Controls.Add(_teachersList, 0, 1);
        listsPanel.Controls.Add(_roomsList, 1, 1);
        resBox.Controls.Add(listsPanel);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 6) };
        body.Controls.Add(resBox);
        body.Controls.Add(slotBox);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 52),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(12, 9, 12, 9),
            BackColor = UiTheme.SurfaceBg
        };
        var cancel = new Button { Text = "Отмена", Width = 100, Height = 30, Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var save = new Button { Text = "Сохранить занятие", Width = 160, Height = 30, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(save, UiTone.Primary, bold: true);
        save.Click += (_, _) => OnSave();
        buttons.Controls.AddRange([save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        Controls.Add(body);
        Controls.Add(_validationLabel);
        Controls.Add(buttons);

        _dayBox.SelectedIndexChanged += (_, _) => { UpdateBellTimes(); RefreshSlotAnnotations(); UpdateValidationBanner(); };
        _weekBox.SelectedIndexChanged += (_, _) => { RefreshSlotAnnotations(); UpdateValidationBanner(); };
        _pairBox.SelectedIndexChanged += (_, _) => { UpdateBellTimes(); RefreshSlotAnnotations(); UpdateValidationBanner(); };
        _groupBox.SelectedIndexChanged += (_, _) => { ReloadSubgroups(); UpdateValidationBanner(); };
        _subgroupBox.SelectedIndexChanged += (_, _) => UpdateValidationBanner();
        _subjectBox.SelectedIndexChanged += (_, _) => { OnSubjectChanged(); UpdateValidationBanner(); };
        _lessonTypeBox.SelectedIndexChanged += (_, _) => UpdateValidationBanner();
        _streamCheck.CheckedChanged += (_, _) => { UpdateStreamControls(); UpdateValidationBanner(); };
        _streamIdBox.TextChanged += (_, _) => UpdateValidationBanner();
        _teachersList.ItemCheck += (_, e) =>
        {
            if (!_suppressCheckGuard && e.NewValue == CheckState.Checked && _teachersList.CheckedItems.Count >= 2)
            {
                e.NewValue = CheckState.Unchecked;
                _validationLabel.BackColor = UiTheme.ErrorBg;
                _validationLabel.ForeColor = UiTheme.ErrorFg;
                _validationLabel.Text = "Можно выбрать максимум 2 преподавателей (занятие с делением на подгруппы).";
                return;
            }

            if (IsHandleCreated) BeginInvoke(UpdateValidationBanner);
        };
        _roomsList.ItemCheck += (_, e) =>
        {
            if (!_suppressCheckGuard && e.NewValue == CheckState.Checked && _roomsList.CheckedItems.Count >= 2)
            {
                e.NewValue = CheckState.Unchecked;
                _validationLabel.BackColor = UiTheme.ErrorBg;
                _validationLabel.ForeColor = UiTheme.ErrorFg;
                _validationLabel.Text = "Можно выбрать максимум 2 аудитории (занятие с делением на подгруппы).";
                return;
            }

            if (IsHandleCreated) BeginInvoke(UpdateValidationBanner);
        };
    }

    private void PopulateLookups()
    {
        _dayBox.Items.AddRange(
        [
            new Item("MONDAY", "Понедельник"),
            new Item("TUESDAY", "Вторник"),
            new Item("WEDNESDAY", "Среда"),
            new Item("THURSDAY", "Четверг"),
            new Item("FRIDAY", "Пятница"),
            new Item("SATURDAY", "Суббота")
        ]);
        _dayBox.SelectedIndex = 0;

        _weekBox.Items.AddRange(
        [
            new Item("BOTH", "Обе недели"),
            new Item("NUMERATOR", "Числитель"),
            new Item("DENOMINATOR", "Знаменатель")
        ]);
        _weekBox.SelectedIndex = 0;

        for (var i = 0; i <= 5; i++)
        {
            _pairBox.Items.Add(new Item(i.ToString(CultureInfo.InvariantCulture), $"{i} пара"));
        }

        _pairBox.SelectedIndex = 1;

        foreach (var g in _package["Groups"].OrderBy(x => V(x, "ShortName"), StringComparer.CurrentCultureIgnoreCase))
        {
            var shortName = V(g, "ShortName");
            var fullName = V(g, "FullName");
            var label = string.Equals(shortName, fullName, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(fullName)
                ? shortName
                : $"{shortName} ({fullName})";
            _groupBox.Items.Add(new Item(V(g, "GroupId"), label));
        }

        if (_groupBox.Items.Count > 0)
        {
            _groupBox.SelectedIndex = 0;
        }

        foreach (var s in _package["Subjects"].OrderBy(x => V(x, "ShortName"), StringComparer.CurrentCultureIgnoreCase))
        {
            var shortName = V(s, "ShortName");
            var fullName = V(s, "FullName");
            var label = string.Equals(shortName, fullName, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(fullName)
                ? shortName
                : $"{shortName} — {fullName}";
            _subjectBox.Items.Add(new Item(V(s, "SubjectId"), label));
        }

        if (_subjectBox.Items.Count > 0)
        {
            _subjectBox.SelectedIndex = 0;
        }

        foreach (var lt in _package["LessonTypes"].OrderBy(x => Int(V(x, "Sequence"))))
        {
            _lessonTypeBox.Items.Add(new Item(V(lt, "LessonTypeId"), V(lt, "Name")));
        }

        if (_lessonTypeBox.Items.Count > 0)
        {
            _lessonTypeBox.SelectedIndex = 0;
        }

        RefreshSlotAnnotations();
        ReloadSubgroups();
        OnSubjectChanged();
        UpdateStreamControls();
    }

    private void RefreshSlotAnnotations(IEnumerable<string>? presetTeachers = null, IEnumerable<string>? presetRooms = null)
    {
        var selectedTeachers = (presetTeachers ?? _teachersList.CheckedItems.Cast<Item>().Select(x => x.Id))
            .ToHashSet(StringComparer.Ordinal);
        var selectedRooms = (presetRooms ?? _roomsList.CheckedItems.Cast<Item>().Select(x => x.Id))
            .ToHashSet(StringComparer.Ordinal);

        var occ = AvailabilityService.GetBaseSlotOccupancy(
            _package,
            SelectedId(_dayBox),
            SelectedId(_weekBox),
            SelectedId(_pairBox),
            _editingScheduleId);

        _suppressCheckGuard = true;
        try
        {
            _teachersList.BeginUpdate();
            _teachersList.Items.Clear();
            foreach (var t in _package["Teachers"]
                         .OrderBy(x => occ.BusyTeachers.ContainsKey(V(x, "TeacherId")) ? 1 : 0)
                         .ThenBy(x => V(x, "DisplayName"), StringComparer.CurrentCultureIgnoreCase))
            {
                var id = V(t, "TeacherId");
                var raw = V(t, "DisplayName");
                var label = occ.BusyTeachers.TryGetValue(id, out var busyInfo)
                    ? $"{raw} [Занят: {busyInfo}]"
                    : $"{raw} [Свободен]";
                var idx = _teachersList.Items.Add(new Item(id, label));
                if (selectedTeachers.Contains(id))
                {
                    _teachersList.SetItemChecked(idx, true);
                }
            }
            _teachersList.EndUpdate();

            _roomsList.BeginUpdate();
            _roomsList.Items.Clear();
            foreach (var r in _package["Rooms"]
                         .OrderBy(x => occ.BusyRooms.ContainsKey(V(x, "RoomId")) ? 1 : 0)
                         .ThenBy(x => V(x, "OriginalName"), StringComparer.CurrentCultureIgnoreCase))
            {
                var id = V(r, "RoomId");
                var raw = V(r, "OriginalName");
                var building = V(r, "Building");
                var baseName = string.IsNullOrWhiteSpace(building) ? raw : $"{raw} ({building})";
                var label = occ.BusyRooms.TryGetValue(id, out var busyInfo)
                    ? $"{baseName} [Занята: {busyInfo}]"
                    : $"{baseName} [Свободна]";
                var idx = _roomsList.Items.Add(new Item(id, label));
                if (selectedRooms.Contains(id))
                {
                    _roomsList.SetItemChecked(idx, true);
                }
            }
            _roomsList.EndUpdate();
        }
        finally
        {
            _suppressCheckGuard = false;
        }
    }

    private void LoadExisting(string scheduleId)
    {
        var row = _package["Schedule"].FirstOrDefault(x => V(x, "ScheduleId") == scheduleId);
        if (row is null)
        {
            return;
        }

        SelectById(_dayBox, V(row, "DayOfWeek"));
        SelectById(_weekBox, V(row, "WeekType"));
        SelectById(_pairBox, V(row, "PairNumber"));
        _startBox.Text = V(row, "StartTime");
        _endBox.Text = V(row, "EndTime");
        SelectById(_groupBox, V(row, "GroupId"));
        ReloadSubgroups();
        SelectById(_subgroupBox, V(row, "SubgroupId"));
        SelectById(_subjectBox, V(row, "SubjectId"));
        SelectById(_lessonTypeBox, V(row, "LessonTypeId"));
        _streamCheck.Checked = V(row, "IsStream") == "true";
        _streamIdBox.Text = V(row, "StreamSessionId");
        _commentBox.Text = V(row, "Comment");

        var tSet = _package["ScheduleTeachers"]
            .Where(x => V(x, "ScheduleId") == scheduleId)
            .Select(x => V(x, "TeacherId"))
            .ToHashSet(StringComparer.Ordinal);
        var rSet = _package["ScheduleRooms"]
            .Where(x => V(x, "ScheduleId") == scheduleId)
            .Select(x => V(x, "RoomId"))
            .ToHashSet(StringComparer.Ordinal);

        RefreshSlotAnnotations(tSet, rSet);
        UpdateStreamControls();
    }

    private void ReloadSubgroups()
    {
        var gid = SelectedId(_groupBox);
        _subgroupBox.Items.Clear();
        _subgroupBox.Items.Add(new Item("", "— вся группа —"));
        foreach (var sg in _package["Subgroups"].Where(x => V(x, "GroupId") == gid))
        {
            _subgroupBox.Items.Add(new Item(V(sg, "SubgroupId"), V(sg, "Name")));
        }

        _subgroupBox.SelectedIndex = 0;
    }

    private void OnSubjectChanged()
    {
        var sid = SelectedId(_subjectBox);
        var subj = _package["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == sid);
        if (subj is null)
        {
            return;
        }

        SelectById(_lessonTypeBox, V(subj, "LessonTypeId"));
        _streamCheck.Checked = V(subj, "IsStream") == "true";
        if (_streamCheck.Checked && string.IsNullOrWhiteSpace(_streamIdBox.Text))
        {
            _streamIdBox.Text = $"STR-{SelectedId(_dayBox)}-{SelectedId(_pairBox)}-{V(subj, "ShortName")}";
        }

        UpdateStreamControls();
    }

    private void UpdateBellTimes()
    {
        var day = SelectedId(_dayBox);
        var pair = SelectedId(_pairBox);
        var bell = _package["BellSchedule"].FirstOrDefault(x => V(x, "DayOfWeek") == day && V(x, "PairNumber") == pair);
        _startBox.Text = bell is null ? "" : V(bell, "StartTime");
        _endBox.Text = bell is null ? "" : V(bell, "EndTime");
    }

    private void UpdateStreamControls()
    {
        var isStream = _streamCheck.Checked;
        _streamIdLabel.Visible = isStream;
        _streamIdBox.Visible = isStream;
        _streamIdBox.Enabled = isStream;
        _roomsList.Enabled = !isStream;
        if (isStream)
        {
            if (string.IsNullOrWhiteSpace(_streamIdBox.Text))
            {
                var sid = SelectedId(_subjectBox);
                var subj = _package["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == sid);
                var tag = subj is null ? "STREAM" : V(subj, "ShortName");
                _streamIdBox.Text = $"STR-{SelectedId(_dayBox)}-{SelectedId(_pairBox)}-{tag}";
            }

            for (var i = 0; i < _roomsList.Items.Count; i++)
            {
                _roomsList.SetItemChecked(i, false);
            }
        }
        else
        {
            _streamIdBox.Text = "";
        }
    }

    private Dictionary<string, List<Dictionary<string, string>>> BuildCandidatePackage(out string scheduleId)
    {
        var sid = _editingScheduleId ?? Guid.NewGuid().ToString("D");
        scheduleId = sid;
        var candidate = ClonePackage(_package);
        candidate["Schedule"].RemoveAll(x => V(x, "ScheduleId") == sid);
        candidate["ScheduleTeachers"].RemoveAll(x => V(x, "ScheduleId") == sid);
        candidate["ScheduleRooms"].RemoveAll(x => V(x, "ScheduleId") == sid);

        candidate["Schedule"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ScheduleId"] = sid,
            ["DayOfWeek"] = SelectedId(_dayBox),
            ["WeekType"] = SelectedId(_weekBox),
            ["PairNumber"] = SelectedId(_pairBox),
            ["StartTime"] = _startBox.Text.Trim(),
            ["EndTime"] = _endBox.Text.Trim(),
            ["GroupId"] = SelectedId(_groupBox),
            ["SubgroupId"] = SelectedId(_subgroupBox),
            ["SubjectId"] = SelectedId(_subjectBox),
            ["LessonTypeId"] = SelectedId(_lessonTypeBox),
            ["IsStream"] = _streamCheck.Checked ? "true" : "false",
            ["StreamSessionId"] = _streamCheck.Checked ? _streamIdBox.Text.Trim() : "",
            ["Comment"] = _commentBox.Text.Trim()
        });

        var tIdx = 0;
        foreach (Item item in _teachersList.CheckedItems)
        {
            candidate["ScheduleTeachers"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ScheduleId"] = sid,
                ["TeacherId"] = item.Id,
                ["Sequence"] = (tIdx++).ToString(CultureInfo.InvariantCulture)
            });
        }

        if (!_streamCheck.Checked)
        {
            var rIdx = 0;
            foreach (Item item in _roomsList.CheckedItems)
            {
                candidate["ScheduleRooms"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["ScheduleId"] = sid,
                    ["RoomId"] = item.Id,
                    ["Sequence"] = (rIdx++).ToString(CultureInfo.InvariantCulture)
                });
            }
        }

        return candidate;
    }

    private void UpdateValidationBanner()
    {
        if (_initializing)
        {
            return;
        }

        var candidate = BuildCandidatePackage(out _);
        var errors = PackageValidator.Validate(candidate)
            .Where(x => x.Severity == ValidationSeverity.Error && x.Table is "Schedule" or "ScheduleTeachers" or "ScheduleRooms" or "BellSchedule")
            .ToList();
        if (errors.Count > 0)
        {
            _validationLabel.BackColor = UiTheme.ErrorBg;
            _validationLabel.ForeColor = UiTheme.ErrorFg;
            _validationLabel.Text = string.Join(" | ", errors.Take(2).Select(x => x.Message));
            return;
        }

        var tCount = _teachersList.CheckedItems.Count;
        var rCount = _streamCheck.Checked ? 0 : _roomsList.CheckedItems.Count;
        if (tCount == 2 || rCount == 2)
        {
            _validationLabel.BackColor = UiTheme.WarningBg;
            _validationLabel.ForeColor = UiTheme.WarningFg;
            _validationLabel.Text = $"Внимание: выбрано {tCount} преп. и {rCount} ауд. — режим деления на подгруппы. Убедитесь, что это подгрупповое занятие.";
            return;
        }

        _validationLabel.BackColor = UiTheme.AllowedBg;
        _validationLabel.ForeColor = UiTheme.AllowedFg;
        _validationLabel.Text = "Готово к сохранению: конфликтов в выбранном слоте не обнаружено.";
    }

    private void OnSave()
    {
        var candidate = BuildCandidatePackage(out _);
        var errors = PackageValidator.Validate(candidate)
            .Where(x => x.Severity == ValidationSeverity.Error && x.Table is "Schedule" or "ScheduleTeachers" or "ScheduleRooms" or "BellSchedule")
            .ToList();
        if (errors.Count > 0)
        {
            _validationLabel.BackColor = UiTheme.ErrorBg;
            _validationLabel.ForeColor = UiTheme.ErrorFg;
            _validationLabel.Text = string.Join(" | ", errors.Take(3).Select(x => x.Message));
            MessageBox.Show(this, string.Join("\n", errors.Take(4).Select(x => "• " + x.Message)), "Проверка занятия", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var tCount = _teachersList.CheckedItems.Count;
        var rCount = _streamCheck.Checked ? 0 : _roomsList.CheckedItems.Count;
        if ((tCount == 2 || rCount == 2)
            && MessageBox.Show(
                this,
                $"Внимание! Для занятия выбрано преподавателей: {tCount}, аудиторий: {rCount}.\n\nВыбор двух преподавателей или двух аудиторий означает занятие по подгруппам. Сохранить с этими параметрами?",
                "Подтверждение подгруппового занятия",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        UpdatedPackage = candidate;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static string SelectedId(ComboBox box) => (box.SelectedItem as Item)?.Id ?? "";

    private static void SelectById(ComboBox box, string id)
    {
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is Item item && item.Id == id)
            {
                box.SelectedIndex = i;
                return;
            }
        }
    }

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();

    private static int Int(string v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static Dictionary<string, List<Dictionary<string, string>>> ClonePackage(
        Dictionary<string, List<Dictionary<string, string>>> source) =>
        source.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(),
            StringComparer.Ordinal);
}
