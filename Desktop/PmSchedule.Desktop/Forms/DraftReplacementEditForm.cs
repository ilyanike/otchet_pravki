using System.Globalization;
using System.Text.RegularExpressions;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Import;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

/// <summary>
/// Диалог уточнения строки импортированного листа замен перед добавлением в пакет.
/// </summary>
internal sealed class DraftReplacementEditForm : Form
{
    private sealed record RefItem(string Id, string Label, string RawName)
    {
        public override string ToString() => Label;
    }

    private readonly Dictionary<string, List<Dictionary<string, string>>> _package;
    private readonly DraftReplacement _draft;
    private bool _suppressCheckGuard;

    private readonly ComboBox _groupBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _typeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly CheckBox _allDayLessonsCheck = new() { Text = "Показать все пары группы за этот день", AutoSize = true, Margin = new Padding(0, 4, 0, 2) };
    private readonly ComboBox _rootBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _sourcePairBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _targetPairBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly ComboBox _subjectBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
    private readonly CheckBox _streamCheck = new() { Text = "Потоковая замена (без аудитории)", AutoSize = true };
    private readonly TextBox _streamIdBox = new() { Dock = DockStyle.Top, Visible = false };
    private readonly Label _streamIdLabel = new() { Text = "Код потока:", AutoSize = true, Margin = new Padding(0, 6, 8, 4), Visible = false };
    private readonly Label _adjacentHintLabel = new() { AutoSize = true, ForeColor = UiTheme.StreamFg, BackColor = UiTheme.StreamBg, Padding = new Padding(6, 4, 6, 4), Visible = false, Margin = new Padding(0, 4, 0, 2) };

    private readonly CheckedListBox _teachersList = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly CheckedListBox _roomsList = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly TextBox _newTeacherBox = new() { PlaceholderText = "Новый преподаватель...", Dock = DockStyle.Fill };
    private readonly TextBox _newRoomBox = new() { PlaceholderText = "Новая аудитория (например, 301)...", Dock = DockStyle.Fill };
    private readonly Label _statusBanner = new()
    {
        Dock = DockStyle.Bottom,
        AutoSize = false,
        Height = 46,
        Padding = new Padding(12, 4, 12, 4),
        TextAlign = ContentAlignment.MiddleLeft
    };

    public List<Dictionary<string, string>> AddedTeachers { get; } = [];
    public List<Dictionary<string, string>> AddedRooms { get; } = [];

    public DraftReplacementEditForm(
        Dictionary<string, List<Dictionary<string, string>>> package,
        DraftReplacement draft)
    {
        _package = package;
        _draft = draft;

        Text = $"Исправление строки замен ({draft.SourceDate}, {draft.PairNumber} пара)";
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimumSize = new Size(700, 580);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 650);
        Font = new Font("Segoe UI", 9.5F);
        BackColor = UiTheme.SurfaceBg;

