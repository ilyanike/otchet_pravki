using System.Globalization;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

/// <summary>
/// Мастер оформления точечной замены, отмены или переноса занятия на дату
/// с учётом ограничения (до 2 преподавателей и 2 аудиторий на подгруппы)
/// и рекомендаций по смежным группам.
/// </summary>
internal sealed class ReplacementWizardForm : Form
{
    private const int MaxResourcesPerLesson = 2;

    private sealed record Item(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record SourceCandidate(
        string RootScheduleId,
        string PreviousReplacementId,
        int NextRevision,
        string GroupId,
        string SubgroupId,
        string PairNumber,
        string SubjectId,
        string LessonTypeId,
        bool IsStream,
        string StreamId,
        IReadOnlyList<string> TeacherIds,
        IReadOnlyList<string> RoomIds,
        string Label)
    {
        public override string ToString() => Label;
    }

    private readonly Dictionary<string, List<Dictionary<string, string>>> _package;
    private readonly string? _presetTeacherId;
    private readonly string? _presetRoomId;
    private bool _initializing = true;
    private bool _suppressCheckGuard;

    private readonly ComboBox _typeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly DateTimePicker _sourceDate = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly Label _sourceParityLabel = new() { AutoSize = true, Margin = new Padding(10, 6, 0, 0), Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) };
    private readonly ComboBox _groupFilterBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _candidateBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _sourcePairBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };

    private readonly Label _moveSlotLabel = new() { Text = "Новые дата и пара:", AutoSize = true, Margin = new Padding(0, 6, 8, 6) };
    private readonly Panel _moveSlotPanel = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly DateTimePicker _targetDate = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly ComboBox _targetPairBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, Margin = new Padding(10, 0, 0, 0) };

    private readonly ComboBox _targetSubjectBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _targetLessonTypeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly CheckBox _targetStreamCheck = new() { Text = "Потоковая замена (без аудитории)", AutoSize = true };
    private readonly Label _targetStreamIdLabel = new() { Text = "Код потока:", AutoSize = true, Margin = new Padding(0, 6, 8, 6), Visible = false };
    private readonly TextBox _targetStreamIdBox = new() { Dock = DockStyle.Top, Visible = false };
    private readonly Label _secondGroupLabel = new() { Text = "Совместить со 2-й смежной группой:", AutoSize = true, Margin = new Padding(0, 6, 8, 6) };
    private readonly ComboBox _secondGroupBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly TextBox _commentBox = new() { Dock = DockStyle.Top, PlaceholderText = "Необязательное примечание для журнала..." };

    private readonly Panel _adjacentBanner = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        Padding = new Padding(8, 5, 8, 5),
        Margin = new Padding(0, 0, 0, 6),
        BackColor = UiTheme.StreamBg
    };
    private readonly Label _adjacentHintLabel = new()
    {
        AutoSize = true,
        MaximumSize = new Size(650, 0),
        ForeColor = UiTheme.StreamFg,
        Margin = new Padding(0, 3, 8, 3)
    };
    private readonly Button _pickRecommendedBtn = new()
    {
        Text = "Выбрать рекомендованного",
        AutoSize = true,
        Height = 25,
        Visible = false
    };

    private readonly CheckedListBox _teachersList = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly CheckedListBox _roomsList = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly Label _validationLabel = new()
    {
        AutoSize = false,
        Height = 52,
        Dock = DockStyle.Bottom,
        Padding = new Padding(12, 4, 12, 4),
        TextAlign = ContentAlignment.MiddleLeft
    };

    private AdjacentRecommendationsSnapshot _adjacentSnapshot = new([], []);

    public Dictionary<string, List<Dictionary<string, string>>> UpdatedPackage { get; private set; }

    public ReplacementWizardForm(
        Dictionary<string, List<Dictionary<string, string>>> package,
        DateOnly? presetDate = null,
        string? presetTeacherId = null,
        string? presetRoomId = null)
    {
        _package = ClonePackage(package);
        _presetTeacherId = string.IsNullOrWhiteSpace(presetTeacherId) ? null : presetTeacherId;
        _presetRoomId = string.IsNullOrWhiteSpace(presetRoomId) ? null : presetRoomId;
        UpdatedPackage = _package;

        Text = "Мастер замен";
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(760, 670);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(880, 740);
        Font = new Font("Segoe UI", 9.5F);
        BackColor = UiTheme.SurfaceBg;

        BuildLayout();
        PopulateLookups();

        if (presetDate.HasValue)
        {
            _sourceDate.Value = presetDate.Value.ToDateTime(TimeOnly.MinValue);
            _targetDate.Value = _sourceDate.Value;
        }

        _initializing = false;
        RefreshCandidates();
        UpdateOperationControls();
        UpdateValidationBanner();
    }

    private void BuildLayout()
    {
        var step1Box = new GroupBox
        {
            Text = "1. Исходное занятие и вид изменения",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10, 6, 10, 8),
            BackColor = UiTheme.CardBg
        };
        var step1Grid = CreateTwoColumnGrid();
        var dateRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0) };
        dateRow.Controls.AddRange([_sourceDate, _sourceParityLabel]);
        AddRow(step1Grid, "Тип операции:", _typeBox);
        AddRow(step1Grid, "Исходная дата:", dateRow);
        AddRow(step1Grid, "Фильтр по группе:", _groupFilterBox);
        AddRow(step1Grid, "Исходное занятие:", _candidateBox);
        AddRow(step1Grid, "Исходная пара (необязательно):", _sourcePairBox);
        step1Box.Controls.Add(step1Grid);

        var step2Box = new GroupBox
        {
            Text = "2. Итоговые параметры",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10, 6, 10, 8),
            BackColor = UiTheme.CardBg
        };
        var step2Grid = CreateTwoColumnGrid();

        var moveFlow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        moveFlow.Controls.Add(_targetDate);
        _moveSlotPanel.Controls.Add(moveFlow);

        var moveRow = step2Grid.RowCount++;
        step2Grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        step2Grid.Controls.Add(_moveSlotLabel, 0, moveRow);
        step2Grid.Controls.Add(_moveSlotPanel, 1, moveRow);

        AddRow(step2Grid, "Пара замены (необязательно):", _targetPairBox);
        AddRow(step2Grid, "Итоговая дисциплина:", _targetSubjectBox);
        AddRow(step2Grid, "Итоговый тип занятия:", _targetLessonTypeBox);
        AddRow(step2Grid, "Формат:", _targetStreamCheck);

        var streamRow = step2Grid.RowCount++;
        step2Grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        step2Grid.Controls.Add(_targetStreamIdLabel, 0, streamRow);
        _targetStreamIdBox.Margin = new Padding(0, 3, 0, 3);
        step2Grid.Controls.Add(_targetStreamIdBox, 1, streamRow);

        var secondRow = step2Grid.RowCount++;
        step2Grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        step2Grid.Controls.Add(_secondGroupLabel, 0, secondRow);
        _secondGroupBox.Margin = new Padding(0, 2, 0, 2);
        step2Grid.Controls.Add(_secondGroupBox, 1, secondRow);

        AddRow(step2Grid, "Примечание:", _commentBox);
        step2Box.Controls.Add(step2Grid);

        var step3Box = new GroupBox
        {
            Text = "3. Преподаватели и аудитории (максимум 2 преп. и 2 ауд. для подгрупп)",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 6, 10, 8),
            BackColor = UiTheme.CardBg
        };

        UiTheme.StyleButton(_pickRecommendedBtn, UiTone.Info, bold: true);
        _pickRecommendedBtn.Click += (_, _) => SelectRecommendedTeacher();
        var adjFlow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        adjFlow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        adjFlow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        adjFlow.Controls.Add(_adjacentHintLabel, 0, 0);
        adjFlow.Controls.Add(_pickRecommendedBtn, 1, 0);
        _adjacentBanner.Controls.Add(adjFlow);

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

        listsPanel.Controls.Add(new Label { Text = "Итоговые преподаватели (до 2):", AutoSize = true, Margin = new Padding(0, 0, 8, 4) }, 0, 0);
        listsPanel.Controls.Add(new Label { Text = "Итоговые аудитории (до 2):", AutoSize = true, Margin = new Padding(8, 0, 0, 4) }, 1, 0);
        _teachersList.Margin = new Padding(0, 0, 8, 0);
        _roomsList.Margin = new Padding(8, 0, 0, 0);
        listsPanel.Controls.Add(_teachersList, 0, 1);
        listsPanel.Controls.Add(_roomsList, 1, 1);
        step3Box.Controls.Add(listsPanel);
        step3Box.Controls.Add(_adjacentBanner);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 6) };
        body.Controls.Add(step3Box);
        body.Controls.Add(step2Box);
        body.Controls.Add(step1Box);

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
        var cancel = new Button { Text = "Отмена", Width = 105, Height = 30, Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var save = new Button { Text = "Применить замену", Width = 170, Height = 30, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(save, UiTone.Primary, bold: true);
        save.Click += (_, _) => OnApply();
        buttons.Controls.AddRange([save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        Controls.Add(body);
        Controls.Add(_validationLabel);
        Controls.Add(buttons);

        _typeBox.SelectedIndexChanged += (_, _) =>
        {
            UpdateOperationControls();
            RefreshRecommendationsAndLists();
            UpdateValidationBanner();
        };
        _sourceDate.ValueChanged += (_, _) =>
        {
            if (SelectedId(_typeBox) == "CHANGE")
            {
                _targetDate.Value = _sourceDate.Value;
            }

            RefreshCandidates();
            UpdateValidationBanner();
        };
        _groupFilterBox.SelectedIndexChanged += (_, _) => { RefreshCandidates(); UpdateValidationBanner(); };
        _candidateBox.SelectedIndexChanged += (_, _) => { OnCandidateSelected(); UpdateValidationBanner(); };
        _targetDate.ValueChanged += (_, _) => { RefreshRecommendationsAndLists(); UpdateValidationBanner(); };
        _targetPairBox.SelectedIndexChanged += (_, _) => { RefreshRecommendationsAndLists(); UpdateValidationBanner(); };
        _targetSubjectBox.SelectedIndexChanged += (_, _) =>
        {
            OnTargetSubjectChanged();
            RefreshRecommendationsAndLists();
            UpdateValidationBanner();
        };
        _targetLessonTypeBox.SelectedIndexChanged += (_, _) => UpdateValidationBanner();
        _targetStreamCheck.CheckedChanged += (_, _) => { UpdateOperationControls(); UpdateValidationBanner(); };
        _targetStreamIdBox.TextChanged += (_, _) => UpdateValidationBanner();
        _secondGroupBox.SelectedIndexChanged += (_, _) => UpdateValidationBanner();
        _teachersList.ItemCheck += OnTeacherItemCheck;
        _roomsList.ItemCheck += OnRoomItemCheck;
    }

    private void OnTeacherItemCheck(object? sender, ItemCheckEventArgs e)
    {
        if (!_suppressCheckGuard && e.NewValue == CheckState.Checked)
        {
            var checkedCount = _teachersList.CheckedIndices.Count;
            if (!_teachersList.GetItemChecked(e.Index) && checkedCount >= MaxResourcesPerLesson)
            {
                e.NewValue = CheckState.Unchecked;
                MessageBox.Show(
                    this,
                    "На одну замену можно выбрать максимум 2 преподавателей (только при делении занятия на подгруппы).",
                    "Ограничение числа преподавателей",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
        }

        if (IsHandleCreated) BeginInvoke(UpdateValidationBanner);
    }

    private void OnRoomItemCheck(object? sender, ItemCheckEventArgs e)
    {
        if (!_suppressCheckGuard && e.NewValue == CheckState.Checked)
        {
            var checkedCount = _roomsList.CheckedIndices.Count;
            if (!_roomsList.GetItemChecked(e.Index) && checkedCount >= MaxResourcesPerLesson)
            {
                e.NewValue = CheckState.Unchecked;
                MessageBox.Show(
                    this,
                    "На одну замену можно выбрать максимум 2 аудитории (только при делении занятия на подгруппы).",
                    "Ограничение числа аудиторий",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
        }

        if (IsHandleCreated) BeginInvoke(UpdateValidationBanner);
    }

    private static TableLayoutPanel CreateTwoColumnGrid()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return grid;
    }

    private static void AddRow(TableLayoutPanel grid, string label, Control control)
    {
        var r = grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 8, 4) }, 0, r);
        control.Margin = new Padding(0, 2, 0, 2);
        grid.Controls.Add(control, 1, r);
    }

    private void PopulateLookups()
    {
        _typeBox.Items.AddRange(
        [
            new Item("CHANGE", "Замена в том же слоте"),
            new Item("CANCEL", "Отмена занятия"),
            new Item("MOVE", "Перенос на другую дату/пару")
        ]);
        _typeBox.SelectedIndex = 0;

        _groupFilterBox.Items.Add(new Item("", "— все группы —"));
        foreach (var g in _package["Groups"].OrderBy(x => V(x, "ShortName"), StringComparer.CurrentCultureIgnoreCase))
        {
            _groupFilterBox.Items.Add(new Item(V(g, "GroupId"), V(g, "ShortName")));
        }

        _groupFilterBox.SelectedIndex = 0;

        _sourcePairBox.Items.Add(new Item("", "— без пары —"));
        _targetPairBox.Items.Add(new Item("", "— без пары —"));
        for (var i = 0; i <= 5; i++)
        {
            var pairId = i.ToString(CultureInfo.InvariantCulture);
            _sourcePairBox.Items.Add(new Item(pairId, $"{i} пара"));
            _targetPairBox.Items.Add(new Item(pairId, $"{i} пара"));
        }

        _sourcePairBox.SelectedIndex = 0;
        _targetPairBox.SelectedIndex = 0;

        foreach (var s in _package["Subjects"].OrderBy(x => V(x, "ShortName"), StringComparer.CurrentCultureIgnoreCase))
        {
            var shortName = V(s, "ShortName");
            var fullName = V(s, "FullName");
            var label = string.Equals(shortName, fullName, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(fullName)
                ? shortName
                : $"{shortName} — {fullName}";
            _targetSubjectBox.Items.Add(new Item(V(s, "SubjectId"), label));
        }

        if (_targetSubjectBox.Items.Count > 0)
        {
            _targetSubjectBox.SelectedIndex = 0;
        }

        foreach (var lt in _package["LessonTypes"].OrderBy(x => Int(V(x, "Sequence"))))
        {
            _targetLessonTypeBox.Items.Add(new Item(V(lt, "LessonTypeId"), V(lt, "Name")));
        }

        if (_targetLessonTypeBox.Items.Count > 0)
        {
            _targetLessonTypeBox.SelectedIndex = 0;
        }

        RefreshRecommendationsAndLists();
    }

    private void RefreshRecommendationsAndLists(IEnumerable<string>? presetTeachers = null, IEnumerable<string>? presetRooms = null)
    {
        var selectedTeachers = (presetTeachers ?? _teachersList.CheckedItems.Cast<Item>().Select(x => x.Id))
            .Take(MaxResourcesPerLesson)
            .ToHashSet(StringComparer.Ordinal);
        var selectedRooms = (presetRooms ?? _roomsList.CheckedItems.Cast<Item>().Select(x => x.Id))
            .Take(MaxResourcesPerLesson)
            .ToHashSet(StringComparer.Ordinal);

        var targetDate = DateOnly.FromDateTime(_targetDate.Value);
        var targetPair = SelectedId(_targetPairBox);
        var targetSubjectId = SelectedId(_targetSubjectBox);
        var cand = _candidateBox.SelectedItem as SourceCandidate;
        var occ = AvailabilityService.GetDatePairOccupancy(_package, targetDate, targetPair, cand?.RootScheduleId);

        _adjacentSnapshot = AvailabilityService.GetAdjacentGroupRecommendations(
            _package,
            targetDate,
            targetPair,
            targetSubjectId,
            cand?.RootScheduleId,
            cand?.GroupId,
            cand?.PairNumber,
            occ);

        var recMap = _adjacentSnapshot.RecommendedTeachers
            .ToDictionary(x => x.TeacherId, StringComparer.Ordinal);

        var freeRecs = _adjacentSnapshot.RecommendedTeachers.Where(x => !x.IsBusyAtTargetSlot).ToList();
        if (freeRecs.Count > 0)
        {
            var preview = freeRecs.Take(3).Select(r => $"{r.TeacherName} (ведёт у {r.AdjacentGroupsLabel})");
            _adjacentHintLabel.Text = "Рекомендованы (свободны): " + string.Join("; ", preview);
            _adjacentBanner.BackColor = UiTheme.StreamBg;
            _adjacentHintLabel.ForeColor = UiTheme.StreamFg;
            _pickRecommendedBtn.Visible = SelectedId(_typeBox) != "CANCEL";
        }
        else if (_adjacentSnapshot.RecommendedTeachers.Count > 0)
        {
            var busyPreview = _adjacentSnapshot.RecommendedTeachers.Take(3).Select(r => r.TeacherName);
            _adjacentHintLabel.Text = "Преподаватели этой дисциплины в смежных группах (" + string.Join(", ", busyPreview) + ") сейчас заняты в этом слоте — выберите свободного преподавателя ниже.";
            _adjacentBanner.BackColor = UiTheme.WarningBg;
            _adjacentHintLabel.ForeColor = UiTheme.WarningFg;
            _pickRecommendedBtn.Visible = false;
        }
        else
        {
            _adjacentHintLabel.Text = "По смежным группам преподаватели данной дисциплины не найдены — выберите свободного преподавателя ниже.";
            _adjacentBanner.BackColor = UiTheme.SurfaceBg;
            _adjacentHintLabel.ForeColor = UiTheme.TextMuted;
            _pickRecommendedBtn.Visible = false;
        }

        var prevSecondRoot = (_secondGroupBox.SelectedItem as AdjacentGroupLessonCandidate)?.RootScheduleId ?? "";
        _secondGroupBox.Items.Clear();
        _secondGroupBox.Items.Add(new Item("", "— не объединять со 2-й группой —"));
        foreach (var adj in _adjacentSnapshot.AdjacentLessons)
        {
            _secondGroupBox.Items.Add(adj);
        }

        var restoredIdx = 0;
        for (var i = 1; i < _secondGroupBox.Items.Count; i++)
        {
            if (_secondGroupBox.Items[i] is AdjacentGroupLessonCandidate adj && adj.RootScheduleId == prevSecondRoot)
            {
                restoredIdx = i;
                break;
            }
        }

        _secondGroupBox.SelectedIndex = restoredIdx;
        _secondGroupBox.Enabled = SelectedId(_typeBox) != "CANCEL" && _adjacentSnapshot.AdjacentLessons.Count > 0;

        _suppressCheckGuard = true;
        try
        {
            _teachersList.BeginUpdate();
            _teachersList.Items.Clear();
            var orderedTeachers = _package["Teachers"]
                .OrderBy(t =>
                {
                    var id = V(t, "TeacherId");
                    if (recMap.TryGetValue(id, out var rec) && !rec.IsBusyAtTargetSlot) return 0;
                    return occ.BusyTeachers.ContainsKey(id) ? 2 : 1;
                })
                .ThenBy(t => V(t, "DisplayName"), StringComparer.CurrentCultureIgnoreCase);

            foreach (var t in orderedTeachers)
            {
                var id = V(t, "TeacherId");
                var raw = V(t, "DisplayName");
                string label;
                if (occ.BusyTeachers.TryGetValue(id, out var busyInfo))
                {
                    label = $"{raw} [Занят: {busyInfo}]";
                }
                else if (recMap.TryGetValue(id, out var rec) && !rec.IsBusyAtTargetSlot)
                {
                    label = $"★ {raw} [Свободен — ведёт у {rec.AdjacentGroupsLabel}]";
                }
                else
                {
                    label = $"{raw} [Свободен]";
                }

                var idx = _teachersList.Items.Add(new Item(id, label));
                if (selectedTeachers.Contains(id))
                {
                    _teachersList.SetItemChecked(idx, true);
                }
            }
            _teachersList.EndUpdate();

            _roomsList.BeginUpdate();
            _roomsList.Items.Clear();
            var orderedRooms = _package["Rooms"]
                .OrderBy(r => occ.BusyRooms.ContainsKey(V(r, "RoomId")) ? 1 : 0)
                .ThenBy(r => V(r, "OriginalName"), StringComparer.CurrentCultureIgnoreCase);

            foreach (var r in orderedRooms)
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

    private void SelectRecommendedTeacher()
    {
        var rec = _adjacentSnapshot.RecommendedTeachers.FirstOrDefault(x => !x.IsBusyAtTargetSlot);
        if (rec is null)
        {
            return;
        }

        _suppressCheckGuard = true;
        try
        {
            for (var i = 0; i < _teachersList.Items.Count; i++)
            {
                if (_teachersList.Items[i] is Item item)
                {
                    _teachersList.SetItemChecked(i, item.Id == rec.TeacherId);
                }
            }
        }
        finally
        {
            _suppressCheckGuard = false;
        }

        UpdateValidationBanner();
    }

    private void RefreshCandidates()
    {
        var date = DateOnly.FromDateTime(_sourceDate.Value);
        var dateIso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var day = PackageValidator.DayName(date);
        var manifest = _package["Manifest"].FirstOrDefault() ?? new Dictionary<string, string>();
        var parity = PackageValidator.GetWeekParity(date, manifest, _package["WeekCalendar"]);
        var dayTitle = day switch
        {
            "MONDAY" => "Понедельник",
            "TUESDAY" => "Вторник",
            "WEDNESDAY" => "Среда",
            "THURSDAY" => "Четверг",
            "FRIDAY" => "Пятница",
            "SATURDAY" => "Суббота",
            _ => "Воскресенье"
        };
        _sourceParityLabel.Text = parity switch
        {
            "NUMERATOR" => $"{dayTitle}, Числитель",
            "DENOMINATOR" => $"{dayTitle}, Знаменатель",
            _ => $"{dayTitle}, неделя исключена или не настроена"
        };
        _sourceParityLabel.ForeColor = string.IsNullOrEmpty(parity)
            ? UiTheme.ErrorFg
            : parity == "NUMERATOR" ? UiTheme.AllowedFg : UiTheme.StreamFg;

        var groupFilter = SelectedId(_groupFilterBox);
        var groups = _package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subjects = _package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var stMap = _package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var srMap = _package["ScheduleRooms"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);
        var rtMap = _package["ReplacementTeachers"]
            .GroupBy(x => V(x, "ReplacementId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var rrMap = _package["ReplacementRooms"]
            .GroupBy(x => V(x, "ReplacementId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);

        var chains = _package["Replacements"].GroupBy(x => V(x, "RootScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(r => Int(V(r, "RevisionNumber"))).ToList(), StringComparer.Ordinal);

        _candidateBox.Items.Clear();
        var list = new List<SourceCandidate>();

        foreach (var s in _package["Schedule"])
        {
            var sid = V(s, "ScheduleId");
            var gid = V(s, "GroupId");
            if (groupFilter.Length > 0 && gid != groupFilter)
            {
                continue;
            }

            if (chains.TryGetValue(sid, out var chain) && chain.Count > 0)
            {
                var tail = chain[^1];
                var tailType = V(tail, "ChangeType");
                if (tailType == "CANCEL")
                {
                    continue;
                }

                var effectiveDate = V(tail, "TargetDate");
                var effectivePair = V(tail, "TargetPairNumber");
                if (effectiveDate != dateIso)
                {
                    continue;
                }

                var repId = V(tail, "ReplacementId");
                var grp = groups.GetValueOrDefault(gid, gid);
                var subj = subjects.GetValueOrDefault(V(tail, "TargetSubjectId"), "");
                list.Add(new SourceCandidate(
                    sid,
                    repId,
                    chain.Count + 1,
                    gid,
                    V(tail, "SubgroupId"),
                    effectivePair,
                    V(tail, "TargetSubjectId"),
                    V(tail, "TargetLessonTypeId"),
                    V(tail, "TargetIsStream") == "true",
                    V(tail, "TargetStreamSessionId"),
                    rtMap.GetValueOrDefault(repId, []),
                    rrMap.GetValueOrDefault(repId, []),
                    $"{grp} | {effectivePair} пара | {subj} (уже есть замена, ред. {chain.Count})"));
            }
            else
            {
                if (V(s, "DayOfWeek") != day)
                {
                    continue;
                }

                var wk = V(s, "WeekType");
                if (string.IsNullOrEmpty(parity) || (wk != "BOTH" && wk != parity))
                {
                    continue;
                }

                var grp = groups.GetValueOrDefault(gid, gid);
                var subj = subjects.GetValueOrDefault(V(s, "SubjectId"), "");
                list.Add(new SourceCandidate(
                    sid,
                    "",
                    1,
                    gid,
                    V(s, "SubgroupId"),
                    V(s, "PairNumber"),
                    V(s, "SubjectId"),
                    V(s, "LessonTypeId"),
                    V(s, "IsStream") == "true",
                    V(s, "StreamSessionId"),
                    stMap.GetValueOrDefault(sid, []),
                    srMap.GetValueOrDefault(sid, []),
                    $"{grp} | {V(s, "PairNumber")} пара | {subj}"));
            }
        }

        foreach (var item in list.OrderBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase))
        {
            _candidateBox.Items.Add(item);
        }

        if (_candidateBox.Items.Count > 0)
        {
            _candidateBox.SelectedIndex = 0;
        }

        OnCandidateSelected();
    }

    private void OnCandidateSelected()
    {
        if (_candidateBox.SelectedItem is not SourceCandidate cand)
        {
            RefreshRecommendationsAndLists();
            return;
        }

        SelectById(_sourcePairBox, cand.PairNumber);
        SelectById(_targetPairBox, cand.PairNumber);
        SelectById(_targetSubjectBox, cand.SubjectId);
        SelectById(_targetLessonTypeBox, cand.LessonTypeId);
        _targetStreamCheck.Checked = cand.IsStream;
        _targetStreamIdBox.Text = cand.StreamId;

        var teachersToCheck = _presetTeacherId is not null ? new[] { _presetTeacherId } : cand.TeacherIds.Take(MaxResourcesPerLesson).ToArray();
        var roomsToCheck = _presetRoomId is not null ? new[] { _presetRoomId } : (cand.IsStream ? [] : cand.RoomIds.Take(MaxResourcesPerLesson).ToArray());

        RefreshRecommendationsAndLists(teachersToCheck, roomsToCheck);
        UpdateOperationControls();
    }

    private void OnTargetSubjectChanged()
    {
        var sid = SelectedId(_targetSubjectBox);
        var subj = _package["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == sid);
        if (subj is null)
        {
            return;
        }

        SelectById(_targetLessonTypeBox, V(subj, "LessonTypeId"));
        _targetStreamCheck.Checked = V(subj, "IsStream") == "true";
        UpdateOperationControls();
    }

    private void UpdateOperationControls()
    {
        var kind = SelectedId(_typeBox);
        var isCancel = kind == "CANCEL";
        var isMove = kind == "MOVE";

        _moveSlotLabel.Visible = isMove;
        _moveSlotPanel.Visible = isMove;
        if (!isMove)
        {
            _targetDate.Value = _sourceDate.Value;
            // Не перезаписываем выбранное пользователем значение «без пары».
            // Пара исходного занятия уже выставляется при выборе кандидата.
        }

        var showStreamId = !isCancel && _targetStreamCheck.Checked;
        _targetPairBox.Enabled = !isCancel;
        _targetSubjectBox.Enabled = !isCancel;
        _targetLessonTypeBox.Enabled = !isCancel;
        _targetStreamCheck.Enabled = !isCancel;
        _targetStreamIdLabel.Visible = showStreamId;
        _targetStreamIdBox.Visible = showStreamId;
        _targetStreamIdBox.Enabled = showStreamId;
        _secondGroupBox.Enabled = !isCancel && _adjacentSnapshot.AdjacentLessons.Count > 0;
        _teachersList.Enabled = !isCancel;
        _roomsList.Enabled = !isCancel && !_targetStreamCheck.Checked;
        _pickRecommendedBtn.Visible = !isCancel && _adjacentSnapshot.RecommendedTeachers.Any(x => !x.IsBusyAtTargetSlot);

        if (_targetStreamCheck.Checked)
        {
            if (!isCancel && string.IsNullOrWhiteSpace(_targetStreamIdBox.Text))
            {
                var sid = SelectedId(_targetSubjectBox);
                var subj = _package["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == sid);
                var tag = subj is null ? "STREAM" : V(subj, "ShortName");
                _targetStreamIdBox.Text = $"STR-{_targetDate.Value:yyyyMMdd}-{SelectedId(_targetPairBox)}-{tag}";
            }

            _suppressCheckGuard = true;
            try
            {
                for (var i = 0; i < _roomsList.Items.Count; i++)
                {
                    _roomsList.SetItemChecked(i, false);
                }
            }
            finally
            {
                _suppressCheckGuard = false;
            }
        }
    }

    private Dictionary<string, List<Dictionary<string, string>>>? BuildCandidatePackage(out string? quickError)
    {
        quickError = null;
        if (_candidateBox.SelectedItem is not SourceCandidate cand)
        {
            quickError = "На выбранную дату нет подходящего исходного занятия.";
            return null;
        }

        var kind = SelectedId(_typeBox);
        var srcIso = DateOnly.FromDateTime(_sourceDate.Value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var tgtIso = DateOnly.FromDateTime(_targetDate.Value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var tgtPair = SelectedId(_targetPairBox);
        var selectedSourcePair = SelectedId(_sourcePairBox);
        var candidate = ClonePackage(_package);

        var secondAdj = kind != "CANCEL" ? _secondGroupBox.SelectedItem as AdjacentGroupLessonCandidate : null;
        var baseComment = _commentBox.Text.Trim();
        var recordedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        var mergeKey = secondAdj is not null && !_targetStreamCheck.Checked
            ? $"[Совм.2гр:{Guid.NewGuid().ToString("N")[..6]}]"
            : "";

        string CommentFor(string extra = "")
        {
            var parts = new[] { baseComment, mergeKey, extra }.Where(x => !string.IsNullOrWhiteSpace(x));
            return string.Join(" | ", parts);
        }

        void AddReplacementRecord(
            string repId,
            string rootScheduleId,
            string previousReplacementId,
            int revisionNumber,
            string changeType,
            string sDate,
            string sPair,
            string groupId,
            string subgroupId,
            string comment)
        {
            candidate["Replacements"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ReplacementId"] = repId,
                ["RootScheduleId"] = rootScheduleId,
                ["PreviousReplacementId"] = previousReplacementId,
                ["RevisionNumber"] = revisionNumber.ToString(CultureInfo.InvariantCulture),
                ["ChangeType"] = changeType,
                ["SourceDate"] = sDate,
                ["SourcePairNumber"] = sPair,
                ["GroupId"] = groupId,
                ["SubgroupId"] = subgroupId,
                ["TargetDate"] = changeType == "CANCEL" ? "" : tgtIso,
                ["TargetPairNumber"] = changeType == "CANCEL" ? "" : tgtPair,
                ["TargetSubjectId"] = changeType == "CANCEL" ? "" : SelectedId(_targetSubjectBox),
                ["TargetLessonTypeId"] = changeType == "CANCEL" ? "" : SelectedId(_targetLessonTypeBox),
                ["TargetIsStream"] = changeType == "CANCEL" ? "" : (_targetStreamCheck.Checked ? "true" : "false"),
                ["TargetStreamSessionId"] = changeType == "CANCEL" || !_targetStreamCheck.Checked ? "" : _targetStreamIdBox.Text.Trim(),
                ["Comment"] = comment,
                ["RecordedAt"] = recordedAt
            });

            if (changeType == "CANCEL")
            {
                return;
            }

            var tIdx = 0;
            foreach (Item item in _teachersList.CheckedItems)
            {
                candidate["ReplacementTeachers"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["ReplacementId"] = repId,
                    ["TeacherId"] = item.Id,
                    ["Sequence"] = (tIdx++).ToString(CultureInfo.InvariantCulture)
                });
            }

            if (!_targetStreamCheck.Checked)
            {
                var rIdx = 0;
                foreach (Item item in _roomsList.CheckedItems)
                {
                    candidate["ReplacementRooms"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["ReplacementId"] = repId,
                        ["RoomId"] = item.Id,
                        ["Sequence"] = (rIdx++).ToString(CultureInfo.InvariantCulture)
                    });
                }
            }
        }

        var repId1 = Guid.NewGuid().ToString("D");
        AddReplacementRecord(
            repId1,
            cand.RootScheduleId,
            cand.PreviousReplacementId,
            cand.NextRevision,
            kind,
            srcIso,
            selectedSourcePair,
            cand.GroupId,
            cand.SubgroupId,
            secondAdj is not null ? CommentFor($"Совместно с {secondAdj.GroupName}") : baseComment);

        if (secondAdj is not null)
        {
            var repId2 = Guid.NewGuid().ToString("D");
            var adjKind = (kind == "MOVE" || secondAdj.PairNumber != tgtPair || srcIso != tgtIso) ? "MOVE" : "CHANGE";
            AddReplacementRecord(
                repId2,
                secondAdj.RootScheduleId,
                secondAdj.PreviousReplacementId,
                secondAdj.NextRevision,
                adjKind,
                srcIso,
                selectedSourcePair,
                secondAdj.GroupId,
                secondAdj.SubgroupId,
                CommentFor($"Совместно с осн. группой"));
        }

        return candidate;
    }

    private void UpdateValidationBanner()
    {
        if (_initializing)
        {
            return;
        }

        var candidate = BuildCandidatePackage(out var quickError);
        if (candidate is null)
        {
            _validationLabel.BackColor = UiTheme.ErrorBg;
            _validationLabel.ForeColor = UiTheme.ErrorFg;
            _validationLabel.Text = quickError ?? "Не выбрано исходное занятие.";
            return;
        }

        var errors = PackageValidator.Validate(candidate)
            .Where(x => x.Severity == ValidationSeverity.Error
                        && x.Table is "Replacements" or "ReplacementTeachers" or "ReplacementRooms" or "Manifest")
            .ToList();
        if (errors.Count > 0)
        {
            _validationLabel.BackColor = UiTheme.ErrorBg;
            _validationLabel.ForeColor = UiTheme.ErrorFg;
            _validationLabel.Text = string.Join(" | ", errors.Take(2).Select(x => x.Message));
            return;
        }

        var notes = new List<string>();
        var kind = SelectedId(_typeBox);
        var hasSecond = kind != "CANCEL" && _secondGroupBox.SelectedItem is AdjacentGroupLessonCandidate;
        var tCount = _teachersList.CheckedItems.Count;
        var rCount = _targetStreamCheck.Checked ? 0 : _roomsList.CheckedItems.Count;

        if (_candidateBox.SelectedItem is SourceCandidate cand && cand.NextRevision > 1)
        {
            notes.Add($"будет создана редакция {cand.NextRevision} поверх текущей замены");
        }

        if (hasSecond)
        {
            notes.Add("совмещение 2 смежных групп");
        }

        if (kind != "CANCEL" && (tCount == MaxResourcesPerLesson || rCount == MaxResourcesPerLesson))
        {
            notes.Add("режим подгрупп (2 преподавателя/аудитории)");
        }

        if (notes.Count > 0)
        {
            _validationLabel.BackColor = UiTheme.WarningBg;
            _validationLabel.ForeColor = UiTheme.WarningFg;
            _validationLabel.Text = "Предупреждение: " + string.Join("; ", notes) + ".";
            return;
        }

        _validationLabel.BackColor = UiTheme.AllowedBg;
        _validationLabel.ForeColor = UiTheme.AllowedFg;
        _validationLabel.Text = "Готово к применению: конфликтов и незаполненных полей не обнаружено.";
    }

    private void OnApply()
    {
        var candidate = BuildCandidatePackage(out var quickError);
        if (candidate is null)
        {
            UpdateValidationBanner();
            return;
        }

        var errors = PackageValidator.Validate(candidate).Where(x => x.Severity == ValidationSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            _validationLabel.BackColor = UiTheme.ErrorBg;
            _validationLabel.ForeColor = UiTheme.ErrorFg;
            _validationLabel.Text = string.Join(" | ", errors.Take(3).Select(x => x.Message));
            MessageBox.Show(this, string.Join("\n", errors.Take(4).Select(x => "• " + x.Message)), "Проверка замены", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var kind = SelectedId(_typeBox);
        var warnings = new List<string>();
        if (_candidateBox.SelectedItem is SourceCandidate cand && cand.NextRevision > 1)
        {
            warnings.Add($"• Для этого занятия уже есть замена на эту дату — будет создана новая редакция #{cand.NextRevision}.");
        }

        if (kind != "CANCEL" && string.IsNullOrWhiteSpace(SelectedId(_targetPairBox)))
        {
            warnings.Add("• Итоговое занятие будет без номера пары.");
        }

        if (kind != "CANCEL" && _secondGroupBox.SelectedItem is AdjacentGroupLessonCandidate adj)
        {
            warnings.Add($"• Замена оформляется СРАЗУ ДЛЯ ДВУХ ГРУПП ({adj.GroupName} присоединяется к занятию).");
        }

        var tCount = _teachersList.CheckedItems.Count;
        var rCount = _targetStreamCheck.Checked ? 0 : _roomsList.CheckedItems.Count;
        if (kind != "CANCEL" && tCount == MaxResourcesPerLesson)
        {
            warnings.Add("• Выбрано 2 преподавателя — подтвердите, что занятие проводится с делением на подгруппы.");
        }

        if (kind != "CANCEL" && rCount == MaxResourcesPerLesson)
        {
            warnings.Add("• Выбрано 2 аудитории — подтвердите, что занятие проводится в двух кабинетах (по подгруппам).");
        }

        if (warnings.Count > 0
            && MessageBox.Show(
                this,
                "Обратите внимание перед применением:\n\n" + string.Join("\n", warnings) + "\n\nПрименить замену?",
                "Подтверждение параметров замены",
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
