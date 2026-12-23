using System.Text.RegularExpressions;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Import;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

internal sealed class DraftLessonAssignForm : Form
{
    private sealed record RefItem(string Id, string Label, string RawName)
    {
        public override string ToString() => Label;
    }

    private readonly Dictionary<string, List<Dictionary<string, string>>> _package;
    private readonly IReadOnlyList<DraftLesson> _selectedLessons;
    private readonly SlotOccupancySnapshot? _slotOccupancy;
    private readonly CheckedListBox _teachersList = new() { CheckOnClick = true, IntegralHeight = false };
    private readonly CheckedListBox _roomsList = new() { CheckOnClick = true, IntegralHeight = false };
    private readonly TextBox _newTeacherBox = new() { PlaceholderText = "Новый преподаватель...", Dock = DockStyle.Fill };
    private readonly TextBox _newRoomBox = new() { PlaceholderText = "Новая аудитория (например, 301)...", Dock = DockStyle.Fill };
    private readonly ComboBox _weekBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private readonly CheckBox _applyWeekCheck = new() { Text = "Изменить чётность:", AutoSize = true, Margin = new Padding(0, 4, 8, 0) };
    private readonly CheckBox _applyStreamCheck = new() { Text = "Формат занятия:", AutoSize = true, Margin = new Padding(16, 4, 6, 0) };
    private readonly CheckBox _streamCheck = new() { Text = "Поток (ЭИОС, без аудитории)", AutoSize = true, Margin = new Padding(0, 4, 0, 0), Enabled = false };
    private readonly CheckBox _applyTeachersCheck = new() { Text = "Назначить преподавателей (макс. 2 — подгруппы)", AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
    private readonly CheckBox _applyRoomsCheck = new() { Text = "Назначить аудитории (макс. 2 — подгруппы)", AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
    private readonly CheckBox _onlyEmptyCheck = new() { Text = "Заполнять только пустые поля (не перезаписывать уже указанные)", AutoSize = true, Margin = new Padding(0, 2, 0, 4) };
    private readonly CheckBox _confirmCheck = new() { Text = "Отметить строки как подтверждённые (если нет ошибок)", AutoSize = true, Checked = true, Margin = new Padding(0, 2, 0, 6) };
    private readonly Label _warningLabel = new() { AutoSize = true, ForeColor = UiTheme.ErrorFg, BackColor = UiTheme.ErrorBg, Padding = new Padding(6, 4, 6, 4), MaximumSize = new Size(700, 0), Margin = new Padding(0, 2, 0, 6), Visible = false };

    public List<Dictionary<string, string>> AddedTeachers { get; } = [];
    public List<Dictionary<string, string>> AddedRooms { get; } = [];
    public bool ApplyWeek => _applyWeekCheck.Checked;
    public string SelectedWeekType => (_weekBox.SelectedItem as RefItem)?.Id ?? "BOTH";
    public bool ApplyStream => _applyStreamCheck.Checked;
    public bool SelectedIsStream => _streamCheck.Checked;
    public bool ApplyTeachers => _applyTeachersCheck.Checked;
    public List<string> SelectedTeacherIds => _teachersList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList();
    public List<string> SelectedTeacherNames => _teachersList.CheckedItems.Cast<RefItem>().Select(x => x.RawName).ToList();
    public bool ApplyRooms => _applyRoomsCheck.Checked;
    public List<string> SelectedRoomIds => _roomsList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList();
    public List<string> SelectedRoomNames => _roomsList.CheckedItems.Cast<RefItem>().Select(x => x.RawName).ToList();
    public bool OnlyWhenEmpty => _onlyEmptyCheck.Checked;
    public bool AutoConfirm => _confirmCheck.Checked;

    public DraftLessonAssignForm(
        Dictionary<string, List<Dictionary<string, string>>> package,
        IReadOnlyList<DraftLesson> selectedLessons)
    {
        _package = package;
        _selectedLessons = selectedLessons;

        var firstSlot = selectedLessons.FirstOrDefault();
        if (firstSlot is not null
            && !string.IsNullOrWhiteSpace(firstSlot.DayOfWeek)
            && !string.IsNullOrWhiteSpace(firstSlot.PairNumber))
        {
            _slotOccupancy = AvailabilityService.GetBaseSlotOccupancy(
                package,
                firstSlot.DayOfWeek,
                string.IsNullOrWhiteSpace(firstSlot.WeekType) ? "BOTH" : firstSlot.WeekType,
                firstSlot.PairNumber);
        }

        Text = selectedLessons.Count == 1
            ? $"Назначение параметров: {selectedLessons[0].GroupName} — {selectedLessons[0].SubjectName}"
            : $"Массовое назначение ({selectedLessons.Count} строк)";
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(760, 640);
        MinimumSize = new Size(690, 580);
        Font = new Font("Segoe UI", 9.5F);
        BackColor = UiTheme.SurfaceBg;

        _weekBox.Items.AddRange(
        [
            new RefItem("BOTH", "Обе недели", "BOTH"),
            new RefItem("NUMERATOR", "Числитель", "NUMERATOR"),
            new RefItem("DENOMINATOR", "Знаменатель", "DENOMINATOR")
        ]);
        _weekBox.SelectedIndex = 0;
        _weekBox.Enabled = false;

        _applyTeachersCheck.Checked = selectedLessons.Count == 1 || selectedLessons.Any(x => x.TeacherIds.Count == 0);
        _applyRoomsCheck.Checked = (selectedLessons.Count == 1 || selectedLessons.Any(x => x.RoomIds.Count == 0)) && !selectedLessons.All(x => x.IsStream == "true");
        _onlyEmptyCheck.Checked = selectedLessons.Count > 1;
        _onlyEmptyCheck.Visible = selectedLessons.Count > 1;
        _teachersList.Enabled = _applyTeachersCheck.Checked;
        _roomsList.Enabled = _applyRoomsCheck.Checked;

        _applyWeekCheck.CheckedChanged += (_, _) => _weekBox.Enabled = _applyWeekCheck.Checked;
        _applyStreamCheck.CheckedChanged += (_, _) =>
        {
            _streamCheck.Enabled = _applyStreamCheck.Checked;
            if (_applyStreamCheck.Checked && _streamCheck.Checked)
            {
                _applyRoomsCheck.Checked = false;
            }

            UpdateWarning();
        };
        _streamCheck.CheckedChanged += (_, _) =>
        {
            if (_applyStreamCheck.Checked && _streamCheck.Checked)
            {
                _applyRoomsCheck.Checked = false;
            }

            UpdateWarning();
        };
        _applyTeachersCheck.CheckedChanged += (_, _) => { _teachersList.Enabled = _applyTeachersCheck.Checked; UpdateWarning(); };
        _applyRoomsCheck.CheckedChanged += (_, _) => { _roomsList.Enabled = _applyRoomsCheck.Checked; UpdateWarning(); };
        _onlyEmptyCheck.CheckedChanged += (_, _) => UpdateWarning();
        _teachersList.ItemCheck += (_, e) =>
        {
            if (IsHandleCreated && e.NewValue == CheckState.Checked && _teachersList.CheckedItems.Count >= 2)
            {
                e.NewValue = CheckState.Unchecked;
                _warningLabel.BackColor = UiTheme.ErrorBg;
                _warningLabel.ForeColor = UiTheme.ErrorFg;
                _warningLabel.Text = "Можно выбрать максимум 2 преподавателей (режим подгруппы).";
                _warningLabel.Visible = true;
                return;
            }

            if (IsHandleCreated) BeginInvoke(UpdateWarning);
        };
        _roomsList.ItemCheck += (_, e) =>
        {
            if (IsHandleCreated && e.NewValue == CheckState.Checked && _roomsList.CheckedItems.Count >= 2)
            {
                e.NewValue = CheckState.Unchecked;
                _warningLabel.BackColor = UiTheme.ErrorBg;
                _warningLabel.ForeColor = UiTheme.ErrorFg;
                _warningLabel.Text = "Можно выбрать максимум 2 аудитории (режим подгруппы).";
                _warningLabel.Visible = true;
                return;
            }

            if (IsHandleCreated) BeginInvoke(UpdateWarning);
        };

        foreach (var t in package["Teachers"].OrderBy(x => V(x, "DisplayName"), StringComparer.CurrentCultureIgnoreCase))
        {
            var id = V(t, "TeacherId");
            var raw = V(t, "DisplayName");
            var label = _slotOccupancy is not null && _slotOccupancy.BusyTeachers.TryGetValue(id, out var busyInfo)
                ? $"{raw} [Занят в расп.: {busyInfo}]"
                : raw;
            _teachersList.Items.Add(new RefItem(id, label, raw));
        }

        foreach (var r in package["Rooms"].OrderBy(x => V(x, "OriginalName"), StringComparer.CurrentCultureIgnoreCase))
        {
            var id = V(r, "RoomId");
            var rawName = V(r, "OriginalName");
            var building = V(r, "Building");
            var baseName = string.IsNullOrWhiteSpace(building) ? rawName : $"{rawName} ({building})";
            var label = _slotOccupancy is not null && _slotOccupancy.BusyRooms.TryGetValue(id, out var busyInfo)
                ? $"{baseName} [Занята в расп.: {busyInfo}]"
                : baseName;
            _roomsList.Items.Add(new RefItem(id, label, rawName));
        }

        if (selectedLessons.Count == 1)
        {
            var first = selectedLessons[0];
            for (var i = 0; i < _teachersList.Items.Count; i++)
            {
                if (_teachersList.Items[i] is RefItem item && first.TeacherIds.Contains(item.Id))
                {
                    _teachersList.SetItemChecked(i, true);
                }
            }

            for (var i = 0; i < _roomsList.Items.Count; i++)
            {
                if (_roomsList.Items[i] is RefItem item && first.RoomIds.Contains(item.Id))
                {
                    _roomsList.SetItemChecked(i, true);
                }
            }

            for (var i = 0; i < _weekBox.Items.Count; i++)
            {
                if (_weekBox.Items[i] is RefItem item && item.Id == first.WeekType)
                {
                    _weekBox.SelectedIndex = i;
                }
            }

            _streamCheck.Checked = first.IsStream == "true";
        }

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(14, 10, 14, 12)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var topPanel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 0, 8) };
        topPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        topPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        topPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        if (selectedLessons.Count > 1)
        {
            var noTeachers = selectedLessons.Count(x => x.TeacherIds.Count == 0);
            var noRooms = selectedLessons.Count(x => x.IsStream != "true" && x.RoomIds.Count == 0);
            var summary = new Label
            {
                AutoSize = true,
                ForeColor = UiTheme.TextMuted,
                MaximumSize = new Size(710, 0),
                Margin = new Padding(0, 0, 0, 6),
                Text = $"Выделено строк: {selectedLessons.Count} (без преподавателя: {noTeachers}, без аудитории: {noRooms}). Отмеченные значения применятся ко всем подходящим строкам."
            };
            topPanel.Controls.Add(summary, 0, 0);
        }

        var weekFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0) };
        weekFlow.Controls.AddRange([_applyWeekCheck, _weekBox, _applyStreamCheck, _streamCheck]);
        topPanel.Controls.Add(weekFlow, 0, 1);

        var addTeacherBtn = new Button { Text = "+", Width = 34, Height = 27, Margin = new Padding(6, 0, 0, 0) };
        UiTheme.StyleButton(addTeacherBtn, UiTone.Info, bold: true);
        addTeacherBtn.Click += (_, _) => QuickAddTeacher();
        _newTeacherBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                QuickAddTeacher();
            }
        };
        var addTeacherRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 6, 8, 0) };
        addTeacherRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        addTeacherRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        addTeacherRow.Controls.Add(_newTeacherBox, 0, 0);
        addTeacherRow.Controls.Add(addTeacherBtn, 1, 0);

        var addRoomBtn = new Button { Text = "+", Width = 34, Height = 27, Margin = new Padding(6, 0, 0, 0) };
        UiTheme.StyleButton(addRoomBtn, UiTone.Info, bold: true);
        addRoomBtn.Click += (_, _) => QuickAddRoom();
        _newRoomBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                QuickAddRoom();
            }
        };
        var addRoomRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(8, 6, 0, 0) };
        addRoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        addRoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        addRoomRow.Controls.Add(_newRoomBox, 0, 0);
        addRoomRow.Controls.Add(addRoomBtn, 1, 0);

        var lists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        lists.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        lists.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        lists.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _applyTeachersCheck.Margin = new Padding(0, 0, 8, 4);
        _applyRoomsCheck.Margin = new Padding(8, 0, 0, 4);
        _teachersList.Dock = DockStyle.Fill;
        _teachersList.Margin = new Padding(0, 0, 8, 0);
        _roomsList.Dock = DockStyle.Fill;
        _roomsList.Margin = new Padding(8, 0, 0, 0);

        lists.Controls.Add(_applyTeachersCheck, 0, 0);
        lists.Controls.Add(_applyRoomsCheck, 1, 0);
        lists.Controls.Add(_teachersList, 0, 1);
        lists.Controls.Add(_roomsList, 1, 1);
        lists.Controls.Add(addTeacherRow, 0, 2);
        lists.Controls.Add(addRoomRow, 1, 2);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 4, Margin = new Padding(0, 10, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var buttonRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0)
        };
        var cancel = new Button { Text = "Отмена", Width = 110, Height = 34, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var ok = new Button { Text = "Применить", Width = 140, Height = 34, Margin = new Padding(0) };
        UiTheme.StyleButton(ok, UiTone.Primary, bold: true);
        ok.Click += (_, _) =>
        {
            UpdateWarning();
            if (_warningLabel.Visible && _warningLabel.Text.Length > 0)
            {
                if (MessageBox.Show(this, _warningLabel.Text + "\n\nВсё равно применить выбранные значения?", "Предупреждение о возможных конфликтах", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    return;
                }
            }

            DialogResult = DialogResult.OK;
            Close();
        };
        buttonRow.Controls.Add(cancel);
        buttonRow.Controls.Add(ok);

        footer.Controls.Add(_onlyEmptyCheck, 0, 0);
        footer.Controls.Add(_confirmCheck, 0, 1);
        footer.Controls.Add(_warningLabel, 0, 2);
        footer.Controls.Add(buttonRow, 0, 3);

        root.Controls.Add(topPanel, 0, 0);
        root.Controls.Add(lists, 0, 1);
        root.Controls.Add(footer, 0, 2);

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(root);
        UpdateWarning();
    }

    private void UpdateWarning()
    {
        var tChecked = _teachersList.CheckedItems.Count;
        var rChecked = (_applyStreamCheck.Checked && _streamCheck.Checked) ? 0 : _roomsList.CheckedItems.Count;

        var warnings = new List<string>();
        var isSubgroupWarningOnly = false;

        if (_selectedLessons.Count > 1 && !(_applyStreamCheck.Checked && _streamCheck.Checked))
        {
            var tTargets = _applyTeachersCheck.Checked
                ? _selectedLessons.Where(l => !_onlyEmptyCheck.Checked || l.TeacherIds.Count == 0).ToArray()
                : [];
            var rTargets = _applyRoomsCheck.Checked
                ? _selectedLessons.Where(l => l.IsStream != "true" && (!_onlyEmptyCheck.Checked || l.RoomIds.Count == 0)).ToArray()
                : [];

            if (tTargets.Length > 1 && tChecked > 1)
            {
                warnings.Add($"выбрано {tChecked} преподавателя для {tTargets.Length} строк — оба будут назначены на каждую строку (используйте таблицу «Назначить по строкам» для разных значений).");
            }
            else if (tTargets.Length > 1 && tChecked > 0 && HasOverlappingNonStreamSlots(tTargets))
            {
                warnings.Add("среди выбранных строк есть разные группы в одно время (день и пара) — один преподаватель вызовет конфликт.");
            }

            if (rTargets.Length > 1 && rChecked > 1)
            {
                warnings.Add($"выбрано {rChecked} аудитории для {rTargets.Length} строк — обе будут назначены на каждую строку.");
            }
            else if (rTargets.Length > 1 && rChecked > 0 && HasOverlappingNonStreamSlots(rTargets))
            {
                warnings.Add("среди выбранных строк есть разные группы в одно время (день и пара) — одна аудитория вызовет конфликт.");
            }
        }

        if (warnings.Count == 0 && ((_applyTeachersCheck.Checked && tChecked == 2) || (_applyRoomsCheck.Checked && rChecked == 2)))
        {
            isSubgroupWarningOnly = true;
            warnings.Add($"выбрано {tChecked} преп. и {rChecked} ауд. — это занятие с делением на подгруппы. Проверьте корректность деления.");
        }

        if (warnings.Count > 0)
        {
            _warningLabel.BackColor = isSubgroupWarningOnly ? UiTheme.WarningBg : UiTheme.ErrorBg;
            _warningLabel.ForeColor = isSubgroupWarningOnly ? UiTheme.WarningFg : UiTheme.ErrorFg;
            _warningLabel.Text = "Внимание: " + string.Join(" Также ", warnings);
            _warningLabel.Visible = true;
        }
        else
        {
            _warningLabel.Text = "";
            _warningLabel.Visible = false;
        }
    }

    private static bool HasOverlappingNonStreamSlots(DraftLesson[] lessons)
    {
        for (var i = 0; i < lessons.Length; i++)
        {
            for (var j = i + 1; j < lessons.Length; j++)
            {
                var a = lessons[i];
                var b = lessons[j];
                if (a.DayOfWeek != b.DayOfWeek || a.PairNumber != b.PairNumber)
                {
                    continue;
                }

                var wkOverlap = a.WeekType == "BOTH" || b.WeekType == "BOTH" || a.WeekType == b.WeekType;
                if (!wkOverlap)
                {
                    continue;
                }

                if (a.IsStream == "true" && b.IsStream == "true" && a.StreamSessionId.Length > 0 && a.StreamSessionId == b.StreamSessionId)
                {
                    continue;
                }

                return true;
            }
        }

        return false;
    }

    private void QuickAddTeacher()
    {
        var name = _newTeacherBox.Text.Trim();
        if (name.Length == 0)
        {
            return;
        }

        var existing = _package["Teachers"].Concat(AddedTeachers)
            .FirstOrDefault(x => string.Equals(V(x, "DisplayName"), name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            CheckItemById(_teachersList, V(existing, "TeacherId"));
            _newTeacherBox.Clear();
            return;
        }

        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var id = Guid.NewGuid().ToString("D");
        AddedTeachers.Add(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["TeacherId"] = id,
            ["LastName"] = parts.Length > 0 ? parts[0] : name,
            ["FirstName"] = parts.Length > 1 ? parts[1] : "—",
            ["MiddleName"] = parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : "",
            ["DisplayName"] = name,
            ["IsActive"] = "true",
            ["Notes"] = ""
        });
        var idx = _teachersList.Items.Add(new RefItem(id, name, name));
        if (_teachersList.CheckedItems.Count < 2)
        {
            _teachersList.SetItemChecked(idx, true);
        }

        _applyTeachersCheck.Checked = true;
        _newTeacherBox.Clear();
        UpdateWarning();
    }

    private void QuickAddRoom()
    {
        var raw = Regex.Replace(_newRoomBox.Text.Trim(), @"^каб\.?\s*", "", RegexOptions.IgnoreCase).Trim();
        if (raw.Length == 0)
        {
            return;
        }

        var existing = _package["Rooms"].Concat(AddedRooms)
            .FirstOrDefault(x => string.Equals(V(x, "OriginalName"), raw, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (_roomsList.CheckedItems.Count < 2)
            {
                CheckItemById(_roomsList, V(existing, "RoomId"));
            }

            _newRoomBox.Clear();
            return;
        }

        var isGym = raw.Equals("спз", StringComparison.OrdinalIgnoreCase);
        var defaultRoomTypeId = isGym
            ? _package["RoomTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Спортивный зал", StringComparison.OrdinalIgnoreCase))?["RoomTypeId"]
              ?? _package["RoomTypes"].FirstOrDefault()?["RoomTypeId"] ?? ""
            : _package["RoomTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Обычная учебная аудитория", StringComparison.OrdinalIgnoreCase))?["RoomTypeId"]
              ?? _package["RoomTypes"].FirstOrDefault()?["RoomTypeId"] ?? "";
        var building = isGym || raw.EndsWith("н", StringComparison.OrdinalIgnoreCase)
            ? "Новый корпус"
            : (Regex.IsMatch(raw, @"^\d+[а-яёa-z]*$", RegexOptions.IgnoreCase) ? "Старый корпус" : "");
        var id = Guid.NewGuid().ToString("D");
        AddedRooms.Add(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RoomId"] = id,
            ["OriginalName"] = raw,
            ["RoomNumber"] = raw,
            ["Building"] = building,
            ["RoomTypeId"] = defaultRoomTypeId,
            ["Description"] = "",
            ["Capacity"] = "",
            ["IsActive"] = "true"
        });
        var label = string.IsNullOrWhiteSpace(building) ? raw : $"{raw} ({building})";
        var idx = _roomsList.Items.Add(new RefItem(id, label, raw));
        if (_roomsList.CheckedItems.Count < 2)
        {
            _roomsList.SetItemChecked(idx, true);
        }

        _applyRoomsCheck.Checked = true;
        _newRoomBox.Clear();
        UpdateWarning();
    }

    private static void CheckItemById(CheckedListBox list, string id)
    {
        for (var i = 0; i < list.Items.Count; i++)
        {
            if (list.Items[i] is RefItem item && item.Id == id)
            {
                if (!list.GetItemChecked(i) && list.CheckedItems.Count < 2)
                {
                    list.SetItemChecked(i, true);
                }
            }
        }
    }

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();
}
