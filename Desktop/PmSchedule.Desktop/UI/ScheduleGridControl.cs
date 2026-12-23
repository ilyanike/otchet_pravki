using System.Drawing.Drawing2D;
using System.Globalization;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Export;
using PmSchedule.Desktop.Forms;

namespace PmSchedule.Desktop.UI;

/// <summary>
/// Визуальная недельная сетка основного расписания:
/// 1) «Матрица групп (как Excel)» — дни недели, пары, звонки и столбцы групп с разделением Числитель/Знаменатель;
/// 2) «Сводка по дням (6 дней)» — обзорная сетка Пн–Сб × пары 0–5.
/// </summary>
internal sealed class ScheduleGridControl : UserControl
{
    private sealed record FilterItem(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record MatrixRowTag(string DayCode, string PairStr, string DayTitle, string ShortTitle);

    private sealed record CellRenderInfo(
        List<Dictionary<string, string>> Items,
        bool HasBothOrMixed,
        string FullText,
        Color FullBack,
        Color FullFore,
        string TopText,
        Color TopBack,
        Color TopFore,
        string BottomText,
        Color BottomBack,
        Color BottomFore);

    private static readonly (string Code, string Title, string ShortTitle)[] Days =
    [
        ("MONDAY", "Понедельник", "Пн"),
        ("TUESDAY", "Вторник", "Вт"),
        ("WEDNESDAY", "Среда", "Ср"),
        ("THURSDAY", "Четверг", "Чт"),
        ("FRIDAY", "Пятница", "Пт"),
        ("SATURDAY", "Суббота", "Сб")
    ];

    private readonly ComboBox _viewModeBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly ComboBox _groupFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
    private readonly ComboBox _teacherFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165 };
    private readonly ComboBox _roomFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 115 };
    private readonly ComboBox _weekFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 135 };

    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        BackgroundColor = Color.White,
        SelectionMode = DataGridViewSelectionMode.CellSelect,
        MultiSelect = false,
        RowHeadersVisible = false
    };

    private Dictionary<string, List<Dictionary<string, string>>> _package = PackageSchema.EmptyPackage();
    private readonly Dictionary<(int Row, int Col), List<Dictionary<string, string>>> _cellMap = new();
    private readonly Dictionary<(int Row, int Col), CellRenderInfo> _matrixRenderMap = new();
    private readonly List<string> _matrixGroupIds = [];
    private bool _suppressRefresh;

    public event Action<Dictionary<string, List<Dictionary<string, string>>>, string>? PackageChanged;

    public ScheduleGridControl()
    {
        _viewModeBox.Items.AddRange(
        [
            new FilterItem("MATRIX", "Матрица групп (как Excel)"),
            new FilterItem("DAYS", "Сводка по дням (6 дней)")
        ]);
        _viewModeBox.SelectedIndex = 0;

        _weekFilter.Items.AddRange(
        [
            new FilterItem("", "Все недели"),
            new FilterItem("BOTH", "Каждую неделю"),
            new FilterItem("NUMERATOR", "Числитель"),
            new FilterItem("DENOMINATOR", "Знаменатель")
        ]);
        _weekFilter.SelectedIndex = 0;

        var resetBtn = new Button { Text = "Сбросить фильтры", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(resetBtn, UiTone.Neutral);
        resetBtn.Click += (_, _) => ResetFilters();

        var filterBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 6)
        };
        filterBar.Controls.AddRange(
        [
            new Label { Text = "Вид:", AutoSize = true, Margin = new Padding(2, 6, 4, 0), Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) }, _viewModeBox,
            new Label { Text = "Группа:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _groupFilter,
            new Label { Text = "Преподаватель:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _teacherFilter,
            new Label { Text = "Аудитория:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _roomFilter,
            new Label { Text = "Неделя:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) }, _weekFilter,
            resetBtn
        ]);

        var addBtn = new Button { Text = "Добавить…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(addBtn, UiTone.Primary, bold: true);
        addBtn.Click += (_, _) => AddAtCurrentSlot();
        var editBtn = new Button { Text = "Редактировать…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(editBtn, UiTone.Info);
        editBtn.Click += (_, _) => EditAtCurrentSlot();
        var delBtn = new Button { Text = "Удалить", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(delBtn, UiTone.Danger);
        delBtn.Click += (_, _) => DeleteAtCurrentSlot();
        var copyDayBtn = new Button { Text = "Копировать день…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(copyDayBtn, UiTone.Neutral);
        copyDayBtn.Click += (_, _) => CopyDaySlot();
        var printBtn = new Button { Text = "Печатный XLSX…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(printBtn, UiTone.Neutral);
        printBtn.Click += (_, _) => ExportPrintable();

        var actionFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0) };
        actionFlow.Controls.AddRange([addBtn, editBtn, delBtn, copyDayBtn, printBtn]);

        var legendFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(8, 2, 0, 0)
        };
        legendFlow.Controls.AddRange(
        [
            UiTheme.MakeLegendBadge("Обычное", UiTheme.AllowedBg, UiTheme.AllowedFg),
            UiTheme.MakeLegendBadge("Поток ЭИОС", UiTheme.StreamBg, UiTheme.StreamFg),
            UiTheme.MakeLegendBadge("Внимание / неполно", UiTheme.WarningBg, UiTheme.WarningFg),
            UiTheme.MakeLegendBadge("Конфликт", UiTheme.ErrorBg, UiTheme.ErrorFg)
        ]);

        var actionBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionBar.Controls.Add(actionFlow, 0, 0);
        actionBar.Controls.Add(legendFlow, 1, 0);

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = UiTheme.SurfaceBg
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.Controls.Add(filterBar, 0, 0);
        header.Controls.Add(actionBar, 0, 1);

        UiTheme.StyleGrid(_grid);
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _grid.DoubleBuffered(true);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Добавить занятие в этот слот…", null, (_, _) => AddAtCurrentSlot());
        menu.Items.Add("Редактировать занятие…", null, (_, _) => EditAtCurrentSlot());
        menu.Items.Add("Удалить занятие", null, (_, _) => DeleteAtCurrentSlot());
        _grid.ContextMenuStrip = menu;

        _grid.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0)
            {
                _grid.CurrentCell = _grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
            }
        };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            var minEditableCol = IsMatrixMode ? 3 : 1;
            if (e.ColumnIndex >= minEditableCol)
            {
                EditAtCurrentSlot();
            }
        };
        _grid.CellPainting += OnGridCellPainting;
        _grid.Scroll += (_, _) => _grid.Invalidate();

        _viewModeBox.SelectedIndexChanged += (_, _) => { if (!_suppressRefresh) RenderGrid(); };
        _groupFilter.SelectedIndexChanged += (_, _) => { if (!_suppressRefresh) RenderGrid(); };
        _teacherFilter.SelectedIndexChanged += (_, _) => { if (!_suppressRefresh) RenderGrid(); };
        _roomFilter.SelectedIndexChanged += (_, _) => { if (!_suppressRefresh) RenderGrid(); };
        _weekFilter.SelectedIndexChanged += (_, _) => { if (!_suppressRefresh) RenderGrid(); };

        Controls.Add(_grid);
        Controls.Add(header);
    }

    private bool IsMatrixMode => SelectedId(_viewModeBox) != "DAYS";

    public void Bind(Dictionary<string, List<Dictionary<string, string>>> package)
    {
        _package = package;
        _suppressRefresh = true;
        try
        {
            var prevGroup = SelectedId(_groupFilter);
            var prevTeacher = SelectedId(_teacherFilter);
            var prevRoom = SelectedId(_roomFilter);

            _groupFilter.Items.Clear();
            _groupFilter.Items.Add(new FilterItem("", "— все —"));
            foreach (var g in _package["Groups"].OrderBy(x => V(x, "ShortName"), StringComparer.CurrentCultureIgnoreCase))
            {
                _groupFilter.Items.Add(new FilterItem(V(g, "GroupId"), V(g, "ShortName")));
            }

            SelectOrDefault(_groupFilter, prevGroup);

            _teacherFilter.Items.Clear();
            _teacherFilter.Items.Add(new FilterItem("", "— все —"));
            foreach (var t in _package["Teachers"].OrderBy(x => V(x, "DisplayName"), StringComparer.CurrentCultureIgnoreCase))
            {
                _teacherFilter.Items.Add(new FilterItem(V(t, "TeacherId"), V(t, "DisplayName")));
            }

            SelectOrDefault(_teacherFilter, prevTeacher);

            _roomFilter.Items.Clear();
            _roomFilter.Items.Add(new FilterItem("", "— все —"));
            foreach (var r in _package["Rooms"].OrderBy(x => V(x, "OriginalName"), StringComparer.CurrentCultureIgnoreCase))
            {
                _roomFilter.Items.Add(new FilterItem(V(r, "RoomId"), V(r, "OriginalName")));
            }

            SelectOrDefault(_roomFilter, prevRoom);
        }
        finally
        {
            _suppressRefresh = false;
        }

        RenderGrid();
    }

    private void ResetFilters()
    {
        _suppressRefresh = true;
        try
        {
            if (_groupFilter.Items.Count > 0) _groupFilter.SelectedIndex = 0;
            if (_teacherFilter.Items.Count > 0) _teacherFilter.SelectedIndex = 0;
            if (_roomFilter.Items.Count > 0) _roomFilter.SelectedIndex = 0;
            if (_weekFilter.Items.Count > 0) _weekFilter.SelectedIndex = 0;
        }
        finally
        {
            _suppressRefresh = false;
        }

        RenderGrid();
    }

    private void RenderGrid()
    {
        _grid.SuspendLayout();
        try
        {
            _grid.Rows.Clear();
            _grid.Columns.Clear();
            _cellMap.Clear();
            _matrixRenderMap.Clear();
            _matrixGroupIds.Clear();

            if (IsMatrixMode)
            {
                RenderMatrixGrid();
            }
            else
            {
                RenderDaySummaryGrid();
            }
        }
        finally
        {
            _grid.ResumeLayout();
        }
    }

    private void RenderMatrixGrid()
    {
        var groupIdFilter = SelectedId(_groupFilter);
        var teacherIdFilter = SelectedId(_teacherFilter);
        var roomIdFilter = SelectedId(_roomFilter);
        var weekFilter = SelectedId(_weekFilter);

        var groupsList = _package["Groups"]
            .Where(g => V(g, "IsActive") != "false")
            .Where(g => groupIdFilter.Length == 0 || V(g, "GroupId") == groupIdFilter)
            .OrderByDescending(g => Int(V(g, "Course")))
            .ThenBy(g => V(g, "ShortName"), StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var subjects = _package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var teachers = _package["Teachers"].ToDictionary(x => V(x, "TeacherId"), x => V(x, "DisplayName"), StringComparer.Ordinal);
        var rooms = _package["Rooms"].ToDictionary(x => V(x, "RoomId"), x => V(x, "OriginalName"), StringComparer.Ordinal);
        var subgroups = _package["Subgroups"].ToDictionary(x => V(x, "SubgroupId"), x => V(x, "Name"), StringComparer.Ordinal);
        var bells = _package["BellSchedule"]
            .GroupBy(x => (V(x, "DayOfWeek"), V(x, "PairNumber")))
            .ToDictionary(g => g.Key, g => $"{V(g.First(), "StartTime")} - {V(g.First(), "EndTime")}");

        var stMap = _package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var srMap = _package["ScheduleRooms"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);

        var validation = PackageValidator.Validate(_package);
        var conflicts = validation
            .Where(x => x.Severity == ValidationSeverity.Error && x.Table == "Schedule" && x.Row is >= 2)
            .Select(x => x.Row!.Value - 2)
            .ToHashSet();
        var warnings = validation
            .Where(x => x.Severity == ValidationSeverity.Warning && x.Table == "Schedule" && x.Row is >= 2)
            .Select(x => x.Row!.Value - 2)
            .ToHashSet();

        var schedIndexById = _package["Schedule"]
            .Select((r, i) => (Id: V(r, "ScheduleId"), Index: i))
            .ToDictionary(x => x.Id, x => x.Index, StringComparer.Ordinal);

        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _grid.ColumnHeadersHeight = 52;
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

        var dayCol = new DataGridViewTextBoxColumn
        {
            Name = "DayCol",
            HeaderText = "Дни\nнедели",
            Width = 54,
            Frozen = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        var pairCol = new DataGridViewTextBoxColumn
        {
            Name = "PairCol",
            HeaderText = "Пара",
            Width = 58,
            Frozen = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        var timeCol = new DataGridViewTextBoxColumn
        {
            Name = "TimeCol",
            HeaderText = "Время\nзвонков",
            Width = 114,
            Frozen = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        _grid.Columns.AddRange([dayCol, pairCol, timeCol]);

        if (groupsList.Count == 0)
        {
            var emptyCol = new DataGridViewTextBoxColumn
            {
                Name = "EmptyHint",
                HeaderText = "Группы не загружены",
                Width = 340,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            _grid.Columns.Add(emptyCol);
        }
        else
        {
            foreach (var g in groupsList)
            {
                var gid = V(g, "GroupId");
                var gName = V(g, "ShortName");
                _matrixGroupIds.Add(gid);
                _grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = "G_" + gid,
                    HeaderText = gName,
                    Width = groupsList.Count <= 5 ? 215 : 176,
                    SortMode = DataGridViewColumnSortMode.NotSortable
                });
            }
        }

        var hasAnyFilter = groupIdFilter.Length > 0
            || teacherIdFilter.Length > 0
            || roomIdFilter.Length > 0
            || weekFilter.Length > 0;
        var hasAnySchedule = _package["Schedule"].Count > 0;
        var visibleGroupsSet = _matrixGroupIds.ToHashSet(StringComparer.Ordinal);

        // Group schedule rows for O(1) slot lookup
        var schedBySlot = _package["Schedule"]
            .Where(s =>
            {
                if (visibleGroupsSet.Count > 0 && !visibleGroupsSet.Contains(V(s, "GroupId"))) return false;
                if (weekFilter.Length > 0 && V(s, "WeekType") != weekFilter) return false;
                var sid = V(s, "ScheduleId");
                if (teacherIdFilter.Length > 0 && !stMap.GetValueOrDefault(sid, []).Contains(teacherIdFilter)) return false;
                if (roomIdFilter.Length > 0 && !srMap.GetValueOrDefault(sid, []).Contains(roomIdFilter)) return false;
                return true;
            })
            .GroupBy(s => (V(s, "DayOfWeek"), V(s, "PairNumber"), V(s, "GroupId")))
            .ToDictionary(g => g.Key, g => g.ToList());

        (string Text, Color Back, Color Fore) FormatBlock(List<Dictionary<string, string>> rows, string prefixTag)
        {
            if (rows.Count == 0)
            {
                return ("", Color.White, UiTheme.TextPrimary);
            }

            var hasConflict = false;
            var hasWarning = false;
            var allStream = true;
            var lines = new List<string>();

            foreach (var s in rows)
            {
                var sid = V(s, "ScheduleId");
                if (schedIndexById.TryGetValue(sid, out var idx))
                {
                    if (conflicts.Contains(idx)) hasConflict = true;
                    if (warnings.Contains(idx)) hasWarning = true;
                }

                var isStream = V(s, "IsStream") == "true";
                if (!isStream) allStream = false;

                var tIds = stMap.GetValueOrDefault(sid, []);
                var rIds = srMap.GetValueOrDefault(sid, []);

                var subj = subjects.GetValueOrDefault(V(s, "SubjectId"), "?");
                var subTag = subgroups.TryGetValue(V(s, "SubgroupId"), out var sg) ? $"({sg}) " : "";
                var tText = string.Join(", ", tIds.Select(id => ShortTeacherName(teachers.GetValueOrDefault(id, id))));
                if (string.IsNullOrWhiteSpace(tText)) hasWarning = true;

                var rText = isStream
                    ? "поток"
                    : string.Join(",", rIds.Select(id => rooms.GetValueOrDefault(id, id)));
                if (!isStream && string.IsNullOrWhiteSpace(rText)) hasWarning = true;

                var head = $"{prefixTag}{subTag}{subj}";
                var tail = string.IsNullOrWhiteSpace(rText) ? tText : $"{tText} {rText}";
                lines.Add(string.IsNullOrWhiteSpace(tail) ? head : $"{head}\n{tail}");
            }

            var bg = hasConflict
                ? UiTheme.ErrorBg
                : hasWarning
                    ? UiTheme.WarningBg
                    : allStream
                        ? UiTheme.StreamBg
                        : UiTheme.AllowedBg;
            var fg = hasConflict
                ? UiTheme.ErrorFg
                : hasWarning
                    ? UiTheme.WarningFg
                    : allStream
                        ? UiTheme.StreamFg
                        : UiTheme.TextPrimary;
            return (string.Join("\n", lines), bg, fg);
        }

        foreach (var (dayCode, dayTitle, shortTitle) in Days)
        {
            List<int> visiblePairs;
            if (!hasAnySchedule && !hasAnyFilter)
            {
                visiblePairs = [1, 2, 3, 4];
            }
            else
            {
                visiblePairs = [];
                for (var p = 0; p <= 5; p++)
                {
                    var pStr = p.ToString(CultureInfo.InvariantCulture);
                    var anyInPair = _matrixGroupIds.Any(gid => schedBySlot.ContainsKey((dayCode, pStr, gid)));
                    if (anyInPair)
                    {
                        visiblePairs.Add(p);
                    }
                }
            }

            if (visiblePairs.Count == 0)
            {
                continue;
            }

            foreach (var pair in visiblePairs)
            {
                var pairStr = pair.ToString(CultureInfo.InvariantCulture);
                var bellTime = bells.GetValueOrDefault((dayCode, pairStr), "");
                var rowIdx = _grid.Rows.Add();
                var row = _grid.Rows[rowIdx];
                row.Tag = new MatrixRowTag(dayCode, pairStr, dayTitle, shortTitle);

                row.Cells[0].Value = dayTitle;
                row.Cells[0].Style.BackColor = UiTheme.GridHeaderBg;
                row.Cells[0].Style.ForeColor = UiTheme.TextPrimary;
                row.Cells[1].Value = pairStr;
                row.Cells[1].Style.BackColor = Color.White;
                row.Cells[1].Style.Font = new Font(_grid.Font.FontFamily, 11F, FontStyle.Bold);
                row.Cells[2].Value = bellTime;
                row.Cells[2].Style.BackColor = Color.White;
                row.Cells[2].Style.Font = new Font(_grid.Font.FontFamily, 8.5F);

                var maxRowHeight = pair == 0 ? 48 : 60;

                for (var gIdx = 0; gIdx < _matrixGroupIds.Count; gIdx++)
                {
                    var colIdx = gIdx + 3;
                    var gid = _matrixGroupIds[gIdx];
                    var items = schedBySlot.GetValueOrDefault((dayCode, pairStr, gid), []);
                    _cellMap[(rowIdx, colIdx)] = items;

                    if (items.Count == 0)
                    {
                        continue;
                    }

                    var bothItems = items.Where(x => V(x, "WeekType") == "BOTH").ToList();
                    var numItems = items.Where(x => V(x, "WeekType") == "NUMERATOR").ToList();
                    var denItems = items.Where(x => V(x, "WeekType") == "DENOMINATOR").ToList();

                    if (bothItems.Count > 0 && numItems.Count == 0 && denItems.Count == 0)
                    {
                        var (text, bg, fg) = FormatBlock(bothItems, "");
                        _matrixRenderMap[(rowIdx, colIdx)] = new CellRenderInfo(items, true, text, bg, fg, "", Color.White, fg, "", Color.White, fg);
                        row.Cells[colIdx].Value = text;
                        maxRowHeight = Math.Max(maxRowHeight, bothItems.Count > 1 ? 86 : 64);
                    }
                    else
                    {
                        var topSource = numItems.Concat(bothItems).ToList();
                        var bottomSource = denItems.Concat(bothItems).ToList();
                        var top = FormatBlock(topSource, numItems.Count > 0 ? "[Ч] " : "");
                        var bot = FormatBlock(bottomSource, denItems.Count > 0 ? "[З] " : "");
                        _matrixRenderMap[(rowIdx, colIdx)] = new CellRenderInfo(items, false, "", Color.White, UiTheme.TextPrimary, top.Text, top.Back, top.Fore, bot.Text, bot.Back, bot.Fore);
                        row.Cells[colIdx].Value = $"{top.Text}\n{bot.Text}".Trim();
                        maxRowHeight = Math.Max(maxRowHeight, 94);
                    }
                }

                row.Height = maxRowHeight;
            }
        }

        if (_grid.Rows.Count == 0)
        {
            var hintRowIdx = _grid.Rows.Add();
            var hintRow = _grid.Rows[hintRowIdx];
            hintRow.Tag = null;
            hintRow.Height = 56;
            hintRow.Cells[0].Value = "—";
            hintRow.Cells[1].Value = "—";
            hintRow.Cells[2].Value = "Нет пар";
            if (_grid.Columns.Count > 3)
            {
                hintRow.Cells[3].Value = "По выбранным фильтрам занятий нет";
                hintRow.Cells[3].Style.ForeColor = UiTheme.TextMuted;
            }
        }
    }

    private void OnGridCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (!IsMatrixMode || e.RowIndex < 0 || e.ColumnIndex < 0)
        {
            return;
        }

        if (_grid.Rows[e.RowIndex].Tag is not MatrixRowTag tag)
        {
            return;
        }

        var g = e.Graphics;
        var b = e.CellBounds;

        var blockStart = e.RowIndex;
        while (blockStart > 0 && _grid.Rows[blockStart - 1].Tag is MatrixRowTag prev && prev.DayCode == tag.DayCode)
        {
            blockStart--;
        }

        var blockEnd = e.RowIndex;
        while (blockEnd + 1 < _grid.Rows.Count && _grid.Rows[blockEnd + 1].Tag is MatrixRowTag next && next.DayCode == tag.DayCode)
        {
            blockEnd++;
        }

        var isDayBottom = e.RowIndex == blockEnd;

        // Column 0: vertical merged-day look
        if (e.ColumnIndex == 0)
        {
            e.Handled = true;
            using (var bg = new SolidBrush(UiTheme.GridHeaderBg))
            {
                g.FillRectangle(bg, b);
            }

            using (var borderPen = new Pen(UiTheme.BorderColor, 1f))
            {
                g.DrawLine(borderPen, b.Right - 1, b.Top, b.Right - 1, b.Bottom);
            }

            if (isDayBottom)
            {
                using var thick = new Pen(Color.FromArgb(60, 70, 85), 2f);
                g.DrawLine(thick, b.Left, b.Bottom - 1, b.Right, b.Bottom - 1);
            }

            var blockTopOffset = 0;
            var blockTotalHeight = 0;
            for (var k = blockStart; k <= blockEnd; k++)
            {
                var h = _grid.Rows[k].Height;
                if (k < e.RowIndex) blockTopOffset += h;
                blockTotalHeight += h;
            }

            if (blockTotalHeight > 0)
            {
                var state = g.Save();
                g.SetClip(b);
                using var font = new Font(_grid.Font.FontFamily, 10.5F, FontStyle.Bold);
                using var brush = new SolidBrush(UiTheme.TextPrimary);
                using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                var centerX = b.Left + b.Width / 2f;
                var centerY = b.Top - blockTopOffset + blockTotalHeight / 2f;

                if (blockTotalHeight < 115)
                {
                    g.DrawString(tag.ShortTitle, font, brush, centerX, centerY, sf);
                }
                else
                {
                    g.TranslateTransform(centerX, centerY);
                    g.RotateTransform(-90f);
                    g.DrawString(tag.DayTitle, font, brush, 0, 0, sf);
                }

                g.Restore(state);
            }

            return;
        }

        // Columns 1 & 2 (Пара & Время звонков) -> standard look + thick bottom border on day's last row
        if (e.ColumnIndex is 1 or 2)
        {
            e.Paint(e.ClipBounds, DataGridViewPaintParts.All);
            if (isDayBottom)
            {
                using var thick = new Pen(Color.FromArgb(60, 70, 85), 2f);
                g.DrawLine(thick, b.Left, b.Bottom - 1, b.Right, b.Bottom - 1);
            }

            e.Handled = true;
            return;
        }

        // Group cells (ColumnIndex >= 3)
        if (_matrixGroupIds.Count == 0)
        {
            return;
        }

        var hasInfo = _matrixRenderMap.TryGetValue((e.RowIndex, e.ColumnIndex), out var info);

        var frozenRight = _grid.GetColumnDisplayRectangle(2, false).Right;
        if (frozenRight <= 0)
        {
            frozenRight = _grid.Columns.Count > 2
                ? _grid.Columns[0].Width + _grid.Columns[1].Width + _grid.Columns[2].Width
                : b.Left;
        }

        if (b.Left < frozenRight)
        {
            var visiblePart = Rectangle.Intersect(b, new Rectangle(frozenRight, b.Top, Math.Max(0, b.Right - frozenRight), b.Height));
            if (visiblePart.Width > 0 && visiblePart.Height > 0)
            {
                using var white = new SolidBrush(Color.White);
                g.FillRectangle(white, visiblePart);
                using var cellPen = new Pen(Color.FromArgb(205, 212, 222), 1f);
                g.DrawLine(cellPen, visiblePart.Right - 1, visiblePart.Top, visiblePart.Right - 1, visiblePart.Bottom);
                g.DrawLine(cellPen, visiblePart.Left, visiblePart.Bottom - 1, visiblePart.Right, visiblePart.Bottom - 1);
            }
            e.Handled = true;
            return;
        }

        var clipRect = Rectangle.Intersect(b, new Rectangle(frozenRight, b.Top, Math.Max(0, b.Right - frozenRight), b.Height));
        var gState = g.Save();
        g.SetClip(clipRect, System.Drawing.Drawing2D.CombineMode.Intersect);

        if (!hasInfo || info is null)
        {
            using (var white = new SolidBrush(Color.White))
            {
                g.FillRectangle(white, b);
            }
        }
        else if (info.HasBothOrMixed)
        {
            using (var bg = new SolidBrush(info.FullBack))
            {
                g.FillRectangle(bg, b);
            }

            DrawCenteredText(g, info.FullText, _grid.Font, info.FullFore, Rectangle.Inflate(b, -3, -2));
        }
        else
        {
            var halfH = b.Height / 2;
            var topRect = new Rectangle(b.Left, b.Top, b.Width, halfH);
            var botRect = new Rectangle(b.Left, b.Top + halfH, b.Width, b.Height - halfH);

            using (var topBg = new SolidBrush(info.TopBack)) g.FillRectangle(topBg, topRect);
            using (var botBg = new SolidBrush(info.BottomBack)) g.FillRectangle(botBg, botRect);

            using (var splitPen = new Pen(Color.FromArgb(170, 180, 195), 1f))
            {
                g.DrawLine(splitPen, b.Left + 2, b.Top + halfH, b.Right - 2, b.Top + halfH);
            }

            using var smallFont = new Font(_grid.Font.FontFamily, 8.2F);
            if (!string.IsNullOrWhiteSpace(info.TopText))
            {
                DrawCenteredText(g, info.TopText, smallFont, info.TopFore, Rectangle.Inflate(topRect, -2, -1));
            }

            if (!string.IsNullOrWhiteSpace(info.BottomText))
            {
                DrawCenteredText(g, info.BottomText, smallFont, info.BottomFore, Rectangle.Inflate(botRect, -2, -1));
            }
        }

        using (var cellPen = new Pen(Color.FromArgb(205, 212, 222), 1f))
        {
            g.DrawLine(cellPen, b.Right - 1, b.Top, b.Right - 1, b.Bottom);
            g.DrawLine(cellPen, b.Left, b.Bottom - 1, b.Right, b.Bottom - 1);
        }

        g.Restore(gState);
        e.Handled = true;
    }

    private static void DrawCenteredText(Graphics g, string text, Font font, Color fore, Rectangle bounds)
    {
        if (bounds.Width <= 4 || bounds.Height <= 4 || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        TextRenderer.DrawText(
            g,
            text,
            font,
            bounds,
            fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }

    private void RenderDaySummaryGrid()
    {
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _grid.ColumnHeadersHeight = 40;
        _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.TopLeft;
        _grid.DefaultCellStyle.Padding = new Padding(4, 3, 4, 3);

        var groupId = SelectedId(_groupFilter);
        var teacherId = SelectedId(_teacherFilter);
        var roomId = SelectedId(_roomFilter);
        var week = SelectedId(_weekFilter);
        var hasAnyFilter = groupId.Length > 0 || teacherId.Length > 0 || roomId.Length > 0 || week.Length > 0;
        var hasAnySchedule = _package["Schedule"].Count > 0;

        var groups = _package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subjects = _package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var teachers = _package["Teachers"].ToDictionary(x => V(x, "TeacherId"), x => V(x, "DisplayName"), StringComparer.Ordinal);
        var rooms = _package["Rooms"].ToDictionary(x => V(x, "RoomId"), x => V(x, "OriginalName"), StringComparer.Ordinal);
        var subgroups = _package["Subgroups"].ToDictionary(x => V(x, "SubgroupId"), x => V(x, "Name"), StringComparer.Ordinal);
        var bells = _package["BellSchedule"]
            .GroupBy(x => V(x, "PairNumber"))
            .ToDictionary(
                g => g.Key,
                g => string.Join("\n", g.Select(x => $"{V(x, "StartTime")}-{V(x, "EndTime")}").Distinct(StringComparer.Ordinal)),
                StringComparer.Ordinal);

        var stMap = _package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var srMap = _package["ScheduleRooms"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);

        var validation = PackageValidator.Validate(_package);
        var conflicts = validation
            .Where(x => x.Severity == ValidationSeverity.Error && x.Table == "Schedule" && x.Row is >= 2)
            .Select(x => x.Row!.Value - 2)
            .ToHashSet();
        var warnings = validation
            .Where(x => x.Severity == ValidationSeverity.Warning && x.Table == "Schedule" && x.Row is >= 2)
            .Select(x => x.Row!.Value - 2)
            .ToHashSet();

        var schedIndexById = _package["Schedule"]
            .Select((r, i) => (Id: V(r, "ScheduleId"), Index: i))
            .ToDictionary(x => x.Id, x => x.Index, StringComparer.Ordinal);

        var slotLookup = new Dictionary<(string DayCode, string PairStr), List<Dictionary<string, string>>>();
        foreach (var s in _package["Schedule"])
        {
            if (groupId.Length > 0 && V(s, "GroupId") != groupId) continue;
            if (week.Length > 0 && V(s, "WeekType") != week) continue;
            var sid = V(s, "ScheduleId");
            if (teacherId.Length > 0 && !stMap.GetValueOrDefault(sid, []).Contains(teacherId)) continue;
            if (roomId.Length > 0 && !srMap.GetValueOrDefault(sid, []).Contains(roomId)) continue;

            var key = (V(s, "DayOfWeek"), V(s, "PairNumber"));
            if (!slotLookup.TryGetValue(key, out var list))
            {
                list = [];
                slotLookup[key] = list;
            }

            list.Add(s);
        }

        var visibleDays = !hasAnySchedule && !hasAnyFilter
            ? Days.ToList()
            : Days.Where(d => slotLookup.Keys.Any(k => k.DayCode == d.Code)).ToList();

        var visiblePairs = !hasAnySchedule && !hasAnyFilter
            ? Enumerable.Range(1, 4).ToList()
            : Enumerable.Range(0, 6).Where(p =>
            {
                var pStr = p.ToString(CultureInfo.InvariantCulture);
                return visibleDays.Any(d => slotLookup.ContainsKey((d.Code, pStr)));
            }).ToList();

        _grid.Columns.Add("Pair", "Пара / Звонки");
        _grid.Columns["Pair"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        _grid.Columns["Pair"]!.Width = 114;
        _grid.Columns["Pair"]!.MinimumWidth = 104;
        _grid.Columns["Pair"]!.SortMode = DataGridViewColumnSortMode.NotSortable;

        if (visibleDays.Count == 0 || visiblePairs.Count == 0)
        {
            var hintCol = new DataGridViewTextBoxColumn
            {
                Name = "EmptyHint",
                HeaderText = "Занятия не найдены",
                MinimumWidth = 240,
                FillWeight = 100f,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            _grid.Columns.Add(hintCol);
            var r = _grid.Rows.Add("—", "По выбранным фильтрам занятий нет.");
            _grid.Rows[r].Cells[1].Style.ForeColor = UiTheme.TextMuted;
            return;
        }

        foreach (var (code, title, _) in visibleDays)
        {
            var col = new DataGridViewTextBoxColumn
            {
                Name = code,
                HeaderText = title,
                Tag = code,
                MinimumWidth = 145,
                FillWeight = 100f,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            _grid.Columns.Add(col);
        }

        foreach (var pair in visiblePairs)
        {
            var pairStr = pair.ToString(CultureInfo.InvariantCulture);
            var bellText = bells.TryGetValue(pairStr, out var bt) ? $"\n{bt}" : "";
            var rowIdx = _grid.Rows.Add($"{pair} пара{bellText}");
            _grid.Rows[rowIdx].Tag = pairStr;
            _grid.Rows[rowIdx].Cells[0].Style.BackColor = UiTheme.SurfaceBg;
            _grid.Rows[rowIdx].Cells[0].Style.Font = new Font(_grid.Font, FontStyle.Bold);

            for (var dIdx = 0; dIdx < visibleDays.Count; dIdx++)
            {
                var dayCode = visibleDays[dIdx].Code;
                var items = slotLookup.GetValueOrDefault((dayCode, pairStr), [])
                    .OrderBy(s => V(s, "WeekType"))
                    .ThenBy(s => groups.GetValueOrDefault(V(s, "GroupId"), ""))
                    .ToList();

                _cellMap[(rowIdx, dIdx + 1)] = items;
                if (items.Count == 0)
                {
                    continue;
                }

                var lines = new List<string>();
                var hasConflict = false;
                var hasWarning = false;
                var allStream = true;
                foreach (var s in items)
                {
                    var sid = V(s, "ScheduleId");
                    if (schedIndexById.TryGetValue(sid, out var idx))
                    {
                        if (conflicts.Contains(idx)) hasConflict = true;
                        if (warnings.Contains(idx)) hasWarning = true;
                    }

                    if (V(s, "IsStream") != "true") allStream = false;

                    var wkTag = V(s, "WeekType") switch { "NUMERATOR" => "[Ч] ", "DENOMINATOR" => "[З] ", _ => "" };
                    var grpTag = groupId.Length == 0 ? groups.GetValueOrDefault(V(s, "GroupId"), "") + ": " : "";
                    var subTag = subgroups.TryGetValue(V(s, "SubgroupId"), out var sg) ? $"({sg}) " : "";
                    var subj = subjects.GetValueOrDefault(V(s, "SubjectId"), "?");
                    var tText = string.Join(", ", stMap.GetValueOrDefault(sid, []).Select(id => teachers.GetValueOrDefault(id, id)));
                    if (string.IsNullOrWhiteSpace(tText)) hasWarning = true;
                    var rText = V(s, "IsStream") == "true"
                        ? "поток"
                        : string.Join(", ", srMap.GetValueOrDefault(sid, []).Select(id => rooms.GetValueOrDefault(id, id)));
                    if (V(s, "IsStream") != "true" && string.IsNullOrWhiteSpace(rText)) hasWarning = true;
                    lines.Add($"{wkTag}{grpTag}{subTag}{subj} — {tText} [{rText}]".Trim());
                }

                var cell = _grid.Rows[rowIdx].Cells[dIdx + 1];
                cell.Value = string.Join("\n────────\n", lines);
                cell.Style.BackColor = hasConflict
                    ? UiTheme.ErrorBg
                    : hasWarning
                        ? UiTheme.WarningBg
                        : allStream
                            ? UiTheme.StreamBg
                            : UiTheme.AllowedBg;
                cell.Style.ForeColor = hasConflict
                    ? UiTheme.ErrorFg
                    : hasWarning
                        ? UiTheme.WarningFg
                        : allStream
                            ? UiTheme.StreamFg
                            : UiTheme.TextPrimary;
            }
        }
    }

    private (string Day, string Pair, string GroupId, List<Dictionary<string, string>> Items) CurrentSlot()
    {
        if (IsMatrixMode)
        {
            if (_grid.CurrentCell is null || _grid.CurrentCell.RowIndex < 0)
            {
                return ("MONDAY", "1", SelectedId(_groupFilter), []);
            }

            var r = _grid.CurrentCell.RowIndex;
            var c = _grid.CurrentCell.ColumnIndex;
            var tag = _grid.Rows[r].Tag as MatrixRowTag;
            var day = tag?.DayCode ?? "MONDAY";
            var pair = tag?.PairStr ?? "1";
            var gid = c >= 3 && (c - 3) < _matrixGroupIds.Count
                ? _matrixGroupIds[c - 3]
                : SelectedId(_groupFilter);
            return (day, pair, gid, _cellMap.GetValueOrDefault((r, c), []));
        }

        if (_grid.CurrentCell is null || _grid.CurrentCell.RowIndex < 0 || _grid.CurrentCell.ColumnIndex < 1)
        {
            return ("MONDAY", "1", SelectedId(_groupFilter), []);
        }

        var sr = _grid.CurrentCell.RowIndex;
        var sc = _grid.CurrentCell.ColumnIndex;
        var dayCode = _grid.Columns[sc].Tag as string ?? "MONDAY";
        var pairCode = _grid.Rows[sr].Tag as string ?? "1";
        return (dayCode, pairCode, SelectedId(_groupFilter), _cellMap.GetValueOrDefault((sr, sc), []));
    }

    private void AddAtCurrentSlot()
    {
        var (day, pair, groupId, _) = CurrentSlot();
        using var form = new LessonEditorForm(_package, null, day, pair, groupId);
        if (form.ShowDialog(this) != DialogResult.OK) return;
        PackageChanged?.Invoke(form.UpdatedPackage, "Добавлено занятие в расписание.");
    }

    private void EditAtCurrentSlot()
    {
        var (day, pair, _, items) = CurrentSlot();
        if (items.Count == 0)
        {
            AddAtCurrentSlot();
            return;
        }

        var target = items.Count == 1 ? items[0] : PickLessonInSlot(items, "Выберите занятие для редактирования", "Редактировать");
        if (target is null) return;

        using var form = new LessonEditorForm(_package, V(target, "ScheduleId"), day, pair, V(target, "GroupId"));
        if (form.ShowDialog(this) != DialogResult.OK) return;
        PackageChanged?.Invoke(form.UpdatedPackage, "Занятие обновлено.");
    }

    private Dictionary<string, string>? PickLessonInSlot(List<Dictionary<string, string>> items, string title, string buttonText)
    {
        using var picker = new Form
        {
            Text = title,
            AutoScaleMode = AutoScaleMode.Font,
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimumSize = new Size(420, 220),
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(480, 240),
            Font = new Font("Segoe UI", 9.5F)
        };
        var lb = new ListBox { Dock = DockStyle.Fill, Margin = new Padding(8) };
        var subjects = _package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var groups = _package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        foreach (var it in items)
        {
            var wk = V(it, "WeekType") switch { "NUMERATOR" => "Числитель", "DENOMINATOR" => "Знаменатель", _ => "Каждую неделю" };
            lb.Items.Add(new FilterItem(V(it, "ScheduleId"), $"{groups.GetValueOrDefault(V(it, "GroupId"), "")} | {wk} | {subjects.GetValueOrDefault(V(it, "SubjectId"), "")}"));
        }

        lb.SelectedIndex = 0;

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 50),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(10, 9, 10, 9)
        };
        var cancel = new Button { Text = "Отмена", Width = 100, Height = 30, Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var ok = new Button { Text = buttonText, Width = 150, Height = 30, Margin = new Padding(0), DialogResult = DialogResult.OK };
        UiTheme.StyleButton(ok, UiTone.Primary, bold: true);
        buttons.Controls.AddRange([ok, cancel]);

        lb.DoubleClick += (_, _) => { picker.DialogResult = DialogResult.OK; picker.Close(); };
        picker.AcceptButton = ok;
        picker.CancelButton = cancel;
        picker.Controls.AddRange([lb, buttons]);
        if (picker.ShowDialog(this) != DialogResult.OK || lb.SelectedItem is not FilterItem chosen) return null;
        return items.First(x => V(x, "ScheduleId") == chosen.Id);
    }

    private void DeleteAtCurrentSlot()
    {
        var (_, _, _, items) = CurrentSlot();
        if (items.Count == 0) return;
        var target = items.Count == 1 ? items[0] : PickLessonInSlot(items, "Выберите занятие для удаления", "Удалить выбранное");
        if (target is null) return;
        var sid = V(target, "ScheduleId");
        var linkedReps = _package["Replacements"].Count(x => V(x, "RootScheduleId") == sid);
        var repWarning = linkedReps > 0
            ? $"\n\nВнимание: на это занятие ссылаются замены ({linkedReps} шт.) — они также будут удалены, чтобы не повредить историю замен."
            : "";
        if (MessageBox.Show(this, $"Удалить выбранное занятие из расписания (и его связи с преподавателями/аудиториями)?{repWarning}", "Удаление занятия", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        var copy = _package.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(), StringComparer.Ordinal);
        var removedReps = copy["Replacements"].Where(x => V(x, "RootScheduleId") == sid).Select(x => V(x, "ReplacementId")).ToHashSet(StringComparer.Ordinal);
        copy["Schedule"].RemoveAll(x => V(x, "ScheduleId") == sid);
        copy["ScheduleTeachers"].RemoveAll(x => V(x, "ScheduleId") == sid);
        copy["ScheduleRooms"].RemoveAll(x => V(x, "ScheduleId") == sid);
        copy["Replacements"].RemoveAll(x => removedReps.Contains(V(x, "ReplacementId")));
        copy["ReplacementTeachers"].RemoveAll(x => removedReps.Contains(V(x, "ReplacementId")));
        copy["ReplacementRooms"].RemoveAll(x => removedReps.Contains(V(x, "ReplacementId")));
        PackageChanged?.Invoke(copy, "Занятие удалено.");
    }

    private void CopyDaySlot()
    {
        var (currentDay, _, currentGroupId, _) = CurrentSlot();
        var groupId = SelectedId(_groupFilter);
        if (groupId.Length == 0)
        {
            groupId = currentGroupId;
        }

        if (groupId.Length == 0)
        {
            MessageBox.Show(this, "Выберите группу в фильтре сверху (или щёлкните по столбцу нужной группы), чтобы скопировать день её расписания.", "Копирование дня", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new Form
        {
            Text = "Копировать расписание дня",
            AutoScaleMode = AutoScaleMode.Font,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(360, 155),
            MaximizeBox = false,
            MinimizeBox = false,
            Font = new Font("Segoe UI", 9.5F)
        };
        var srcBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
        var dstBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
        foreach (var (code, title, _) in Days)
        {
            srcBox.Items.Add(new FilterItem(code, title));
            dstBox.Items.Add(new FilterItem(code, title));
        }

        SelectOrDefault(srcBox, currentDay);
        dstBox.SelectedIndex = 0;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Из дня:", AutoSize = true, Margin = new Padding(0, 6, 6, 6) }, 0, 0);
        layout.Controls.Add(srcBox, 1, 0);
        layout.Controls.Add(new Label { Text = "В день:", AutoSize = true, Margin = new Padding(0, 6, 6, 6) }, 0, 1);
        layout.Controls.Add(dstBox, 1, 1);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 50),
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(10, 9, 10, 9)
        };
        var cancel = new Button { Text = "Отмена", Width = 96, Height = 30, Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var ok = new Button { Text = "Копировать", Width = 120, Height = 30, Margin = new Padding(0), DialogResult = DialogResult.OK };
        UiTheme.StyleButton(ok, UiTone.Primary, bold: true);
        buttons.Controls.AddRange([ok, cancel]);

        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        dlg.Controls.AddRange([layout, buttons]);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var srcDay = SelectedId(srcBox);
        var dstDay = SelectedId(dstBox);
        if (srcDay == dstDay) return;

        var sourceLessons = _package["Schedule"].Where(x => V(x, "GroupId") == groupId && V(x, "DayOfWeek") == srcDay).ToList();
        if (sourceLessons.Count == 0)
        {
            MessageBox.Show(this, "В исходном дне нет занятий этой группы.", "Копирование дня", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var copy = _package.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(), StringComparer.Ordinal);
        foreach (var s in sourceLessons)
        {
            var oldId = V(s, "ScheduleId");
            var newId = Guid.NewGuid().ToString("D");
            var pair = V(s, "PairNumber");
            var bell = copy["BellSchedule"].FirstOrDefault(b => V(b, "DayOfWeek") == dstDay && V(b, "PairNumber") == pair);
            var clone = new Dictionary<string, string>(s, StringComparer.Ordinal)
            {
                ["ScheduleId"] = newId,
                ["DayOfWeek"] = dstDay,
                ["StartTime"] = bell is not null ? V(bell, "StartTime") : V(s, "StartTime"),
                ["EndTime"] = bell is not null ? V(bell, "EndTime") : V(s, "EndTime")
            };
            copy["Schedule"].Add(clone);
            foreach (var st in copy["ScheduleTeachers"].Where(x => V(x, "ScheduleId") == oldId).ToList())
            {
                copy["ScheduleTeachers"].Add(new Dictionary<string, string>(st, StringComparer.Ordinal) { ["ScheduleId"] = newId });
            }

            foreach (var sr in copy["ScheduleRooms"].Where(x => V(x, "ScheduleId") == oldId).ToList())
            {
                copy["ScheduleRooms"].Add(new Dictionary<string, string>(sr, StringComparer.Ordinal) { ["ScheduleId"] = newId });
            }
        }

        var errors = PackageValidator.Validate(copy)
            .Where(x => x.Severity == ValidationSeverity.Error && x.Table is "Schedule" or "ScheduleTeachers" or "ScheduleRooms" or "BellSchedule")
            .ToArray();
        if (errors.Length > 0)
        {
            MessageBox.Show(this, "Копирование невозможно: " + string.Join(" | ", errors.Take(3).Select(x => x.Message)), "Копирование дня", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var srcTitle = Days.FirstOrDefault(d => d.Code == srcDay).Title ?? srcDay;
        var dstTitle = Days.FirstOrDefault(d => d.Code == dstDay).Title ?? dstDay;
        PackageChanged?.Invoke(copy, $"Скопировано занятий: {sourceLessons.Count} ({srcTitle} → {dstTitle}).");
    }

    private void ExportPrintable()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Экспорт печатного расписания XLSX",
            Filter = "Книга Excel (*.xlsx)|*.xlsx",
            FileName = "Печатное-расписание.xlsx",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var gid = SelectedId(_groupFilter);
            PrintableExporter.ExportWeeklyScheduleXlsx(dialog.FileName, _package, gid.Length > 0 ? gid : null);
            MessageBox.Show(this, "Печатная книга расписания сохранена.", "Экспорт XLSX", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка экспорта", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string ShortTeacherName(string fullName)
    {
        var clean = fullName.Trim();
        var idx = clean.IndexOf(' ');
        return idx > 0 ? clean[..idx] : clean;
    }

    private static string SelectedId(ComboBox box) => (box.SelectedItem as FilterItem)?.Id ?? "";

    private static void SelectOrDefault(ComboBox box, string id)
    {
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is FilterItem f && f.Id == id)
            {
                box.SelectedIndex = i;
                return;
            }
        }

        if (box.Items.Count > 0) box.SelectedIndex = 0;
    }

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();

    private static int Int(string v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
}

internal static class ControlExtensions
{
    public static void DoubleBuffered(this DataGridView grid, bool enabled)
    {
        var prop = typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        prop?.SetValue(grid, enabled, null);
    }
}
