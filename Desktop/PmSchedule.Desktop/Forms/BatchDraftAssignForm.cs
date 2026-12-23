using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Import;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop.Forms;

/// <summary>
/// Построчное назначение РАЗНЫХ преподавателей (макс. 2), аудиторий (макс. 2) и формата потока
/// сразу для нескольких выбранных конфликтующих или незаполненных строк импорта,
/// с быстрым групповым заполнением отмеченного диапазона строк.
/// </summary>
internal sealed class BatchDraftAssignForm : Form
{
    internal sealed record RowAssignment(
        DraftLesson Lesson,
        bool IsStream,
        List<string> TeacherIds,
        List<string> TeacherNames,
        List<string> RoomIds,
        List<string> RoomNames);

    private sealed record BatchChoice(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private const string KeepValueId = "__KEEP__";
    private const string ClearValueId = "__CLEAR__";

    private readonly Dictionary<string, List<Dictionary<string, string>>> _package;
    private readonly ImportDraft _draft;
    private readonly IReadOnlyList<DraftLesson> _lessons;
    private readonly Dictionary<(string Day, string Week, string Pair), SlotOccupancySnapshot> _slotCache = new();
    private readonly Dictionary<string, string> _issueMap;

    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
        EditMode = DataGridViewEditMode.EditOnEnter,
        SelectionMode = DataGridViewSelectionMode.CellSelect,
        MultiSelect = true,
        RowHeadersVisible = true,
        RowHeadersWidth = 44
    };

