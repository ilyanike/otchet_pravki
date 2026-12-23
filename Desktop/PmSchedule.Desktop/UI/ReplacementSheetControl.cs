using System.Globalization;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Export;
using PmSchedule.Desktop.Forms;
using PmSchedule.Desktop.Import;

namespace PmSchedule.Desktop.UI;

/// <summary>
/// Экран просмотра, ручного оформления и импорта замен на выбранную дату,
/// а также анализа занятости преподавателей, аудиторий и групп.
/// </summary>
internal sealed class ReplacementSheetControl : UserControl
{
    private sealed record PairChoice(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly DateTimePicker _datePicker = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly Label _parityLabel = new()
    {
        AutoSize = true,
        Margin = new Padding(8, 6, 8, 0),
        Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
    };
    private readonly Button _configureTermBtn = new()
    {
        Text = "Настроить семестр…",
        AutoSize = true,
        Height = 27,
        Visible = false,
        Margin = new Padding(6, 2, 0, 0)
    };

    private readonly TabControl _innerTabs = new() { Dock = DockStyle.Fill };

    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        RowHeadersVisible = false
    };

    private readonly ComboBox _occPairBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165 };
    private readonly ComboBox _occFilterBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165 };
    private readonly TextBox _occSearchBox = new() { Width = 200, PlaceholderText = "Поиск фамилии, каб., группы..." };
    private readonly Label _occTeachersTitle = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) };
    private readonly Label _occRoomsTitle = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) };
    private readonly Label _occGroupsTitle = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) };
    private readonly DataGridView _occTeachersGrid = CreateOccupancyGrid();
    private readonly DataGridView _occRoomsGrid = CreateOccupancyGrid();
    private readonly DataGridView _occGroupsGrid = CreateOccupancyGrid();

    private Dictionary<string, List<Dictionary<string, string>>> _package = PackageSchema.EmptyPackage();

    public event Action<Dictionary<string, List<Dictionary<string, string>>>, string>? PackageChanged;

    public event Action? ConfigureTermRequested;

    public ReplacementSheetControl()
    {
        BackColor = UiTheme.SurfaceBg;
        _configureTermBtn.Click += (_, _) => ConfigureTermRequested?.Invoke();
        UiTheme.StyleButton(_configureTermBtn, UiTone.Warning, bold: true);

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(10, 8, 10, 6),
            BackColor = UiTheme.CardBg
        };
        topBar.Controls.AddRange(
        [
            new Label { Text = "Дата:", AutoSize = true, Margin = new Padding(0, 6, 4, 0), Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) },
            _datePicker,
            _parityLabel,
            _configureTermBtn
        ]);

        var sheetTab = BuildSheetTab();
        var occupancyTab = BuildOccupancyTab();
        _innerTabs.TabPages.AddRange([sheetTab, occupancyTab]);

        _datePicker.ValueChanged += (_, _) =>
        {
            RenderSheet();
            RenderOccupancy();
        };

        Controls.Add(_innerTabs);
        Controls.Add(topBar);
    }

    private TabPage BuildSheetTab()
    {
        var page = new TabPage("Лист замен на дату") { BackColor = UiTheme.SurfaceBg, Padding = new Padding(6) };

        var wizardBtn = new Button { Text = "Мастер замен…", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(wizardBtn, UiTone.Primary, bold: true);
        wizardBtn.Click += (_, _) => OpenWizard();

        var importBtn = new Button { Text = "Импорт листа замен (.xlsx)…", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(importBtn, UiTone.Info, bold: true);
        importBtn.Click += (_, _) => ImportSheetXlsx();

        var deleteBtn = new Button { Text = "Удалить замену", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(deleteBtn, UiTone.Danger);
        deleteBtn.Click += (_, _) => DeleteSelected();

        var exportBtn = new Button { Text = "Печатный лист (.xlsx)…", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(exportBtn, UiTone.Neutral);
        exportBtn.Click += (_, _) => ExportSheetXlsx();

        var actionsRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(8, 6, 8, 6),
            BackColor = UiTheme.SurfaceBg
        };
        actionsRow.Controls.AddRange(
        [
            wizardBtn,
            importBtn,
            deleteBtn,
            exportBtn,
            new Label { Text = "Обозначения:", AutoSize = true, Margin = new Padding(14, 7, 2, 0), ForeColor = UiTheme.TextMuted },
            UiTheme.MakeLegendBadge("Замена", UiTheme.AllowedBg, UiTheme.AllowedFg),
            UiTheme.MakeLegendBadge("Перенос", UiTheme.WarningBg, UiTheme.WarningFg),
            UiTheme.MakeLegendBadge("Отмена", UiTheme.ErrorBg, UiTheme.ErrorFg)
        ]);

        _grid.Columns.Add("Group", "Группа");
        _grid.Columns.Add("Pair", "Пара");
        _grid.Columns.Add("Operation", "Операция");
        _grid.Columns.Add("InsteadOf", "Вместо (исходное занятие)");
        _grid.Columns.Add("Replacement", "Замена / Перенос / Отмена");
        _grid.Columns.Add("Rooms", "Кабинет");
        _grid.Columns.Add("ReplacementId", "");
        _grid.Columns["Group"]!.FillWeight = 12;
        _grid.Columns["Pair"]!.FillWeight = 10;
        _grid.Columns["Operation"]!.FillWeight = 10;
        _grid.Columns["InsteadOf"]!.FillWeight = 28;
        _grid.Columns["Replacement"]!.FillWeight = 28;
        _grid.Columns["Rooms"]!.FillWeight = 12;
        _grid.Columns["ReplacementId"]!.Visible = false;
        UiTheme.StyleGrid(_grid);

        page.Controls.Add(_grid);
        page.Controls.Add(actionsRow);
        return page;
    }

    private TabPage BuildOccupancyTab()
    {
        var page = new TabPage("Занятость преподавателей, аудиторий и групп") { BackColor = UiTheme.SurfaceBg, Padding = new Padding(6) };

        _occPairBox.Items.Add(new PairChoice("", "Все пары (сводка дня)"));
        for (var i = 0; i <= 5; i++)
        {
            _occPairBox.Items.Add(new PairChoice(i.ToString(CultureInfo.InvariantCulture), $"{i} пара"));
        }

        _occPairBox.SelectedIndex = 2;

        _occFilterBox.Items.AddRange(["Все записи", "Только свободные", "Только занятые"]);
        _occFilterBox.SelectedIndex = 0;

        var useInWizardBtn = new Button { Text = "Оформить замену с выбранным…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(useInWizardBtn, UiTone.Primary, bold: true);
        useInWizardBtn.Click += (_, _) => OpenWizardWithSelectedResource();

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(8, 6, 8, 6),
            BackColor = UiTheme.SurfaceBg
        };
        toolbar.Controls.AddRange(
        [
            new Label { Text = "Пара:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) },
            _occPairBox,
            new Label { Text = "Показ:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) },
            _occFilterBox,
            new Label { Text = "Поиск:", AutoSize = true, Margin = new Padding(10, 6, 4, 0) },
            _occSearchBox,
            useInWizardBtn,
            UiTheme.MakeLegendBadge("Свободен / Окно", UiTheme.AllowedBg, UiTheme.AllowedFg),
            UiTheme.MakeLegendBadge("Занят", UiTheme.ErrorBg, UiTheme.ErrorFg)
        ]);

        ConfigureOccupancyColumns(_occTeachersGrid, "Преподаватель", "Примечание");
        ConfigureOccupancyColumns(_occRoomsGrid, "Аудитория", "Корпус / тип");
        ConfigureOccupancyColumns(_occGroupsGrid, "Группа", "Курс");

        _occTeachersGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                OpenWizardWithSelectedResource(preferTeachers: true);
            }
        };
        _occRoomsGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                OpenWizardWithSelectedResource(preferRooms: true);
            }
        };

        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 2,
            Padding = new Padding(4)
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        split.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        split.Controls.Add(_occTeachersTitle, 0, 0);
        split.Controls.Add(_occRoomsTitle, 1, 0);
        split.Controls.Add(_occGroupsTitle, 2, 0);
        split.Controls.Add(_occTeachersGrid, 0, 1);
        split.Controls.Add(_occRoomsGrid, 1, 1);
        split.Controls.Add(_occGroupsGrid, 2, 1);

        _occPairBox.SelectedIndexChanged += (_, _) => RenderOccupancy();
        _occFilterBox.SelectedIndexChanged += (_, _) => RenderOccupancy();
        _occSearchBox.TextChanged += (_, _) => RenderOccupancy();

        page.Controls.Add(split);
        page.Controls.Add(toolbar);
        return page;
    }

    private static DataGridView CreateOccupancyGrid()
    {
        var gv = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            Margin = new Padding(0, 0, 6, 0)
        };
        UiTheme.StyleGrid(gv);
        return gv;
    }

    private static void ConfigureOccupancyColumns(DataGridView gv, string nameHeader, string extraHeader)
    {
        gv.Columns.Add("Name", nameHeader);
        gv.Columns.Add("Status", "Состояние на дату");
        gv.Columns.Add("Extra", extraHeader);
        gv.Columns.Add("ResourceId", "");
        gv.Columns["Name"]!.FillWeight = 28;
        gv.Columns["Status"]!.FillWeight = 48;
        gv.Columns["Extra"]!.FillWeight = 24;
        gv.Columns["ResourceId"]!.Visible = false;
    }

    public void Bind(Dictionary<string, List<Dictionary<string, string>>> package)
    {
        _package = package;
        RenderSheet();
        RenderOccupancy();
    }

    public void ImportFromFile(string path, IReadOnlyCollection<string>? selectedSheets = null)
        => ImportSheetXlsxCore(path, selectedSheets);

    private void RenderSheet()
    {
        _grid.Rows.Clear();
        var date = DateOnly.FromDateTime(_datePicker.Value);
        var dateIso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var day = PackageValidator.DayName(date);
        var parity = PackageValidator.GetWeekParity(date, _package["Manifest"].FirstOrDefault() ?? new(), _package["WeekCalendar"]);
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
        _parityLabel.Text = parity switch
        {
            "NUMERATOR" => $"{dayTitle}, Числитель",
            "DENOMINATOR" => $"{dayTitle}, Знаменатель",
            _ => $"{dayTitle}, неделя исключена или не задана"
        };
        _parityLabel.ForeColor = string.IsNullOrEmpty(parity)
            ? UiTheme.ErrorFg
            : parity == "NUMERATOR" ? UiTheme.AllowedFg : UiTheme.StreamFg;
        _configureTermBtn.Visible = string.IsNullOrEmpty(parity);

        var groups = _package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subjects = _package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var teachers = _package["Teachers"].ToDictionary(x => V(x, "TeacherId"), x => V(x, "DisplayName"), StringComparer.Ordinal);
        var rooms = _package["Rooms"].ToDictionary(x => V(x, "RoomId"), x => V(x, "OriginalName"), StringComparer.Ordinal);
        var sched = _package["Schedule"].ToDictionary(x => V(x, "ScheduleId"), StringComparer.Ordinal);
        var rtMap = _package["ReplacementTeachers"]
            .GroupBy(x => V(x, "ReplacementId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var rrMap = _package["ReplacementRooms"]
            .GroupBy(x => V(x, "ReplacementId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);
        var stMap = _package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);

        var activeRows = _package["Replacements"]
            .GroupBy(r => V(r, "RootScheduleId"), StringComparer.Ordinal)
            .Select(g => g.OrderBy(r => Int(V(r, "RevisionNumber"))).ToList())
            .Where(chain => chain.Count > 0)
            .Select(chain => (Tail: chain[^1], RevisionCount: chain.Count))
            .Where(x => V(x.Tail, "SourceDate") == dateIso || V(x.Tail, "TargetDate") == dateIso)
            .OrderBy(x => groups.GetValueOrDefault(V(x.Tail, "GroupId"), ""))
            .ThenBy(x => Int(V(x.Tail, "SourcePairNumber")))
            .ToList();

        foreach (var (r, revCount) in activeRows)
        {
            var repId = V(r, "ReplacementId");
            var rootId = V(r, "RootScheduleId");
            var kind = V(r, "ChangeType");
            var grp = groups.GetValueOrDefault(V(r, "GroupId"), V(r, "GroupId"));
            var pair = kind == "MOVE" && V(r, "TargetDate") == dateIso
                ? $"{V(r, "TargetPairNumber")} (перенос с {V(r, "SourceDate")})"
                : V(r, "SourcePairNumber");

            var instead = "—";
            if (sched.TryGetValue(rootId, out var baseRow))
            {
                var bs = subjects.GetValueOrDefault(V(baseRow, "SubjectId"), "");
                var bt = string.Join(", ", stMap.GetValueOrDefault(rootId, []).Select(tid => teachers.GetValueOrDefault(tid, tid)));
                instead = string.IsNullOrWhiteSpace(bt) ? bs : $"{bs} ({bt})";
            }

            string repText;
            string roomText;
            if (kind == "CANCEL")
            {
                repText = "нет (занятие отменено)";
                roomText = "";
            }
            else if (kind == "MOVE" && V(r, "SourceDate") == dateIso && V(r, "TargetDate") != dateIso)
            {
                repText = $"Перенесено на {V(r, "TargetDate")}, {V(r, "TargetPairNumber")} пара";
                roomText = "";
            }
            else
            {
                var ts = subjects.GetValueOrDefault(V(r, "TargetSubjectId"), "");
                var tt = string.Join(", ", rtMap.GetValueOrDefault(repId, []).Select(tid => teachers.GetValueOrDefault(tid, tid)));
                repText = string.IsNullOrWhiteSpace(tt) ? ts : $"{ts} ({tt})";
                roomText = V(r, "TargetIsStream") == "true"
                    ? "поток"
                    : string.Join(", ", rrMap.GetValueOrDefault(repId, []).Select(rid => rooms.GetValueOrDefault(rid, rid)));
            }

            var opBase = kind switch { "CANCEL" => "Отмена", "MOVE" => "Перенос", _ => "Замена" };
            var opTitle = revCount > 1 ? $"{opBase} (ред. {revCount})" : opBase;
            var idx = _grid.Rows.Add(grp, pair, opTitle, instead, repText, roomText, repId);
            if (kind == "CANCEL")
            {
                _grid.Rows[idx].DefaultCellStyle.BackColor = UiTheme.ErrorBg;
                _grid.Rows[idx].DefaultCellStyle.ForeColor = UiTheme.ErrorFg;
            }
            else if (kind == "MOVE")
            {
                _grid.Rows[idx].DefaultCellStyle.BackColor = UiTheme.WarningBg;
                _grid.Rows[idx].DefaultCellStyle.ForeColor = UiTheme.WarningFg;
            }
            else
            {
                _grid.Rows[idx].DefaultCellStyle.BackColor = UiTheme.AllowedBg;
                _grid.Rows[idx].DefaultCellStyle.ForeColor = UiTheme.AllowedFg;
            }
        }
    }

    private void RenderOccupancy()
    {
        var date = DateOnly.FromDateTime(_datePicker.Value);
        var pairId = (_occPairBox.SelectedItem as PairChoice)?.Id ?? "";
        var filterMode = _occFilterBox.SelectedIndex;
        var query = _occSearchBox.Text.Trim();

        List<ResourceSlotStatus> teacherRows;
        List<ResourceSlotStatus> roomRows;
        List<ResourceSlotStatus> groupRows;

        if (!string.IsNullOrEmpty(pairId))
        {
            var snap = AvailabilityService.GetDatePairOccupancy(_package, date, pairId);
            teacherRows = snap.Teachers.ToList();
            roomRows = snap.Rooms.ToList();
            groupRows = snap.Groups.ToList();
        }
        else
        {
            var snapshots = Enumerable.Range(0, 6)
                .Select(p => AvailabilityService.GetDatePairOccupancy(_package, date, p.ToString(CultureInfo.InvariantCulture)))
                .ToArray();

            teacherRows = BuildDailySummary(snapshots, s => s.Teachers);
            roomRows = BuildDailySummary(snapshots, s => s.Rooms);
            groupRows = BuildDailySummary(snapshots, s => s.Groups);
        }

        var isDailySummary = string.IsNullOrEmpty(pairId);
        FillOccupancyGrid(_occTeachersGrid, _occTeachersTitle, "Преподаватели", teacherRows, filterMode, query, isDailySummary, "Свободен", "Свободен весь день");
        FillOccupancyGrid(_occRoomsGrid, _occRoomsTitle, "Аудитории", roomRows, filterMode, query, isDailySummary, "Свободна", "Свободна весь день");
        FillOccupancyGrid(_occGroupsGrid, _occGroupsTitle, "Группы", groupRows, filterMode, query, isDailySummary, "Окно (нет пары)", "Нет пар весь день");
    }

    private static List<ResourceSlotStatus> BuildDailySummary(
        SlotOccupancySnapshot[] snapshots,
        Func<SlotOccupancySnapshot, IReadOnlyList<ResourceSlotStatus>> selector)
    {
        if (snapshots.Length == 0)
        {
            return [];
        }

        var first = selector(snapshots[0]);
        var results = new List<ResourceSlotStatus>(first.Count);
        for (var i = 0; i < first.Count; i++)
        {
            var template = first[i];
            var busyPairs = new List<string>();
            for (var p = 0; p < snapshots.Length; p++)
            {
                var item = selector(snapshots[p])[i];
                if (item.IsBusy)
                {
                    busyPairs.Add($"{p}п: {item.BusyDetails}");
                }
            }

            results.Add(new ResourceSlotStatus(
                template.ResourceId,
                template.DisplayName,
                template.ExtraInfo,
                busyPairs.Count > 0,
                busyPairs.Count > 0 ? string.Join(" | ", busyPairs) : ""));
        }

        return results;
    }

    private static void FillOccupancyGrid(
        DataGridView grid,
        Label titleLabel,
        string caption,
        List<ResourceSlotStatus> items,
        int filterMode,
        string query,
        bool isDaily,
        string freeLabel,
        string freeAllDayLabel)
    {
        grid.Rows.Clear();
        var freeCount = items.Count(x => !x.IsBusy);
        titleLabel.Text = $"{caption} (свободно {freeCount} из {items.Count})";

        foreach (var item in items)
        {
            if (filterMode == 1 && item.IsBusy)
            {
                continue;
            }

            if (filterMode == 2 && !item.IsBusy)
            {
                continue;
            }

            if (query.Length > 0
                && !item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !item.BusyDetails.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !item.ExtraInfo.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var status = item.IsBusy
                ? $"Занят: {item.BusyDetails}"
                : (isDaily ? freeAllDayLabel : freeLabel);
            var idx = grid.Rows.Add(item.DisplayName, status, item.ExtraInfo, item.ResourceId);
            grid.Rows[idx].DefaultCellStyle.BackColor = item.IsBusy ? UiTheme.ErrorBg : UiTheme.AllowedBg;
            grid.Rows[idx].DefaultCellStyle.ForeColor = item.IsBusy ? UiTheme.ErrorFg : UiTheme.AllowedFg;
        }
    }

    private bool EnsureWizardPrerequisites()
    {
        if (_package["Schedule"].Count == 0)
        {
            MessageBox.Show(this, "Основное расписание пока пусто. Сначала загрузите Excel-книгу на вкладке «3. Импорт из Excel» или добавьте занятия в сетку.", "Мастер замен", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        if (_package["BellSchedule"].Count == 0)
        {
            MessageBox.Show(this, "Не заполнено расписание звонков. Откройте вкладку «4. Справочники и звонки» → «Звонки» и заполните стандартные звонки.", "Мастер замен", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        return true;
    }

    private void OpenWizardWithSelectedResource(bool preferTeachers = false, bool preferRooms = false)
    {
        if (!EnsureWizardPrerequisites()) return;
        string? teacherId = null;
        string? roomId = null;

        if (!preferRooms && _occTeachersGrid.SelectedRows.Count > 0)
        {
            teacherId = Convert.ToString(_occTeachersGrid.SelectedRows[0].Cells["ResourceId"].Value);
        }

        if (!preferTeachers && _occRoomsGrid.SelectedRows.Count > 0)
        {
            roomId = Convert.ToString(_occRoomsGrid.SelectedRows[0].Cells["ResourceId"].Value);
        }

        using var form = new ReplacementWizardForm(
            _package,
            DateOnly.FromDateTime(_datePicker.Value),
            teacherId,
            roomId);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        PackageChanged?.Invoke(form.UpdatedPackage, "Замена добавлена через мастер замен.");
    }

    private void OpenWizard()
    {
        if (!EnsureWizardPrerequisites()) return;
        using var form = new ReplacementWizardForm(_package, DateOnly.FromDateTime(_datePicker.Value));
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        PackageChanged?.Invoke(form.UpdatedPackage, "Замена добавлена через мастер замен.");
    }

    private void ImportSheetXlsx()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Импорт листа замен (.xlsx)",
            Filter = "Книги Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        ImportSheetXlsxCore(dialog.FileName, null);
    }

    private void ImportSheetXlsxCore(string filePath, IReadOnlyCollection<string>? selectedSheets)
    {
        try
        {
            var drafts = ReplacementSheetImporter.ReadXlsx(filePath, _package, selectedSheets);
            if (drafts.Count == 0)
            {
                MessageBox.Show(this, "В книге не найдены строки замен формата «ГРУППА / ПАРА / ВМЕСТО / ЗАМЕНА».", "Импорт листа замен", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var workingPackage = _package.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(),
                StringComparer.Ordinal);
            var addedTeachers = new List<Dictionary<string, string>>();
            var addedRooms = new List<Dictionary<string, string>>();

            var scheduleEmpty = workingPackage["Schedule"].Count == 0;
            var anyParityMissing = drafts.Any(d => d.ParityMissing);
            var bannerText = scheduleEmpty
                ? "Внимание: основное расписание пока пусто, поэтому исходные занятия не сопоставлены. Сначала загрузите основное расписание на вкладке «3. Импорт из Excel»."
                : anyParityMissing
                    ? "Внимание: для части дат не задана опорная неделя (числитель/знаменатель) или неделя исключена. Закройте окно и нажмите «Настроить семестр…»."
                    : $"Найдено строк замен: {drafts.Count}. Красные строки можно исправить двойным щелчком или кнопкой «Исправить строку…».";

            using var review = new Form
            {
                Text = $"Проверка импортированного листа замен ({drafts.Count})",
                AutoScaleMode = AutoScaleMode.Font,
                FormBorderStyle = FormBorderStyle.Sizable,
                MinimumSize = new Size(860, 480),
                StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(1160, 620),
                Font = new Font("Segoe UI", 9.5F),
                BackColor = UiTheme.SurfaceBg
            };

            var bannerPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                Padding = new Padding(10, 7, 10, 7),
                BackColor = (scheduleEmpty || anyParityMissing) ? UiTheme.WarningBg : UiTheme.CardBg
            };
            bannerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bannerPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var infoLabel = new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                Text = bannerText,
                ForeColor = (scheduleEmpty || anyParityMissing) ? UiTheme.WarningFg : UiTheme.TextPrimary,
                Margin = new Padding(0, 4, 8, 2)
            };
            bannerPanel.Controls.Add(infoLabel, 0, 0);
            if (anyParityMissing)
            {
                var fixTermBtn = new Button { Text = "Настроить семестр…", AutoSize = true, Height = 27 };
                UiTheme.StyleButton(fixTermBtn, UiTone.Warning, bold: true);
                fixTermBtn.Click += (_, _) =>
                {
                    review.DialogResult = DialogResult.Cancel;
                    review.Close();
                    ConfigureTermRequested?.Invoke();
                };
                bannerPanel.Controls.Add(fixTermBtn, 1, 0);
            }

            var filterBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 185 };
            filterBox.Items.AddRange(["Все строки", "Требуют исправления", "Только готовые"]);
            filterBox.SelectedIndex = 0;

            var countersLabel = new Label { AutoSize = true, Margin = new Padding(12, 6, 4, 0), Font = new Font("Segoe UI", 9.5F, FontStyle.Bold) };

            var filterBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                Padding = new Padding(10, 4, 10, 4),
                BackColor = UiTheme.SurfaceBg
            };
            filterBar.Controls.AddRange(
            [
                new Label { Text = "Показать:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) },
                filterBox,
                countersLabel
            ]);

            var gv = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                RowHeadersVisible = true,
                RowHeadersWidth = 44
            };
            UiTheme.StyleGrid(gv);
            gv.RowPostPaint += (_, e) =>
            {
                if (e.RowIndex < 0)
                {
                    return;
                }

                TextRenderer.DrawText(
                    e.Graphics,
                    (e.RowIndex + 1).ToString(CultureInfo.InvariantCulture),
                    gv.Font,
                    new Rectangle(e.RowBounds.Left + 2, e.RowBounds.Top, gv.RowHeadersWidth - 6, e.RowBounds.Height),
                    gv.RowHeadersDefaultCellStyle.ForeColor,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            };
            gv.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Confirm", HeaderText = "Добавить" });
            gv.Columns.Add("Date", "Дата");
            gv.Columns.Add("Group", "Группа");
            gv.Columns.Add("Pair", "Пара");
            gv.Columns.Add("Type", "Операция");
            gv.Columns.Add("Instead", "Вместо");
            gv.Columns.Add("Replace", "Замена");
            gv.Columns.Add("Room", "Кабинет");
            gv.Columns.Add("Root", "Сопоставление");
            gv.Columns.Add("Warn", "Предупреждения / ошибки");
            foreach (DataGridViewColumn col in gv.Columns)
            {
                col.ReadOnly = col.Name != "Confirm";
            }

            void RefreshCounters()
            {
                var readyCount = drafts.Count(d => ReplacementSheetImporter.EvaluateReadiness(d, workingPackage, out _));
                var notReadyCount = drafts.Count - readyCount;
                var checkedCount = drafts.Count(d => d.Confirmed);
                countersLabel.Text = $"Готовы: {readyCount}   |   Требуют исправления: {notReadyCount}   |   Отмечено: {checkedCount}";
                countersLabel.ForeColor = notReadyCount > 0 ? UiTheme.WarningFg : UiTheme.AllowedFg;
            }

            void RefreshGridRow(int rowIdx)
            {
                var d = drafts[rowIdx];
                var ready = ReplacementSheetImporter.EvaluateReadiness(d, workingPackage, out var blocking);
                var opLabel = d.ChangeType == "CANCEL" ? "Отмена" : "Замена";
                var rootLabel = d.RootScheduleId.Length > 0 ? "Найдено в расписании" : "Не найдено";
                var warnText = string.IsNullOrWhiteSpace(d.Warning) ? blocking : d.Warning;

                var row = gv.Rows[rowIdx];
                row.Cells["Confirm"].Value = d.Confirmed;
                row.Cells["Date"].Value = d.SourceDate;
                row.Cells["Group"].Value = d.GroupName;
                row.Cells["Pair"].Value = d.PairNumber;
                row.Cells["Type"].Value = opLabel;
                row.Cells["Instead"].Value = d.InsteadOfText;
                row.Cells["Replace"].Value = d.ReplacementText;
                row.Cells["Room"].Value = d.RoomText;
                row.Cells["Root"].Value = rootLabel;
                row.Cells["Warn"].Value = warnText;

                row.DefaultCellStyle.BackColor = (rowIdx % 2 == 0) ? Color.White : Color.FromArgb(248, 250, 252);
                row.DefaultCellStyle.ForeColor = UiTheme.TextPrimary;
                row.Cells["Root"].Style.BackColor = d.RootScheduleId.Length > 0 ? UiTheme.AllowedBg : UiTheme.ErrorBg;
                row.Cells["Root"].Style.ForeColor = d.RootScheduleId.Length > 0 ? UiTheme.AllowedFg : UiTheme.ErrorFg;
                row.Cells["Warn"].Style.BackColor = !ready
                    ? UiTheme.ErrorBg
                    : d.GroupInherited
                        ? UiTheme.WarningBg
                        : UiTheme.AllowedBg;
                row.Cells["Warn"].Style.ForeColor = !ready
                    ? UiTheme.ErrorFg
                    : d.GroupInherited
                        ? UiTheme.WarningFg
                        : UiTheme.AllowedFg;
            }

            void ApplyFilter()
            {
                for (var i = 0; i < drafts.Count; i++)
                {
                    var ready = ReplacementSheetImporter.EvaluateReadiness(drafts[i], workingPackage, out _);
                    gv.Rows[i].Visible = filterBox.SelectedIndex switch
                    {
                        1 => !ready,
                        2 => ready,
                        _ => true
                    };
                }
            }

            for (var i = 0; i < drafts.Count; i++)
            {
                var d = drafts[i];
                var ready = ReplacementSheetImporter.EvaluateReadiness(d, workingPackage, out _);
                d.Confirmed = ready && !d.GroupInherited;
                gv.Rows.Add();
                RefreshGridRow(i);
            }

            RefreshCounters();

            gv.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (gv.IsCurrentCellDirty && gv.CurrentCell is DataGridViewCheckBoxCell)
                {
                    gv.CommitEdit(DataGridViewDataErrorContexts.Commit);
                }
            };
            gv.CellValueChanged += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < drafts.Count && e.ColumnIndex == gv.Columns["Confirm"]!.Index)
                {
                    drafts[e.RowIndex].Confirmed = Convert.ToBoolean(gv.Rows[e.RowIndex].Cells["Confirm"].Value);
                    RefreshCounters();
                }
            };

            void EditSelectedRow()
            {
                if (gv.SelectedRows.Count == 0 && gv.CurrentRow is null)
                {
                    return;
                }

                var idx = gv.SelectedRows.Count > 0 ? gv.SelectedRows[0].Index : gv.CurrentRow!.Index;
                if (idx < 0 || idx >= drafts.Count)
                {
                    return;
                }

                var draft = drafts[idx];
                using var editor = new DraftReplacementEditForm(workingPackage, draft);
                if (editor.ShowDialog(review) != DialogResult.OK)
                {
                    return;
                }

                if (editor.AddedTeachers.Count > 0)
                {
                    workingPackage["Teachers"].AddRange(editor.AddedTeachers);
                    addedTeachers.AddRange(editor.AddedTeachers);
                }

                if (editor.AddedRooms.Count > 0)
                {
                    workingPackage["Rooms"].AddRange(editor.AddedRooms);
                    addedRooms.AddRange(editor.AddedRooms);
                }

                var subjName = workingPackage["Subjects"]
                    .FirstOrDefault(x => V(x, "SubjectId") == draft.TargetSubjectId)?
                    .GetValueOrDefault("ShortName", "") ?? "";
                var teacherNames = draft.TargetTeacherIds
                    .Select(tid => workingPackage["Teachers"].FirstOrDefault(x => V(x, "TeacherId") == tid)?
                    .GetValueOrDefault("DisplayName", "") ?? tid);
                draft.ReplacementText = draft.ChangeType == "CANCEL"
                    ? "нет"
                    : $"{subjName} ({string.Join("; ", teacherNames)})";
                draft.RoomText = draft.ChangeType == "CANCEL"
                    ? ""
                    : draft.TargetIsStream == "true"
                        ? "поток"
                        : string.Join("; ", draft.TargetRoomIds
                            .Select(rid => workingPackage["Rooms"].FirstOrDefault(x => V(x, "RoomId") == rid)?
                            .GetValueOrDefault("OriginalName", "") ?? rid));

                RefreshGridRow(idx);
                ApplyFilter();
                RefreshCounters();
            }

            gv.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex != gv.Columns["Confirm"]!.Index)
                {
                    EditSelectedRow();
                }
            };
            filterBox.SelectedIndexChanged += (_, _) => ApplyFilter();

            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(0, 52),
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(10, 8, 10, 10),
                Margin = new Padding(0),
                BackColor = UiTheme.SurfaceBg
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var leftButtons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = new Padding(0),
                Anchor = AnchorStyles.Left
            };
            var selectReadyBtn = new Button { Text = "Отметить готовые", AutoSize = true, Height = 32, Margin = new Padding(0, 0, 6, 0) };
            UiTheme.StyleButton(selectReadyBtn, UiTone.Info);
            selectReadyBtn.Click += (_, _) =>
            {
                for (var i = 0; i < drafts.Count; i++)
                {
                    var ready = ReplacementSheetImporter.EvaluateReadiness(drafts[i], workingPackage, out _);
                    drafts[i].Confirmed = ready;
                    gv.Rows[i].Cells["Confirm"].Value = ready;
                }

                RefreshCounters();
            };

            var clearAllBtn = new Button { Text = "Снять все", AutoSize = true, Height = 32, Margin = new Padding(0, 0, 6, 0) };
            UiTheme.StyleButton(clearAllBtn, UiTone.Neutral);
            clearAllBtn.Click += (_, _) =>
            {
                for (var i = 0; i < drafts.Count; i++)
                {
                    drafts[i].Confirmed = false;
                    gv.Rows[i].Cells["Confirm"].Value = false;
                }

                RefreshCounters();
            };

            var editBtn = new Button { Text = "Исправить строку…", AutoSize = true, Height = 32, Margin = new Padding(0) };
            UiTheme.StyleButton(editBtn, UiTone.Warning, bold: true);
            editBtn.Click += (_, _) => EditSelectedRow();

            leftButtons.Controls.AddRange([selectReadyBtn, clearAllBtn, editBtn]);

            var rightButtons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0)
            };
            var cancel = new Button { Text = "Отмена", Width = 100, Height = 32, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
            UiTheme.StyleButton(cancel, UiTone.Neutral);
            var apply = new Button { Text = "Добавить отмеченные", Width = 195, Height = 32, Margin = new Padding(0) };
            UiTheme.StyleButton(apply, UiTone.Primary, bold: true);

            Dictionary<string, List<Dictionary<string, string>>>? validatedCandidate = null;
            var appliedCount = 0;
            string? firstAppliedDate = null;

            apply.Click += (_, _) =>
            {
                var checkedIndices = Enumerable.Range(0, drafts.Count).Where(i => drafts[i].Confirmed).ToList();
                if (checkedIndices.Count == 0)
                {
                    MessageBox.Show(review, "Не отмечена ни одна строка в столбце «Добавить».", "Импорт листа замен", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var unreadyMessages = new List<string>();
                foreach (var idx in checkedIndices)
                {
                    if (!ReplacementSheetImporter.EvaluateReadiness(drafts[idx], workingPackage, out var blockingReason))
                    {
                        unreadyMessages.Add($"• Строка {idx + 1} ({drafts[idx].GroupName}, {drafts[idx].PairNumber} пара): {blockingReason}");
                    }
                }

                if (unreadyMessages.Count > 0)
                {
                    MessageBox.Show(
                        review,
                        "Часть отмеченных строк ещё не готова к добавлению:\n\n"
                        + string.Join("\n", unreadyMessages.Take(6))
                        + "\n\nИсправьте эти строки кнопкой «Исправить строку…» или снимите с них галочку.",
                        "Требуется уточнение строк",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                var candidate = workingPackage.ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(),
                    StringComparer.Ordinal);

                var added = 0;
                foreach (var idx in checkedIndices)
                {
                    var d = drafts[idx];
                    ReplacementSheetImporter.ResolveExistingChain(
                        d.RootScheduleId,
                        d.SourceDate,
                        d.PairNumber,
                        candidate,
                        out var prevRepId,
                        out var revNum,
                        out var chainError);
                    if (!string.IsNullOrEmpty(chainError))
                    {
                        MessageBox.Show(
                            review,
                            $"Строка {idx + 1} ({d.GroupName}, {d.PairNumber} пара): {chainError}.",
                            "Конфликт истории замен",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }

                    var repId = Guid.NewGuid().ToString("D");
                    var isCancel = d.ChangeType == "CANCEL";
                    candidate["Replacements"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["ReplacementId"] = repId,
                        ["RootScheduleId"] = d.RootScheduleId,
                        ["PreviousReplacementId"] = prevRepId,
                        ["RevisionNumber"] = revNum.ToString(CultureInfo.InvariantCulture),
                        ["ChangeType"] = d.ChangeType,
                        ["SourceDate"] = d.SourceDate,
                        ["SourcePairNumber"] = d.PairNumber,
                        ["GroupId"] = d.GroupId,
                        ["SubgroupId"] = d.SubgroupId,
                        ["TargetDate"] = isCancel ? "" : d.SourceDate,
                        ["TargetPairNumber"] = isCancel ? "" : d.TargetPairNumber,
                        ["TargetSubjectId"] = isCancel ? "" : d.TargetSubjectId,
                        ["TargetLessonTypeId"] = isCancel ? "" : d.TargetLessonTypeId,
                        ["TargetIsStream"] = isCancel ? "" : d.TargetIsStream,
                        ["TargetStreamSessionId"] = isCancel || d.TargetIsStream != "true" ? "" : d.TargetStreamSessionId,
                        ["Comment"] = "",
                        ["RecordedAt"] = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)
                    });
                    if (!isCancel)
                    {
                        for (var t = 0; t < d.TargetTeacherIds.Count; t++)
                        {
                            candidate["ReplacementTeachers"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["ReplacementId"] = repId,
                                ["TeacherId"] = d.TargetTeacherIds[t],
                                ["Sequence"] = t.ToString(CultureInfo.InvariantCulture)
                            });
                        }

                        if (d.TargetIsStream != "true")
                        {
                            for (var r = 0; r < d.TargetRoomIds.Count; r++)
                            {
                                candidate["ReplacementRooms"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                                {
                                    ["ReplacementId"] = repId,
                                    ["RoomId"] = d.TargetRoomIds[r],
                                    ["Sequence"] = r.ToString(CultureInfo.InvariantCulture)
                                });
                            }
                        }
                    }

                    firstAppliedDate ??= d.SourceDate;
                    added++;
                }

                var errors = PackageValidator.Validate(candidate)
                    .Where(x => x.Severity == ValidationSeverity.Error && x.Table is "Replacements" or "ReplacementTeachers" or "ReplacementRooms")
                    .ToArray();
                if (errors.Length > 0)
                {
                    MessageBox.Show(
                        review,
                        "Не удалось добавить замены из листа:\n\n" + string.Join("\n", errors.Take(5).Select(x => "• " + x.Message)),
                        "Проверка замен",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                validatedCandidate = candidate;
                appliedCount = added;
                review.DialogResult = DialogResult.OK;
                review.Close();
            };

            rightButtons.Controls.Add(cancel);
            rightButtons.Controls.Add(apply);
            bottom.Controls.Add(leftButtons, 0, 0);
            bottom.Controls.Add(rightButtons, 1, 0);

            bannerPanel.Dock = DockStyle.Fill;
            filterBar.Dock = DockStyle.Fill;
            var rootLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Margin = new Padding(0)
            };
            rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.Controls.Add(bannerPanel, 0, 0);
            rootLayout.Controls.Add(filterBar, 0, 1);
            rootLayout.Controls.Add(gv, 0, 2);
            rootLayout.Controls.Add(bottom, 0, 3);

            review.AcceptButton = apply;
            review.CancelButton = cancel;
            review.Controls.Add(rootLayout);
            if (review.ShowDialog(this) != DialogResult.OK || validatedCandidate is null)
            {
                return;
            }

            if (firstAppliedDate is not null
                && DateOnly.TryParseExact(firstAppliedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var importedDate))
            {
                _datePicker.Value = importedDate.ToDateTime(TimeOnly.MinValue);
            }

            var addedResourcesNote = addedTeachers.Count + addedRooms.Count > 0
                ? $" (добавлено в справочники: преп. {addedTeachers.Count}, ауд. {addedRooms.Count})"
                : "";
            PackageChanged?.Invoke(validatedCandidate, $"Импортировано замен из листа: {appliedCount}{addedResourcesNote}.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка импорта листа замен", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void DeleteSelected()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            return;
        }

        var repId = Convert.ToString(_grid.SelectedRows[0].Cells["ReplacementId"].Value) ?? "";
        if (repId.Length == 0)
        {
            return;
        }

        if (_package["Replacements"].Any(x => V(x, "PreviousReplacementId") == repId))
        {
            MessageBox.Show(this, "Нельзя удалить промежуточную редакцию, на которую ссылается более новая запись истории.", "Удаление замены", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (MessageBox.Show(this, "Удалить выбранную запись замены?", "Удаление", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        var copy = _package.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(), StringComparer.Ordinal);
        copy["Replacements"].RemoveAll(x => V(x, "ReplacementId") == repId);
        copy["ReplacementTeachers"].RemoveAll(x => V(x, "ReplacementId") == repId);
        copy["ReplacementRooms"].RemoveAll(x => V(x, "ReplacementId") == repId);
        PackageChanged?.Invoke(copy, "Запись замены удалена.");
    }

    private void ExportSheetXlsx()
    {
        var date = DateOnly.FromDateTime(_datePicker.Value);
        using var dialog = new SaveFileDialog
        {
            Title = "Экспорт печатного листа замен XLSX",
            Filter = "Книга Excel (*.xlsx)|*.xlsx",
            FileName = $"Замены-{date:yyyy-MM-dd}.xlsx",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            PrintableExporter.ExportDailyReplacementsXlsx(dialog.FileName, date, _package);
            MessageBox.Show(this, "Печатный лист замен сохранён.", "Экспорт XLSX", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Ошибка экспорта", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();

    private static int Int(string v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