        BuildLayout();
        PopulateLookups();
        LoadDraftValues();
    }

    private void BuildLayout()
    {
        var sourceBox = new GroupBox
        {
            Text = "Данные из листа Excel и исходное занятие",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10, 6, 10, 8),
            BackColor = UiTheme.CardBg
        };
        var sourceGrid = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        sourceGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        sourceGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddSourceRow(string caption, Control ctrl)
        {
            var r = sourceGrid.RowCount++;
            sourceGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sourceGrid.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 5, 8, 4) }, 0, r);
            ctrl.Margin = new Padding(0, 2, 0, 2);
            sourceGrid.Controls.Add(ctrl, 1, r);
        }

        var rawSummary = new Label
        {
            AutoSize = true,
            ForeColor = UiTheme.TextMuted,
            Text = $"ВМЕСТО: «{(_draft.InsteadOfText.Length > 0 ? _draft.InsteadOfText : "—")}»   |   ЗАМЕНА: «{_draft.ReplacementText}»   |   Кабинет: «{(_draft.RoomText.Length > 0 ? _draft.RoomText : "—")}»"
        };
        AddSourceRow("Исходный текст:", rawSummary);
        AddSourceRow("Учебная группа:", _groupBox);
        AddSourceRow("Операция:", _typeBox);
        AddSourceRow("Заменяемое занятие:", _rootBox);
        AddSourceRow("Исходная пара:", _sourcePairBox);
        AddSourceRow("", _allDayLessonsCheck);
        sourceBox.Controls.Add(sourceGrid);

        var targetBox = new GroupBox
        {
            Text = "Параметры итогового занятия",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 6, 10, 8),
            BackColor = UiTheme.CardBg
        };
        var targetGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        targetGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        targetGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddTargetRow(string caption, Control ctrl)
        {
            var r = targetGrid.RowCount++;
            targetGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            targetGrid.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 5, 8, 4) }, 0, r);
            ctrl.Margin = new Padding(0, 2, 0, 2);
            targetGrid.Controls.Add(ctrl, 1, r);
        }

        AddTargetRow("Пара замены:", _targetPairBox);
        AddTargetRow("Дисциплина:", _subjectBox);
        AddTargetRow("Формат:", _streamCheck);

        var streamRow = targetGrid.RowCount++;
        targetGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        targetGrid.Controls.Add(_streamIdLabel, 0, streamRow);
        targetGrid.Controls.Add(_streamIdBox, 1, streamRow);

        var addTeacherBtn = new Button { Text = "+", Width = 34, Height = 27, Margin = new Padding(6, 0, 0, 0) };
        UiTheme.StyleButton(addTeacherBtn, UiTone.Info, bold: true);
        addTeacherBtn.Click += (_, _) => QuickAddTeacher();
        var addTeacherRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 6, 8, 0) };
        addTeacherRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        addTeacherRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        addTeacherRow.Controls.Add(_newTeacherBox, 0, 0);
        addTeacherRow.Controls.Add(addTeacherBtn, 1, 0);

        var addRoomBtn = new Button { Text = "+", Width = 34, Height = 27, Margin = new Padding(6, 0, 0, 0) };
        UiTheme.StyleButton(addRoomBtn, UiTone.Info, bold: true);
        addRoomBtn.Click += (_, _) => QuickAddRoom();
        var addRoomRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(8, 6, 0, 0) };
        addRoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        addRoomRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        addRoomRow.Controls.Add(_newRoomBox, 0, 0);
        addRoomRow.Controls.Add(addRoomBtn, 1, 0);

        var listsPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = new Padding(0, 6, 0, 0) };
        listsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        listsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        listsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        listsPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        listsPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        listsPanel.Controls.Add(new Label { Text = "Преподаватели (макс. 2 — подгруппы):", AutoSize = true, Margin = new Padding(0, 0, 8, 4) }, 0, 0);
        listsPanel.Controls.Add(new Label { Text = "Аудитории (макс. 2 — подгруппы):", AutoSize = true, Margin = new Padding(8, 0, 0, 4) }, 1, 0);
        _teachersList.Margin = new Padding(0, 0, 8, 0);
        _roomsList.Margin = new Padding(8, 0, 0, 0);
        listsPanel.Controls.Add(_teachersList, 0, 1);
        listsPanel.Controls.Add(_roomsList, 1, 1);
        listsPanel.Controls.Add(addTeacherRow, 0, 2);
        listsPanel.Controls.Add(addRoomRow, 1, 2);

        var adjRow = targetGrid.RowCount++;
        targetGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        targetGrid.Controls.Add(_adjacentHintLabel, 0, adjRow);
        targetGrid.SetColumnSpan(_adjacentHintLabel, 2);

        var listRow = targetGrid.RowCount++;
        targetGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        targetGrid.Controls.Add(listsPanel, 0, listRow);
        targetGrid.SetColumnSpan(listsPanel, 2);

        targetBox.Controls.Add(targetGrid);

        var content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 6) };
        content.Controls.Add(targetBox);
        content.Controls.Add(sourceBox);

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
        var save = new Button { Text = "Сохранить строку", Width = 160, Height = 30, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(save, UiTone.Primary, bold: true);
        save.Click += (_, _) => OnSave();
        buttons.Controls.AddRange([save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        Controls.Add(content);
        Controls.Add(_statusBanner);
        Controls.Add(buttons);

        _groupBox.SelectedIndexChanged += (_, _) => { ReloadRootCandidates(); UpdateStatusBanner(); };
        _allDayLessonsCheck.CheckedChanged += (_, _) => ReloadRootCandidates();
        _typeBox.SelectedIndexChanged += (_, _) => { UpdateOperationState(); UpdateStatusBanner(); };
        _rootBox.SelectedIndexChanged += (_, _) =>
        {
            if (_rootBox.SelectedItem is SourceLessonChoice choice) SelectById(_sourcePairBox, choice.PairNumber);
            ReloadOccupancyLists();
            UpdateStatusBanner();
        };
        _subjectBox.SelectedIndexChanged += (_, _) => { OnSubjectChanged(); ReloadOccupancyLists(); UpdateStatusBanner(); };
        _streamCheck.CheckedChanged += (_, _) => { UpdateOperationState(); UpdateStatusBanner(); };
        _streamIdBox.TextChanged += (_, _) => UpdateStatusBanner();
        _teachersList.ItemCheck += (_, e) =>
        {
            if (!_suppressCheckGuard && e.NewValue == CheckState.Checked && _teachersList.CheckedItems.Count >= 2)
            {
                e.NewValue = CheckState.Unchecked;
                _statusBanner.BackColor = UiTheme.ErrorBg;
                _statusBanner.ForeColor = UiTheme.ErrorFg;
                _statusBanner.Text = "Можно выбрать максимум 2 преподавателей (режим подгруппы).";
                return;
            }

            if (IsHandleCreated) BeginInvoke(UpdateStatusBanner);
        };
        _roomsList.ItemCheck += (_, e) =>
        {
            if (!_suppressCheckGuard && e.NewValue == CheckState.Checked && _roomsList.CheckedItems.Count >= 2)
            {
                e.NewValue = CheckState.Unchecked;
                _statusBanner.BackColor = UiTheme.ErrorBg;
                _statusBanner.ForeColor = UiTheme.ErrorFg;
                _statusBanner.Text = "Можно выбрать максимум 2 аудитории (режим подгруппы).";
                return;
            }

            if (IsHandleCreated) BeginInvoke(UpdateStatusBanner);
        };
    }

    private void PopulateLookups()
    {
        foreach (var box in new[] { _sourcePairBox, _targetPairBox })
        {
            box.Items.Add(new RefItem("", "— без пары —", ""));
            for (var pair = 0; pair <= 5; pair++)
            {
                var id = pair.ToString(CultureInfo.InvariantCulture);
                box.Items.Add(new RefItem(id, $"{pair} пара", id));
            }
            box.SelectedIndex = 0;
        }
        foreach (var g in _package["Groups"].OrderBy(x => V(x, "ShortName"), StringComparer.CurrentCultureIgnoreCase))
        {
            _groupBox.Items.Add(new RefItem(V(g, "GroupId"), V(g, "ShortName"), V(g, "ShortName")));
        }

        _typeBox.Items.AddRange(
        [
            new RefItem("CHANGE", "Замена в этом слоте", "CHANGE"),
            new RefItem("CANCEL", "Отмена занятия", "CANCEL")
        ]);

        foreach (var s in _package["Subjects"].OrderBy(x => V(x, "ShortName"), StringComparer.CurrentCultureIgnoreCase))
        {
            var shortName = V(s, "ShortName");
            var fullName = V(s, "FullName");
            var label = string.Equals(shortName, fullName, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(fullName)
                ? shortName
                : $"{shortName} — {fullName}";
            _subjectBox.Items.Add(new RefItem(V(s, "SubjectId"), label, shortName));
        }
    }

    private void LoadDraftValues()
    {
        SelectById(_groupBox, _draft.GroupId);
        if (_groupBox.SelectedIndex < 0 && _groupBox.Items.Count > 0)
        {
            _groupBox.SelectedIndex = 0;
        }

        SelectById(_typeBox, _draft.ChangeType == "CANCEL" ? "CANCEL" : "CHANGE");
        SelectById(_sourcePairBox, _draft.PairNumber);
        SelectById(_targetPairBox, _draft.TargetPairNumber);
        ReloadRootCandidates();

        if (_rootBox.SelectedIndex < 0 && _rootBox.Items.Count == 0 && !_allDayLessonsCheck.Checked)
        {
            _allDayLessonsCheck.Checked = true;
            ReloadRootCandidates();
        }

        SelectById(_subjectBox, _draft.TargetSubjectId);
        _streamCheck.Checked = _draft.TargetIsStream == "true";
        _streamIdBox.Text = _draft.TargetStreamSessionId;

        ReloadOccupancyLists(_draft.TargetTeacherIds, _draft.TargetRoomIds);
        UpdateOperationState();
        UpdateStatusBanner();
    }

    private void ReloadRootCandidates()
    {
        var groupId = SelectedId(_groupBox);
        var pairFilter = _allDayLessonsCheck.Checked ? null : _draft.PairNumber;
        var prevSelected = (_rootBox.SelectedItem as SourceLessonChoice)?.ScheduleId ?? _draft.RootScheduleId;

        _rootBox.Items.Clear();
        var choices = ReplacementSheetImporter.FindSourceCandidates(_package, _draft.SourceDate, groupId, pairFilter);
        foreach (var c in choices)
        {
            _rootBox.Items.Add(c);
        }

        for (var i = 0; i < _rootBox.Items.Count; i++)
        {
            if (_rootBox.Items[i] is SourceLessonChoice ch && ch.ScheduleId == prevSelected)
            {
                _rootBox.SelectedIndex = i;
                break;
            }
        }

        if (_rootBox.SelectedIndex < 0 && _rootBox.Items.Count == 1)
        {
            _rootBox.SelectedIndex = 0;
        }
    }

    private void ReloadOccupancyLists(IEnumerable<string>? presetTeachers = null, IEnumerable<string>? presetRooms = null)
    {
        var selectedTeachers = (presetTeachers ?? _teachersList.CheckedItems.Cast<RefItem>().Select(x => x.Id))
            .ToHashSet(StringComparer.Ordinal);
        var selectedRooms = (presetRooms ?? _roomsList.CheckedItems.Cast<RefItem>().Select(x => x.Id))
            .ToHashSet(StringComparer.Ordinal);

        var excludeRoot = (_rootBox.SelectedItem as SourceLessonChoice)?.ScheduleId ?? _draft.RootScheduleId;
        SlotOccupancySnapshot? occ = null;
        if (DateOnly.TryParseExact(_draft.SourceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            var effPair = (_rootBox.SelectedItem as SourceLessonChoice)?.PairNumber ?? _draft.PairNumber;
            occ = AvailabilityService.GetDatePairOccupancy(WithAddedPackage(), date, effPair, excludeRoot);
        }

        _suppressCheckGuard = true;
        try
        {
            var pkgWithAdded = WithAddedPackage();
            var recommendedTeachers = new Dictionary<string, AdjacentTeacherRecommendation>(StringComparer.Ordinal);
            if (occ is not null && DateOnly.TryParseExact(_draft.SourceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var recDate))
            {
                var effPair = (_rootBox.SelectedItem as SourceLessonChoice)?.PairNumber ?? _draft.PairNumber;
                var rec = AvailabilityService.GetAdjacentGroupRecommendations(
                    pkgWithAdded,
                    recDate,
                    effPair,
                    SelectedId(_subjectBox),
                    excludeRoot,
                    SelectedId(_groupBox),
                    effPair,
                    occ);
                foreach (var rt in rec.RecommendedTeachers)
                {
                    recommendedTeachers[rt.TeacherId] = rt;
                }

                if (rec.RecommendedTeachers.Count > 0)
                {
                    var freeRecs = rec.RecommendedTeachers.Where(x => !x.IsBusyAtTargetSlot)
                        .Select(x => $"{x.TeacherName} (ведёт у {x.AdjacentGroupsLabel})").ToArray();
                    _adjacentHintLabel.Text = freeRecs.Length > 0
                        ? "Рекомендация по смежным группам (свободны): " + string.Join("; ", freeRecs.Take(3))
                        : "Смежные группы по предмету ведут (сейчас заняты): " + string.Join("; ", rec.RecommendedTeachers.Take(3).Select(x => x.TeacherName));
                    _adjacentHintLabel.Visible = true;
                }
                else
                {
                    _adjacentHintLabel.Visible = false;
                }
            }
            else
            {
                _adjacentHintLabel.Visible = false;
            }

            _teachersList.BeginUpdate();
            _teachersList.Items.Clear();
            foreach (var t in _package["Teachers"].Concat(AddedTeachers)
                         .OrderBy(x =>
                         {
                             var id = V(x, "TeacherId");
                             if (recommendedTeachers.TryGetValue(id, out var r) && !r.IsBusyAtTargetSlot) return 0;
                             return occ is not null && occ.BusyTeachers.ContainsKey(id) ? 2 : 1;
                         })
                         .ThenBy(x => V(x, "DisplayName"), StringComparer.CurrentCultureIgnoreCase))
            {
                var id = V(t, "TeacherId");
                var raw = V(t, "DisplayName");
                string label;
                if (occ is not null && occ.BusyTeachers.TryGetValue(id, out var busyInfo))
                {
                    label = $"{raw} [Занят: {busyInfo}]";
                }
                else if (recommendedTeachers.TryGetValue(id, out var rt) && !rt.IsBusyAtTargetSlot)
                {
                    label = $"★ {raw} [Свободен — ведёт у {rt.AdjacentGroupsLabel}]";
                }
                else
                {
                    label = $"{raw} [Свободен]";
                }

                var idx = _teachersList.Items.Add(new RefItem(id, label, raw));
                if (selectedTeachers.Contains(id) && _teachersList.CheckedItems.Count < 2)
                {
                    _teachersList.SetItemChecked(idx, true);
                }
            }
            _teachersList.EndUpdate();

            _roomsList.BeginUpdate();
            _roomsList.Items.Clear();
            foreach (var r in _package["Rooms"].Concat(AddedRooms)
                         .OrderBy(x => occ is not null && occ.BusyRooms.ContainsKey(V(x, "RoomId")) ? 1 : 0)
                         .ThenBy(x => V(x, "OriginalName"), StringComparer.CurrentCultureIgnoreCase))
            {
                var id = V(r, "RoomId");
                var raw = V(r, "OriginalName");
                var building = V(r, "Building");
                var baseName = string.IsNullOrWhiteSpace(building) ? raw : $"{raw} ({building})";
                var label = occ is not null && occ.BusyRooms.TryGetValue(id, out var busyInfo)
                    ? $"{baseName} [Занята: {busyInfo}]"
                    : $"{baseName} [Свободна]";
                var idx = _roomsList.Items.Add(new RefItem(id, label, raw));
                if (selectedRooms.Contains(id) && _roomsList.CheckedItems.Count < 2)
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

    private void OnSubjectChanged()
    {
        var sid = SelectedId(_subjectBox);
        var subj = _package["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == sid);
        if (subj is null)
        {
            return;
        }

        _streamCheck.Checked = V(subj, "IsStream") == "true";
        UpdateOperationState();
    }

    private void UpdateOperationState()
    {
        var isCancel = SelectedId(_typeBox) == "CANCEL";
        var isStream = _streamCheck.Checked;
        _subjectBox.Enabled = !isCancel;
        _streamCheck.Enabled = !isCancel;
        _teachersList.Enabled = !isCancel;
        _newTeacherBox.Enabled = !isCancel;
        _roomsList.Enabled = !isCancel && !isStream;
        _newRoomBox.Enabled = !isCancel && !isStream;

        var showStream = !isCancel && isStream;
        _streamIdLabel.Visible = showStream;
        _streamIdBox.Visible = showStream;
        if (showStream && string.IsNullOrWhiteSpace(_streamIdBox.Text))
        {
            var subj = (_subjectBox.SelectedItem as RefItem)?.RawName ?? "STREAM";
            _streamIdBox.Text = $"STR-REP-{_draft.SourceDate}-{_draft.PairNumber}-{subj}";
        }
    }

    private void UpdateStatusBanner()
    {
        var preview = BuildPreviewDraft();
        if (!ReplacementSheetImporter.EvaluateReadiness(preview, WithAddedPackage(), out var blockingReason))
        {
            _statusBanner.BackColor = UiTheme.ErrorBg;
            _statusBanner.ForeColor = UiTheme.ErrorFg;
            _statusBanner.Text = $"Не готово: {blockingReason}";
            return;
        }

        if (preview.ChangeType != "CANCEL"
            && (preview.TargetTeacherIds.Count == 2 || (preview.TargetIsStream != "true" && preview.TargetRoomIds.Count == 2)))
        {
            _statusBanner.BackColor = UiTheme.WarningBg;
            _statusBanner.ForeColor = UiTheme.WarningFg;
            _statusBanner.Text = $"Внимание (подгруппа): выбрано {preview.TargetTeacherIds.Count} преп. и {preview.TargetRoomIds.Count} ауд. Проверьте деление на подгруппы.";
            return;
        }

        _statusBanner.BackColor = UiTheme.AllowedBg;
        _statusBanner.ForeColor = UiTheme.AllowedFg;
        _statusBanner.Text = "Строка готова к добавлению в расписание замен.";
    }

    private DraftReplacement BuildPreviewDraft()
    {
        var groupItem = _groupBox.SelectedItem as RefItem;
        var rootChoice = _rootBox.SelectedItem as SourceLessonChoice;
        var subjId = SelectedId(_subjectBox);
        var subjRow = _package["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == subjId);

        return new DraftReplacement
        {
            DraftId = _draft.DraftId,
            Sheet = _draft.Sheet,
            RowNumber = _draft.RowNumber,
            SourceDate = _draft.SourceDate,
            PairNumber = SelectedId(_sourcePairBox),
            TargetPairNumber = SelectedId(_targetPairBox),
            GroupId = groupItem?.Id ?? "",
            GroupName = groupItem?.RawName ?? _draft.GroupName,
            GroupInherited = false,
            ParityMissing = _draft.ParityMissing,
            InsteadOfText = _draft.InsteadOfText,
            ReplacementText = _draft.ReplacementText,
            RoomText = _draft.RoomText,
            ChangeType = SelectedId(_typeBox),
            RootScheduleId = rootChoice?.ScheduleId ?? "",
            SubgroupId = rootChoice?.SubgroupId ?? "",
            TargetSubjectId = subjId,
            TargetLessonTypeId = subjRow is null ? "" : V(subjRow, "LessonTypeId"),
            TargetIsStream = _streamCheck.Checked ? "true" : "false",
            TargetStreamSessionId = _streamCheck.Checked ? _streamIdBox.Text.Trim() : "",
            TargetTeacherIds = _teachersList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList(),
            TargetRoomIds = _streamCheck.Checked ? [] : _roomsList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList()
        };
    }

    private void OnSave()
    {
        var preview = BuildPreviewDraft();
        if (!ReplacementSheetImporter.EvaluateReadiness(preview, WithAddedPackage(), out var blockingReason))
        {
            MessageBox.Show(this, $"Строку нельзя сохранить, пока есть незаполненные или ошибочные поля:\n\n{blockingReason}", "Исправление строки замены", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (preview.ChangeType != "CANCEL"
            && (preview.TargetTeacherIds.Count == 2 || (preview.TargetIsStream != "true" && preview.TargetRoomIds.Count == 2))
            && MessageBox.Show(
                this,
                $"Внимание! Выбрано {preview.TargetTeacherIds.Count} преп. и {preview.TargetRoomIds.Count} ауд. — это замена на подгруппы.\n\nСохранить строку с этими параметрами?",
                "Подтверждение подгрупповой замены",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        ReplacementSheetImporter.ResolveExistingChain(
            preview.RootScheduleId,
            preview.SourceDate,
            preview.PairNumber,
            WithAddedPackage(),
            out var prevRepId,
            out var revNum,
            out _);

        _draft.GroupId = preview.GroupId;
        _draft.GroupName = preview.GroupName;
        _draft.GroupInherited = false;
        _draft.PairNumber = preview.PairNumber;
        _draft.TargetPairNumber = preview.TargetPairNumber;
        _draft.ChangeType = preview.ChangeType;
        _draft.RootScheduleId = preview.RootScheduleId;
        _draft.SubgroupId = preview.SubgroupId;
        _draft.PreviousReplacementId = prevRepId;
        _draft.RevisionNumber = revNum.ToString(CultureInfo.InvariantCulture);
        _draft.TargetSubjectId = preview.TargetSubjectId;
        _draft.TargetLessonTypeId = preview.TargetLessonTypeId;
        _draft.TargetIsStream = preview.TargetIsStream;
        _draft.TargetStreamSessionId = preview.TargetStreamSessionId;
        _draft.TargetTeacherIds = preview.TargetTeacherIds;
        _draft.TargetRoomIds = preview.TargetRoomIds;
        _draft.Confirmed = true;
        ReplacementSheetImporter.RecomputeWarning(_draft, WithAddedPackage());

        DialogResult = DialogResult.OK;
        Close();
    }

    private void QuickAddTeacher()
    {
        var name = _newTeacherBox.Text.Trim();
        if (name.Length == 0)
        {
            return;
        }

        var all = _package["Teachers"].Concat(AddedTeachers).ToList();
        var existing = all.FirstOrDefault(x => string.Equals(V(x, "DisplayName"), name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            var cur = _teachersList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList();
            if (!cur.Contains(V(existing, "TeacherId"), StringComparer.Ordinal) && cur.Count < 2)
                cur.Add(V(existing, "TeacherId"));
            ReloadOccupancyLists(cur, null);
            _newTeacherBox.Clear();
            UpdateStatusBanner();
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
        var nextTeachers = _teachersList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList();
        if (nextTeachers.Count < 2) nextTeachers.Add(id);
        ReloadOccupancyLists(nextTeachers, null);
        _newTeacherBox.Clear();
        UpdateStatusBanner();
    }

    private void QuickAddRoom()
    {
        var raw = Regex.Replace(_newRoomBox.Text.Trim(), @"^каб\.?\s*", "", RegexOptions.IgnoreCase).Trim();
        if (raw.Length == 0)
        {
            return;
        }

        var all = _package["Rooms"].Concat(AddedRooms).ToList();
        var existing = all.FirstOrDefault(x => string.Equals(V(x, "OriginalName"), raw, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            var cur = _roomsList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList();
            if (!cur.Contains(V(existing, "RoomId"), StringComparer.Ordinal) && cur.Count < 2)
                cur.Add(V(existing, "RoomId"));
            ReloadOccupancyLists(null, cur);
            _newRoomBox.Clear();
            UpdateStatusBanner();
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
        var nextRooms = _roomsList.CheckedItems.Cast<RefItem>().Select(x => x.Id).ToList();
        if (nextRooms.Count < 2) nextRooms.Add(id);
        ReloadOccupancyLists(null, nextRooms);
        _newRoomBox.Clear();
        UpdateStatusBanner();
    }

    private Dictionary<string, List<Dictionary<string, string>>> WithAddedPackage()
    {
        var copy = _package.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
        if (AddedTeachers.Count > 0)
        {
            copy["Teachers"] = _package["Teachers"].Concat(AddedTeachers).ToList();
        }

        if (AddedRooms.Count > 0)
        {
            copy["Rooms"] = _package["Rooms"].Concat(AddedRooms).ToList();
        }

        return copy;
    }

    private static string SelectedId(ComboBox box) => (box.SelectedItem as RefItem)?.Id ?? "";

    private static void SelectById(ComboBox box, string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is RefItem item && item.Id == id)
            {
                box.SelectedIndex = i;
                return;
            }
        }
    }

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();
}