    private readonly TextBox _newTeacherBox = new() { Width = 195, PlaceholderText = "Новый преподаватель..." };
    private readonly TextBox _newRoomBox = new() { Width = 165, PlaceholderText = "Новая аудитория..." };
    private readonly ComboBox _batchTeacherBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 215, DropDownWidth = 360 };
    private readonly ComboBox _batchRoomBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165, DropDownWidth = 280 };
    private readonly ComboBox _batchStreamBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 135 };
    private readonly Label _pickCountLabel = new() { AutoSize = true, Margin = new Padding(8, 6, 4, 0), ForeColor = UiTheme.TextMuted };
    private readonly CheckBox _autoConfirmCheck = new() { Text = "Автоматически подтвердить строки без конфликтов", AutoSize = true, Checked = true, Margin = new Padding(0, 7, 12, 0) };
    private readonly Label _bannerLabel = new()
    {
        Dock = DockStyle.Fill,
        AutoSize = false,
        Height = 42,
        Padding = new Padding(12, 4, 12, 4),
        TextAlign = ContentAlignment.MiddleLeft
    };

    private bool _suppressCellEvents;

    public List<Dictionary<string, string>> AddedTeachers { get; } = [];
    public List<Dictionary<string, string>> AddedRooms { get; } = [];
    public List<RowAssignment> Assignments { get; private set; } = [];
    public bool AutoConfirm => _autoConfirmCheck.Checked;

    public BatchDraftAssignForm(
        Dictionary<string, List<Dictionary<string, string>>> package,
        ImportDraft draft,
        IReadOnlyList<DraftLesson> lessons)
    {
        _package = package;
        _draft = draft;
        _lessons = lessons;
        _issueMap = draft.Issues
            .Where(x => x.DraftId.Length > 0 && x.Severity == "ERROR")
            .GroupBy(x => x.DraftId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => string.Join("; ", g.Select(x => x.Message).Distinct().Take(2)), StringComparer.Ordinal);

        Text = $"Назначение по строкам (выбрано занятий: {lessons.Count})";
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1360, 760);
        MinimumSize = new Size(Math.Min(1040, area.Width - 40), Math.Min(600, area.Height - 40));
        ClientSize = new Size(Math.Min(1340, area.Width - 60), Math.Min(740, area.Height - 60));
        Font = new Font("Segoe UI", 9.5F);
        BackColor = UiTheme.SurfaceBg;

        BuildLayout();
        RefreshBatchDropdowns();
        PopulateRows();
        RecomputeRowStates();
        UpdatePickCounter();
    }

    private void BuildLayout()
    {
        var topHint = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Padding = new Padding(12, 8, 12, 6),
            BackColor = UiTheme.CardBg,
            ForeColor = UiTheme.TextPrimary,
            Margin = new Padding(0),
            Text = "Назначьте каждой строке СВОЕГО преподавателя (макс. 2 — только подгруппа), аудиторию (макс. 2 — только подгруппа) или поток ЭИОС. Чтобы быстро заполнить сразу несколько строк подряд — отметьте их галочкой «Выбрать» (или выделите через Shift) и нажмите «Применить к отмеченным»."
        };

        var quickBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(10, 6, 10, 4),
            Margin = new Padding(0),
            BackColor = UiTheme.SurfaceBg
        };
        var addTeacherBtn = new Button { Text = "+ Добавить преподавателя", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(addTeacherBtn, UiTone.Info, bold: true);
        addTeacherBtn.Click += (_, _) => QuickAddTeacher();

        var addRoomBtn = new Button { Text = "+ Добавить аудиторию", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(addRoomBtn, UiTone.Info, bold: true);
        addRoomBtn.Click += (_, _) => QuickAddRoom();

        quickBar.Controls.AddRange(
        [
            new Label { Text = "Быстро добавить в справочник:", AutoSize = true, Margin = new Padding(0, 6, 8, 0), Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) },
            _newTeacherBox, addTeacherBtn,
            new Label { Text = "  ", AutoSize = true },
            _newRoomBox, addRoomBtn
        ]);

        var batchBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(10, 5, 10, 6),
            Margin = new Padding(0),
            BackColor = UiTheme.CardBg
        };

        var markAllBtn = new Button { Text = "Отметить все", AutoSize = true, Height = 27 };
        UiTheme.StyleButton(markAllBtn, UiTone.Neutral);
        markAllBtn.Click += (_, _) => SetAllPicked(true);

        var clearPickBtn = new Button { Text = "Снять", AutoSize = true, Height = 27 };
        UiTheme.StyleButton(clearPickBtn, UiTone.Neutral);
        clearPickBtn.Click += (_, _) => SetAllPicked(false);

        var markSelectedBtn = new Button { Text = "Отметить выделенные (Shift)", AutoSize = true, Height = 27 };
        UiTheme.StyleButton(markSelectedBtn, UiTone.Neutral);
        markSelectedBtn.Click += (_, _) => CheckSelectedGridRows();

        _batchStreamBox.Items.AddRange(
        [
            new BatchChoice(KeepValueId, "— не менять —"),
            new BatchChoice("false", "Очное (с ауд.)"),
            new BatchChoice("true", "Поток ЭИОС")
        ]);
        _batchStreamBox.SelectedIndex = 0;

        var applyBatchBtn = new Button { Text = "Применить к отмеченным", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(applyBatchBtn, UiTone.Info, bold: true);
        applyBatchBtn.Click += (_, _) => ApplyBatchToPickedRows();

        var copyCurrentBtn = new Button { Text = "Взять из активной строки", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(copyCurrentBtn, UiTone.Neutral);
        copyCurrentBtn.Click += (_, _) => CopyCurrentRowToPicked();

        batchBar.Controls.AddRange(
        [
            new Label { Text = "Массово для отмеченных:", AutoSize = true, Margin = new Padding(0, 6, 6, 0), Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) },
            markAllBtn, clearPickBtn, markSelectedBtn,
            new Label { Text = "Преп.:", AutoSize = true, Margin = new Padding(8, 6, 3, 0) }, _batchTeacherBox,
            new Label { Text = "Ауд.:", AutoSize = true, Margin = new Padding(6, 6, 3, 0) }, _batchRoomBox,
            new Label { Text = "Формат:", AutoSize = true, Margin = new Padding(6, 6, 3, 0) }, _batchStreamBox,
            applyBatchBtn,
            copyCurrentBtn,
            _pickCountLabel
        ]);

        UiTheme.StyleGrid(_grid);
        _grid.ColumnHeadersHeight = 56;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 4, 4, 4);
        _grid.DefaultCellStyle.Padding = new Padding(4, 3, 4, 3);
        _grid.DefaultCellStyle.SelectionBackColor = UiTheme.SelectionBg;
        _grid.DefaultCellStyle.SelectionForeColor = UiTheme.TextPrimary;
        _grid.DataError += (_, e) => { e.ThrowException = false; };
        _grid.EditingControlShowing += (_, e) =>
        {
            if (e.Control is ComboBox cb)
            {
                cb.BackColor = Color.White;
                cb.ForeColor = UiTheme.TextPrimary;
                cb.DropDownWidth = 420;
                cb.MaxDropDownItems = 14;
                cb.IntegralHeight = false;
            }
        };
        _grid.RowPostPaint += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            TextRenderer.DrawText(
                e.Graphics,
                (e.RowIndex + 1).ToString(CultureInfo.InvariantCulture),
                _grid.Font,
                new Rectangle(e.RowBounds.Left + 2, e.RowBounds.Top, _grid.RowHeadersWidth - 6, e.RowBounds.Height),
                _grid.RowHeadersDefaultCellStyle.ForeColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };

        var pickCol = new DataGridViewCheckBoxColumn
        {
            Name = "Pick",
            HeaderText = "Выбрать",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = 64
        };
        _grid.Columns.Add(pickCol);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Group", HeaderText = "Группа", ReadOnly = true, FillWeight = 9, MinimumWidth = 82 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Slot", HeaderText = "Слот и подгр.", ReadOnly = true, FillWeight = 11, MinimumWidth = 105 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Subject", HeaderText = "Дисциплина", ReadOnly = true, FillWeight = 13, MinimumWidth = 120 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Issue", HeaderText = "Причина / конфликт", ReadOnly = true, FillWeight = 16, MinimumWidth = 145 });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "IsStream", HeaderText = "Поток", AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 54 });
        _grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "Teacher1", HeaderText = "Преподаватель 1", FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FillWeight = 16, MinimumWidth = 150 });
        _grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "Teacher2", HeaderText = "Преподаватель 2 (подгр.)", FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FillWeight = 13, MinimumWidth = 130 });
        _grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "Room1", HeaderText = "Аудитория 1", FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FillWeight = 10, MinimumWidth = 105 });
        _grid.Columns.Add(new DataGridViewComboBoxColumn { Name = "Room2", HeaderText = "Аудитория 2 (подгр.)", FlatStyle = FlatStyle.Flat, DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton, FillWeight = 9, MinimumWidth = 95 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "State", HeaderText = "Проверка строки", ReadOnly = true, FillWeight = 15, MinimumWidth = 140 });

        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        foreach (DataGridViewColumn col in _grid.Columns)
        {
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        }

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && (_grid.CurrentCell is DataGridViewCheckBoxCell || _grid.CurrentCell is DataGridViewComboBoxCell))
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _grid.CellValueChanged += OnGridCellValueChanged;
        _grid.SelectionChanged += (_, _) => UpdatePickCounter();

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 52),
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(12, 8, 12, 10),
            Margin = new Padding(0),
            BackColor = UiTheme.SurfaceBg
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        footer.Controls.Add(_autoConfirmCheck, 0, 0);

        var btns = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0)
        };
        var cancel = new Button { Text = "Отмена", Width = 105, Height = 32, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var save = new Button { Text = "Применить по строкам", Width = 195, Height = 32, Margin = new Padding(0) };
        UiTheme.StyleButton(save, UiTone.Primary, bold: true);
        save.Click += (_, _) => OnSave();
        btns.Controls.Add(cancel);
        btns.Controls.Add(save);
        footer.Controls.Add(btns, 1, 0);

        AcceptButton = save;
        CancelButton = cancel;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(topHint, 0, 0);
        root.Controls.Add(quickBar, 0, 1);
        root.Controls.Add(batchBar, 0, 2);
        root.Controls.Add(_grid, 0, 3);
        root.Controls.Add(_bannerLabel, 0, 4);
        root.Controls.Add(footer, 0, 5);

        Controls.Add(root);
    }

    private void RefreshBatchDropdowns()
    {
        var prevTeacher = (_batchTeacherBox.SelectedItem as BatchChoice)?.Id ?? KeepValueId;
        var prevRoom = (_batchRoomBox.SelectedItem as BatchChoice)?.Id ?? KeepValueId;

        _batchTeacherBox.Items.Clear();
        _batchTeacherBox.Items.Add(new BatchChoice(KeepValueId, "— не менять —"));
        _batchTeacherBox.Items.Add(new BatchChoice(ClearValueId, "— очистить преподавателя —"));
        foreach (var t in _package["Teachers"].Concat(AddedTeachers).OrderBy(x => V(x, "DisplayName"), StringComparer.CurrentCultureIgnoreCase))
        {
            _batchTeacherBox.Items.Add(new BatchChoice(V(t, "TeacherId"), V(t, "DisplayName")));
        }

        SelectBatchChoice(_batchTeacherBox, prevTeacher);

        _batchRoomBox.Items.Clear();
        _batchRoomBox.Items.Add(new BatchChoice(KeepValueId, "— не менять —"));
        _batchRoomBox.Items.Add(new BatchChoice(ClearValueId, "— очистить аудиторию —"));
        foreach (var r in _package["Rooms"].Concat(AddedRooms).OrderBy(x => V(x, "OriginalName"), StringComparer.CurrentCultureIgnoreCase))
        {
            var raw = V(r, "OriginalName");
            var b = V(r, "Building");
            _batchRoomBox.Items.Add(new BatchChoice(V(r, "RoomId"), string.IsNullOrWhiteSpace(b) ? raw : $"{raw} ({b})"));
        }

        SelectBatchChoice(_batchRoomBox, prevRoom);
    }

    private static void SelectBatchChoice(ComboBox box, string id)
    {
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is BatchChoice c && c.Id == id)
            {
                box.SelectedIndex = i;
                return;
            }
        }

        if (box.Items.Count > 0) box.SelectedIndex = 0;
    }

    private List<int> GetTargetBatchRowIndices()
    {
        var checkedRows = Enumerable.Range(0, _grid.Rows.Count)
            .Where(i => _grid.Rows[i].Cells["Pick"].Value is true)
            .ToList();
        if (checkedRows.Count > 0)
        {
            return checkedRows;
        }

        var selectedSet = new SortedSet<int>();
        foreach (DataGridViewRow row in _grid.SelectedRows)
        {
            if (row.Index >= 0) selectedSet.Add(row.Index);
        }

        foreach (DataGridViewCell cell in _grid.SelectedCells)
        {
            if (cell.RowIndex >= 0) selectedSet.Add(cell.RowIndex);
        }

        return selectedSet.ToList();
    }

    private void SetAllPicked(bool check)
    {
        _suppressCellEvents = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                row.Cells["Pick"].Value = check;
            }
        }
        finally
        {
            _suppressCellEvents = false;
        }

        UpdatePickCounter();
    }

    private void CheckSelectedGridRows()
    {
        var indices = new HashSet<int>();
        foreach (DataGridViewRow row in _grid.SelectedRows)
        {
            if (row.Index >= 0) indices.Add(row.Index);
        }

        foreach (DataGridViewCell cell in _grid.SelectedCells)
        {
            if (cell.RowIndex >= 0) indices.Add(cell.RowIndex);
        }

        if (indices.Count == 0)
        {
            MessageBox.Show(this, "Выделите диапазон строк (кликните по первой строке и с зажатым Shift — по последней).", "Выбор диапазона", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _suppressCellEvents = true;
        try
        {
            foreach (var idx in indices)
            {
                _grid.Rows[idx].Cells["Pick"].Value = true;
            }
        }
        finally
        {
            _suppressCellEvents = false;
        }

        UpdatePickCounter();
    }

    private void UpdatePickCounter()
    {
        var checkedCount = _grid.Rows.Cast<DataGridViewRow>().Count(r => r.Cells["Pick"].Value is true);
        if (checkedCount > 0)
        {
            _pickCountLabel.Text = $"Отмечено строк: {checkedCount}";
            _pickCountLabel.ForeColor = UiTheme.InfoFill;
        }
        else
        {
            var selRows = new HashSet<int>();
            foreach (DataGridViewCell c in _grid.SelectedCells)
            {
                if (c.RowIndex >= 0) selRows.Add(c.RowIndex);
            }

            _pickCountLabel.Text = selRows.Count > 1
                ? $"Выделено в таблице: {selRows.Count}"
                : "Отметьте «Выбрать» или выделите Shift+кликом";
            _pickCountLabel.ForeColor = UiTheme.TextMuted;
        }
    }

    private void ApplyBatchToPickedRows()
    {
        var targetIndices = GetTargetBatchRowIndices();
        if (targetIndices.Count == 0)
        {
            MessageBox.Show(this, "Отметьте строки галочкой «Выбрать» (или выделите их мышью с Shift).", "Массовое назначение", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var tChoice = (_batchTeacherBox.SelectedItem as BatchChoice)?.Id ?? KeepValueId;
        var rChoice = (_batchRoomBox.SelectedItem as BatchChoice)?.Id ?? KeepValueId;
        var sChoice = (_batchStreamBox.SelectedItem as BatchChoice)?.Id ?? KeepValueId;

        if (tChoice == KeepValueId && rChoice == KeepValueId && sChoice == KeepValueId)
        {
            MessageBox.Show(this, "Выберите в выпадающих списках преподавателя, аудиторию или формат для применения к отмеченным строкам.", "Массовое назначение", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _suppressCellEvents = true;
        try
        {
            foreach (var idx in targetIndices)
            {
                var row = _grid.Rows[idx];
                if (sChoice == "true")
                {
                    row.Cells["IsStream"].Value = true;
                    row.Cells["Room1"].Value = "";
                    row.Cells["Room2"].Value = "";
                }
                else if (sChoice == "false")
                {
                    row.Cells["IsStream"].Value = false;
                }

                if (tChoice == ClearValueId)
                {
                    row.Cells["Teacher1"].Value = "";
                    row.Cells["Teacher2"].Value = "";
                }
                else if (tChoice != KeepValueId)
                {
                    row.Cells["Teacher1"].Value = tChoice;
                }

                var isStream = row.Cells["IsStream"].Value is true;
                if (!isStream)
                {
                    if (rChoice == ClearValueId)
                    {
                        row.Cells["Room1"].Value = "";
                        row.Cells["Room2"].Value = "";
                    }
                    else if (rChoice != KeepValueId)
                    {
                        row.Cells["Room1"].Value = rChoice;
                    }
                }
            }
        }
        finally
        {
            _suppressCellEvents = false;
        }

        RecomputeRowStates();
    }

    private void CopyCurrentRowToPicked()
    {
        if (_grid.CurrentRow is null || _grid.CurrentRow.Index < 0)
        {
            return;
        }

        var src = _grid.CurrentRow;
        var srcStream = src.Cells["IsStream"].Value is true;
        var srcT1 = Convert.ToString(src.Cells["Teacher1"].Value) ?? "";
        var srcT2 = Convert.ToString(src.Cells["Teacher2"].Value) ?? "";
        var srcR1 = srcStream ? "" : (Convert.ToString(src.Cells["Room1"].Value) ?? "");
        var srcR2 = srcStream ? "" : (Convert.ToString(src.Cells["Room2"].Value) ?? "");

        var targetIndices = GetTargetBatchRowIndices().Where(i => i != src.Index).ToList();
        if (targetIndices.Count == 0)
        {
            MessageBox.Show(this, "Отметьте целевые строки галочкой «Выбрать» (или выделите их через Shift), в которые нужно скопировать значения из активной строки.", "Копирование параметров", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _suppressCellEvents = true;
        try
        {
            foreach (var idx in targetIndices)
            {
                var row = _grid.Rows[idx];
                row.Cells["IsStream"].Value = srcStream;
                row.Cells["Teacher1"].Value = srcT1;
                row.Cells["Teacher2"].Value = srcT2;
                row.Cells["Room1"].Value = srcR1;
                row.Cells["Room2"].Value = srcR2;
            }
        }
        finally
        {
            _suppressCellEvents = false;
        }

        RecomputeRowStates();
    }

    private void PopulateRows()
    {
        var groups = _package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subjects = _package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subgroups = _package["Subgroups"].ToDictionary(x => V(x, "SubgroupId"), x => V(x, "Name"), StringComparer.Ordinal);

        _suppressCellEvents = true;
        try
        {
            _grid.Rows.Clear();
            foreach (var lesson in _lessons)
            {
                var grpName = lesson.GroupId.Length > 0 ? groups.GetValueOrDefault(lesson.GroupId, lesson.GroupName) : lesson.GroupName;
                var subjName = lesson.SubjectId.Length > 0 ? subjects.GetValueOrDefault(lesson.SubjectId, lesson.SubjectName) : lesson.SubjectName;
                var subName = lesson.SubgroupId.Length > 0 && subgroups.TryGetValue(lesson.SubgroupId, out var sg) ? $" · подгр. {sg}" : "";
                var slotLabel = $"{DayRu(lesson.DayOfWeek)}, {lesson.PairNumber} пара ({WeekRu(lesson.WeekType)}){subName}";
                var issueText = _issueMap.GetValueOrDefault(lesson.DraftId, "Уточнение параметров");

                var rowIdx = _grid.Rows.Add();
                var row = _grid.Rows[rowIdx];
                row.Tag = lesson;
                row.Cells["Pick"].Value = false;
                row.Cells["Group"].Value = grpName;
                row.Cells["Slot"].Value = slotLabel;
                row.Cells["Subject"].Value = subjName;
                row.Cells["Issue"].Value = issueText;
                row.Cells["IsStream"].Value = lesson.IsStream == "true";

                BindRowComboSources(row, lesson);

                row.Cells["Teacher1"].Value = lesson.TeacherIds.Count > 0 ? lesson.TeacherIds[0] : "";
                row.Cells["Teacher2"].Value = lesson.TeacherIds.Count > 1 && lesson.TeacherIds[1] != lesson.TeacherIds[0]
                    ? lesson.TeacherIds[1]
                    : "";
                var isStream = lesson.IsStream == "true";
                row.Cells["Room1"].Value = !isStream && lesson.RoomIds.Count > 0 ? lesson.RoomIds[0] : "";
                row.Cells["Room2"].Value = !isStream && lesson.RoomIds.Count > 1 && lesson.RoomIds[1] != lesson.RoomIds[0]
                    ? lesson.RoomIds[1]
                    : "";
            }
        }
        finally
        {
            _suppressCellEvents = false;
        }
    }

    private void BindRowComboSources(DataGridViewRow row, DraftLesson lesson)
    {
        var occ = GetSlotOccupancy(lesson.DayOfWeek, lesson.WeekType, lesson.PairNumber);

        var t1Data = BuildTeacherDataTable(occ, "— не выбран —");
        var t2Data = BuildTeacherDataTable(occ, "— нет (1 преп.) —");
        var r1Data = BuildRoomDataTable(occ, "— не выбрана —");
        var r2Data = BuildRoomDataTable(occ, "— нет (1 ауд.) —");

        SetCellComboData((DataGridViewComboBoxCell)row.Cells["Teacher1"], t1Data);
        SetCellComboData((DataGridViewComboBoxCell)row.Cells["Teacher2"], t2Data);
        SetCellComboData((DataGridViewComboBoxCell)row.Cells["Room1"], r1Data);
        SetCellComboData((DataGridViewComboBoxCell)row.Cells["Room2"], r2Data);
    }

    private static void SetCellComboData(DataGridViewComboBoxCell cell, DataTable table)
    {
        var current = Convert.ToString(cell.Value) ?? "";
        cell.DataSource = table;
        cell.ValueMember = "Id";
        cell.DisplayMember = "Label";
        var exists = table.Rows.Cast<DataRow>().Any(r => StringComparer.Ordinal.Equals(Convert.ToString(r["Id"]), current));
        cell.Value = exists ? current : "";
    }

    private DataTable BuildTeacherDataTable(SlotOccupancySnapshot? occ, string emptyCaption)
    {
        var dt = new DataTable();
        dt.Columns.Add("Id", typeof(string));
        dt.Columns.Add("Label", typeof(string));
        dt.Rows.Add("", emptyCaption);

        var allTeachers = _package["Teachers"].Concat(AddedTeachers)
            .OrderBy(t => occ is not null && occ.BusyTeachers.ContainsKey(V(t, "TeacherId")) ? 1 : 0)
            .ThenBy(t => V(t, "DisplayName"), StringComparer.CurrentCultureIgnoreCase);

        var seen = new HashSet<string>(StringComparer.Ordinal) { "" };
        foreach (var t in allTeachers)
        {
            var id = V(t, "TeacherId");
            if (!seen.Add(id)) continue;
            var name = V(t, "DisplayName");
            var label = occ is not null && occ.BusyTeachers.TryGetValue(id, out var busy)
                ? $"{name} [Занят: {busy}]"
                : $"{name} [Свободен]";
            dt.Rows.Add(id, label);
        }

        return dt;
    }

    private DataTable BuildRoomDataTable(SlotOccupancySnapshot? occ, string emptyCaption)
    {
        var dt = new DataTable();
        dt.Columns.Add("Id", typeof(string));
        dt.Columns.Add("Label", typeof(string));
        dt.Rows.Add("", emptyCaption);

        var allRooms = _package["Rooms"].Concat(AddedRooms)
            .OrderBy(r => occ is not null && occ.BusyRooms.ContainsKey(V(r, "RoomId")) ? 1 : 0)
            .ThenBy(r => V(r, "OriginalName"), StringComparer.CurrentCultureIgnoreCase);

        var seen = new HashSet<string>(StringComparer.Ordinal) { "" };
        foreach (var r in allRooms)
        {
            var id = V(r, "RoomId");
            if (!seen.Add(id)) continue;
            var raw = V(r, "OriginalName");
            var building = V(r, "Building");
            var baseName = string.IsNullOrWhiteSpace(building) ? raw : $"{raw} ({building})";
            var label = occ is not null && occ.BusyRooms.TryGetValue(id, out var busy)
                ? $"{baseName} [Занята: {busy}]"
                : $"{baseName} [Свободна]";
            dt.Rows.Add(id, label);
        }

        return dt;
    }

    private SlotOccupancySnapshot? GetSlotOccupancy(string day, string week, string pair)
    {
        if (string.IsNullOrWhiteSpace(day) || string.IsNullOrWhiteSpace(pair))
        {
            return null;
        }

        var wk = string.IsNullOrWhiteSpace(week) ? "BOTH" : week;
        if (!_slotCache.TryGetValue((day, wk, pair), out var snap))
        {
            snap = AvailabilityService.GetBaseSlotOccupancy(_package, day, wk, pair);
            _slotCache[(day, wk, pair)] = snap;
        }

        return snap;
    }

    private void OnGridCellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (_suppressCellEvents || e.RowIndex < 0)
        {
            return;
        }

        if (e.ColumnIndex == _grid.Columns["Pick"]!.Index)
        {
            UpdatePickCounter();
            return;
        }

        var row = _grid.Rows[e.RowIndex];
        if (e.ColumnIndex == _grid.Columns["IsStream"]!.Index && row.Cells["IsStream"].Value is true)
        {
            _suppressCellEvents = true;
            try
            {
                row.Cells["Room1"].Value = "";
                row.Cells["Room2"].Value = "";
            }
            finally
            {
                _suppressCellEvents = false;
            }
        }

        if (e.ColumnIndex == _grid.Columns["Teacher2"]!.Index)
        {
            var t1 = Convert.ToString(row.Cells["Teacher1"].Value) ?? "";
            var t2 = Convert.ToString(row.Cells["Teacher2"].Value) ?? "";
            if (t2.Length > 0 && t2 == t1)
            {
                _suppressCellEvents = true;
                try { row.Cells["Teacher2"].Value = ""; } finally { _suppressCellEvents = false; }
            }
        }

        if (e.ColumnIndex == _grid.Columns["Room2"]!.Index)
        {
            var r1 = Convert.ToString(row.Cells["Room1"].Value) ?? "";
            var r2 = Convert.ToString(row.Cells["Room2"].Value) ?? "";
            if (r2.Length > 0 && r2 == r1)
            {
                _suppressCellEvents = true;
                try { row.Cells["Room2"].Value = ""; } finally { _suppressCellEvents = false; }
            }
        }

        RecomputeRowStates();
    }

    private List<(DraftLesson Lesson, bool IsStream, List<string> Teachers, List<string> Rooms, List<string> Errors, List<string> Warnings)> EvaluateRows()
    {
        var teacherNames = _package["Teachers"].Concat(AddedTeachers)
            .GroupBy(x => V(x, "TeacherId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "DisplayName"), StringComparer.Ordinal);
        var roomNames = _package["Rooms"].Concat(AddedRooms)
            .GroupBy(x => V(x, "RoomId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "OriginalName"), StringComparer.Ordinal);

        var rowsData = new List<(DraftLesson Lesson, bool IsStream, List<string> Teachers, List<string> Rooms, List<string> Errors, List<string> Warnings)>();

        for (var i = 0; i < _grid.Rows.Count; i++)
        {
            var row = _grid.Rows[i];
            var lesson = (DraftLesson)row.Tag!;
            var isStream = row.Cells["IsStream"].Value is true;

            var t1 = Convert.ToString(row.Cells["Teacher1"].Value) ?? "";
            var t2 = Convert.ToString(row.Cells["Teacher2"].Value) ?? "";
            var tIds = new[] { t1, t2 }.Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList();

            var r1 = isStream ? "" : (Convert.ToString(row.Cells["Room1"].Value) ?? "");
            var r2 = isStream ? "" : (Convert.ToString(row.Cells["Room2"].Value) ?? "");
            var rIds = new[] { r1, r2 }.Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList();

            row.Cells["Room1"].ReadOnly = isStream;
            row.Cells["Room2"].ReadOnly = isStream;

            var errors = new List<string>();
            var warnings = new List<string>();

            if (tIds.Count == 0) errors.Add("Не выбран преподаватель");
            if (!isStream && rIds.Count == 0) errors.Add("Не выбрана аудитория");
            if (tIds.Count == 2 || rIds.Count == 2) warnings.Add("Подгруппа (2 преп./ауд.)");

            var occ = GetSlotOccupancy(lesson.DayOfWeek, lesson.WeekType, lesson.PairNumber);
            if (occ is not null)
            {
                foreach (var tid in tIds)
                {
                    if (occ.BusyTeachers.TryGetValue(tid, out var busy))
                    {
                        errors.Add($"{teacherNames.GetValueOrDefault(tid, tid)} занят в осн. расп. ({busy})");
                    }
                }

                if (!isStream)
                {
                    foreach (var rid in rIds)
                    {
                        if (occ.BusyRooms.TryGetValue(rid, out var busy))
                        {
                            errors.Add($"Ауд. {roomNames.GetValueOrDefault(rid, rid)} занята ({busy})");
                        }
                    }
                }
            }

            rowsData.Add((lesson, isStream, tIds, rIds, errors, warnings));
        }

        for (var i = 0; i < rowsData.Count; i++)
        {
            for (var j = i + 1; j < rowsData.Count; j++)
            {
                var a = rowsData[i];
                var b = rowsData[j];
                if (a.Lesson.DayOfWeek != b.Lesson.DayOfWeek || a.Lesson.PairNumber != b.Lesson.PairNumber) continue;
                var wkOverlap = a.Lesson.WeekType == "BOTH" || b.Lesson.WeekType == "BOTH" || a.Lesson.WeekType == b.Lesson.WeekType;
                if (!wkOverlap) continue;

                var sameStream = a.IsStream && b.IsStream && a.Lesson.SubjectId == b.Lesson.SubjectId && a.Teachers.SequenceEqual(b.Teachers, StringComparer.Ordinal);
                if (!sameStream)
                {
                    var sharedT = a.Teachers.Intersect(b.Teachers, StringComparer.Ordinal).ToArray();
                    if (sharedT.Length > 0)
                    {
                        var names = string.Join(", ", sharedT.Select(id => teacherNames.GetValueOrDefault(id, id)));
                        a.Errors.Add($"Совпадение преп. ({names}) со стр. {j + 1}");
                        b.Errors.Add($"Совпадение преп. ({names}) со стр. {i + 1}");
                    }
                }

                if (!a.IsStream && !b.IsStream)
                {
                    var sharedR = a.Rooms.Intersect(b.Rooms, StringComparer.Ordinal).ToArray();
                    if (sharedR.Length > 0)
                    {
                        var names = string.Join(", ", sharedR.Select(id => roomNames.GetValueOrDefault(id, id)));
                        a.Errors.Add($"Совпадение ауд. ({names}) со стр. {j + 1}");
                        b.Errors.Add($"Совпадение ауд. ({names}) со стр. {i + 1}");
                    }
                }
            }
        }

        return rowsData;
    }

    private void RecomputeRowStates()
    {
        var evaluated = EvaluateRows();
        var errorRows = 0;
        var warnRows = 0;

        for (var i = 0; i < evaluated.Count; i++)
        {
            var row = _grid.Rows[i];
            var (_, isStream, _, _, errors, warnings) = evaluated[i];

            // Calm neutral alternating background — do NOT flood the entire row or dropdown with jarring red
            row.DefaultCellStyle.BackColor = (i % 2 == 0) ? Color.White : Color.FromArgb(248, 250, 252);
            row.DefaultCellStyle.ForeColor = UiTheme.TextPrimary;

            var stateCell = row.Cells["State"];
            var issueCell = row.Cells["Issue"];

            if (errors.Count > 0)
            {
                errorRows++;
                stateCell.Value = string.Join("; ", errors.Distinct().Take(2));
                stateCell.Style.BackColor = UiTheme.ErrorBg;
                stateCell.Style.ForeColor = UiTheme.ErrorFg;
                issueCell.Style.BackColor = Color.FromArgb(255, 245, 245);
                issueCell.Style.ForeColor = UiTheme.ErrorFg;
            }
            else if (warnings.Count > 0)
            {
                warnRows++;
                stateCell.Value = string.Join("; ", warnings);
                stateCell.Style.BackColor = UiTheme.WarningBg;
                stateCell.Style.ForeColor = UiTheme.WarningFg;
                issueCell.Style.BackColor = Color.Empty;
                issueCell.Style.ForeColor = UiTheme.TextMuted;
            }
            else if (isStream)
            {
                stateCell.Value = "Поток ЭИОС (готово)";
                stateCell.Style.BackColor = UiTheme.StreamBg;
                stateCell.Style.ForeColor = UiTheme.StreamFg;
                issueCell.Style.BackColor = Color.Empty;
                issueCell.Style.ForeColor = UiTheme.TextMuted;
            }
            else
            {
                stateCell.Value = "Готово";
                stateCell.Style.BackColor = UiTheme.AllowedBg;
                stateCell.Style.ForeColor = UiTheme.AllowedFg;
                issueCell.Style.BackColor = Color.Empty;
                issueCell.Style.ForeColor = UiTheme.TextMuted;
            }
        }

        if (errorRows > 0)
        {
            _bannerLabel.BackColor = UiTheme.ErrorBg;
            _bannerLabel.ForeColor = UiTheme.ErrorFg;
            _bannerLabel.Text = $"Строк с проблемами/накладками: {errorRows}. Для этих строк выберите свободных преподавателей/аудитории или включите «Поток».";
        }
        else if (warnRows > 0)
        {
            _bannerLabel.BackColor = UiTheme.WarningBg;
            _bannerLabel.ForeColor = UiTheme.WarningFg;
            _bannerLabel.Text = $"Все поля заполнены. В {warnRows} строках выбрано 2 преподавателя или 2 аудитории (режим подгрупп).";
        }
        else
        {
            _bannerLabel.BackColor = UiTheme.AllowedBg;
            _bannerLabel.ForeColor = UiTheme.AllowedFg;
            _bannerLabel.Text = $"Все {evaluated.Count} строк заполнены без накладок — нажмите «Применить по строкам» внизу справа.";
        }
    }

    private void QuickAddTeacher()
    {
        var name = _newTeacherBox.Text.Trim();
        if (name.Length == 0) return;

        var exists = _package["Teachers"].Concat(AddedTeachers)
            .Any(x => string.Equals(V(x, "DisplayName"), name, StringComparison.OrdinalIgnoreCase));
        if (!exists)
        {
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            AddedTeachers.Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TeacherId"] = Guid.NewGuid().ToString("D"),
                ["LastName"] = parts.Length > 0 ? parts[0] : name,
                ["FirstName"] = parts.Length > 1 ? parts[1] : "—",
                ["MiddleName"] = parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : "",
                ["DisplayName"] = name,
                ["IsActive"] = "true",
                ["Notes"] = ""
            });
        }

        _newTeacherBox.Clear();
        RefreshBatchDropdowns();
        _suppressCellEvents = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var lesson = (DraftLesson)row.Tag!;
                var occ = GetSlotOccupancy(lesson.DayOfWeek, lesson.WeekType, lesson.PairNumber);
                SetCellComboData((DataGridViewComboBoxCell)row.Cells["Teacher1"], BuildTeacherDataTable(occ, "— не выбран —"));
                SetCellComboData((DataGridViewComboBoxCell)row.Cells["Teacher2"], BuildTeacherDataTable(occ, "— нет (1 преп.) —"));
            }
        }
        finally
        {
            _suppressCellEvents = false;
        }
    }

    private void QuickAddRoom()
    {
        var raw = Regex.Replace(_newRoomBox.Text.Trim(), @"^каб\.?\s*", "", RegexOptions.IgnoreCase).Trim();
        if (raw.Length == 0) return;

        var exists = _package["Rooms"].Concat(AddedRooms)
            .Any(x => string.Equals(V(x, "OriginalName"), raw, StringComparison.OrdinalIgnoreCase));
        if (!exists)
        {
            var isGym = raw.Equals("спз", StringComparison.OrdinalIgnoreCase);
            var roomTypeId = isGym
                ? _package["RoomTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Спортивный зал", StringComparison.OrdinalIgnoreCase))?["RoomTypeId"]
                  ?? _package["RoomTypes"].FirstOrDefault()?["RoomTypeId"] ?? ""
                : _package["RoomTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Обычная учебная аудитория", StringComparison.OrdinalIgnoreCase))?["RoomTypeId"]
                  ?? _package["RoomTypes"].FirstOrDefault()?["RoomTypeId"] ?? "";
            var building = isGym || raw.EndsWith("н", StringComparison.OrdinalIgnoreCase)
                ? "Новый корпус"
                : (Regex.IsMatch(raw, @"^\d+[а-яёa-z]*$", RegexOptions.IgnoreCase) ? "Старый корпус" : "");

            AddedRooms.Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["RoomId"] = Guid.NewGuid().ToString("D"),
                ["OriginalName"] = raw,
                ["RoomNumber"] = raw,
                ["Building"] = building,
                ["RoomTypeId"] = roomTypeId,
                ["Description"] = "",
                ["Capacity"] = "",
                ["IsActive"] = "true"
            });
        }

        _newRoomBox.Clear();
        RefreshBatchDropdowns();
        _suppressCellEvents = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var lesson = (DraftLesson)row.Tag!;
                var occ = GetSlotOccupancy(lesson.DayOfWeek, lesson.WeekType, lesson.PairNumber);
                SetCellComboData((DataGridViewComboBoxCell)row.Cells["Room1"], BuildRoomDataTable(occ, "— не выбрана —"));
                SetCellComboData((DataGridViewComboBoxCell)row.Cells["Room2"], BuildRoomDataTable(occ, "— нет (1 ауд.) —"));
            }
        }
        finally
        {
            _suppressCellEvents = false;
        }
    }

    private void OnSave()
    {
        _grid.EndEdit();
        var evaluated = EvaluateRows();
        var errorCount = evaluated.Count(x => x.Errors.Count > 0);
        var subgroupCount = evaluated.Count(x => x.Teachers.Count == 2 || x.Rooms.Count == 2);

        if (errorCount > 0 || subgroupCount > 0)
        {
            var notes = new List<string>();
            if (errorCount > 0) notes.Add($"• Строк с неразрешёнными накладками или пустыми полями: {errorCount}.");
            if (subgroupCount > 0) notes.Add($"• Строк с 2 преподавателями / 2 аудиториями (деление на подгруппы): {subgroupCount}.");

            if (MessageBox.Show(
                    this,
                    string.Join("\n", notes) + "\n\nСохранить выбранные по строкам значения в черновик?",
                    "Подтверждение построчного назначения",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }
        }

        var tNames = _package["Teachers"].Concat(AddedTeachers)
            .GroupBy(x => V(x, "TeacherId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "DisplayName"), StringComparer.Ordinal);
        var rNames = _package["Rooms"].Concat(AddedRooms)
            .GroupBy(x => V(x, "RoomId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "OriginalName"), StringComparer.Ordinal);

        Assignments = evaluated.Select(e => new RowAssignment(
            e.Lesson,
            e.IsStream,
            e.Teachers,
            e.Teachers.Select(id => tNames.GetValueOrDefault(id, id)).ToList(),
            e.Rooms,
            e.Rooms.Select(id => rNames.GetValueOrDefault(id, id)).ToList())).ToList();

        DialogResult = DialogResult.OK;
        Close();
    }

    private static string DayRu(string d) => d switch
    {
        "MONDAY" => "Пн",
        "TUESDAY" => "Вт",
        "WEDNESDAY" => "Ср",
        "THURSDAY" => "Чт",
        "FRIDAY" => "Пт",
        "SATURDAY" => "Сб",
        _ => d
    };

    private static string WeekRu(string w) => w switch
    {
        "NUMERATOR" => "Числитель",
        "DENOMINATOR" => "Знаменатель",
        _ => "Обе нед."
    };

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();
}
