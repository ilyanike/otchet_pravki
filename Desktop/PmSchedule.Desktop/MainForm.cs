using System.Data;
using System.Globalization;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Export;
using PmSchedule.Desktop.Forms;
using PmSchedule.Desktop.Import;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop;

/// <summary>
/// Главное рабочее окно составителя расписания Политехнического колледжа БГТУ.
/// </summary>
internal sealed partial class MainForm : Form
{
    private static readonly IReadOnlyDictionary<string, string> TableCaptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Manifest"] = "Паспорт набора",
        ["WeekCalendar"] = "Календарь недель",
        ["BellSchedule"] = "Расписание звонков",
        ["Groups"] = "Учебные группы",
        ["Teachers"] = "Преподаватели",
        ["LessonTypes"] = "Типы занятий",
        ["Subjects"] = "Дисциплины",
        ["RoomTypes"] = "Типы помещений",
        ["Rooms"] = "Аудитории",
        ["Subgroups"] = "Подгруппы",
        ["Schedule"] = "Основное расписание",
        ["ScheduleTeachers"] = "Преподаватели занятий",
        ["ScheduleRooms"] = "Аудитории занятий",
        ["Replacements"] = "Листы замен",
        ["ReplacementTeachers"] = "Преподаватели замен",
        ["ReplacementRooms"] = "Аудитории замен"
    };

    private static readonly IReadOnlyDictionary<string, string> FieldCaptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["SchemaVersion"] = "Версия формата",
        ["DatasetId"] = "Код набора",
        ["AcademicYear"] = "Учебный год",
        ["Semester"] = "Семестр",
        ["TermStartDate"] = "Начало периода",
        ["TermEndDate"] = "Конец периода",
        ["PublishedAt"] = "Дата публикации",
        ["WeekAnchorDate"] = "Опорная дата недели",
        ["AnchorWeekType"] = "Тип опорной недели",
        ["WeekStartDate"] = "Понедельник недели",
        ["IsExcluded"] = "Неделя исключена",
        ["WeekTypeOverride"] = "Ручной тип недели",
        ["DayOfWeek"] = "День недели",
        ["PairNumber"] = "Пара",
        ["StartTime"] = "Начало",
        ["EndTime"] = "Окончание",
        ["GroupId"] = "Учебная группа",
        ["FullName"] = "Название",
        ["ShortName"] = "Краткое название",
        ["Course"] = "Курс",
        ["Specialty"] = "Специальность",
        ["StudyForm"] = "Форма обучения",
        ["IsActive"] = "Активна",
        ["TeacherId"] = "Преподаватель",
        ["LastName"] = "Фамилия",
        ["FirstName"] = "Имя",
        ["MiddleName"] = "Отчество",
        ["DisplayName"] = "Отображаемое ФИО",
        ["Notes"] = "Примечания",
        ["LessonTypeId"] = "Тип занятия",
        ["Name"] = "Название",
        ["Sequence"] = "Порядок",
        ["SubjectId"] = "Дисциплина",
        ["Code"] = "Код",
        ["IsStream"] = "Потоковое",
        ["RoomTypeId"] = "Тип помещения",
        ["RoomId"] = "Аудитория",
        ["OriginalName"] = "Аудитория",
        ["RoomNumber"] = "Номер",
        ["Building"] = "Корпус",
        ["Description"] = "Описание",
        ["Capacity"] = "Вместимость",
        ["SubgroupId"] = "Подгруппа",
        ["Comment"] = "Примечание",
        ["StreamSessionId"] = "Код потока",
        ["WeekType"] = "Чётность недели",
        ["ScheduleId"] = "Код занятия",
        ["ReplacementId"] = "Код замены",
        ["RootScheduleId"] = "Исходное занятие",
        ["PreviousReplacementId"] = "Предыдущая версия",
        ["RevisionNumber"] = "Редакция",
        ["ChangeType"] = "Операция",
        ["SourceDate"] = "Исходная дата",
        ["SourcePairNumber"] = "Исходная пара",
        ["TargetDate"] = "Целевая дата",
        ["TargetPairNumber"] = "Целевая пара",
        ["TargetSubjectId"] = "Итоговая дисциплина",
        ["TargetLessonTypeId"] = "Итоговый тип занятия",
        ["TargetIsStream"] = "Итоговое потоковое",
        ["TargetStreamSessionId"] = "Код итогового потока",
        ["RecordedAt"] = "Дата записи"
    };

    private static readonly string[] DictionaryTabOrder = ["Groups", "Teachers", "Subjects", "Rooms", "BellSchedule", "WeekCalendar"];
    private static readonly string[] ExpertTabOrder = ["Manifest", "Subgroups", "LessonTypes", "RoomTypes", "Schedule", "ScheduleTeachers", "ScheduleRooms", "Replacements", "ReplacementTeachers", "ReplacementRooms"];
    private static readonly HashSet<string> DictionaryTables = new(StringComparer.Ordinal)
    {
        "Groups", "Teachers", "LessonTypes", "Subjects", "RoomTypes", "Rooms", "Subgroups"
    };
    private static readonly HashSet<string> HiddenGuidColumns = new(StringComparer.Ordinal)
    {
        "GroupId", "TeacherId", "SubjectId", "RoomId", "SubgroupId"
    };
    private static readonly IReadOnlyDictionary<string, HashSet<string>> NormalHiddenColumns = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        ["Groups"] = new(StringComparer.Ordinal) { "ShortName", "StudyForm" },
        ["Teachers"] = new(StringComparer.Ordinal) { "DisplayName", "Notes" },
        ["Subjects"] = new(StringComparer.Ordinal) { "ShortName", "Code", "Notes" },
        ["Rooms"] = new(StringComparer.Ordinal) { "RoomNumber", "Description", "Capacity" }
    };

    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new Point(12, 6) };
    private readonly TabControl _dictTabs = new() { Dock = DockStyle.Fill };
    private readonly TabControl _expertTabs = new() { Dock = DockStyle.Fill };
    private readonly TabControl _importInnerTabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage _scheduleTab = new("1. Расписание (сетка)") { Name = "schedule_view" };
    private readonly TabPage _replacementsTab = new("2. Замены на дату") { Name = "replacements_view" };
    private readonly TabPage _importTab = new("3. Импорт из Excel") { Name = "import_view" };
    private readonly TabPage _dictTab = new("4. Справочники и звонки") { Name = "dictionaries_view" };
    private readonly TabPage _publishTab = new("5. Проверка и публикация") { Name = "publish_view" };
    private readonly TabPage _expertTab = new("Служебные таблицы") { Name = "expert_view" };
    private readonly Dictionary<string, TabPage> _tablePages = new(StringComparer.Ordinal);

    private readonly ScheduleGridControl _scheduleGridView = new() { Dock = DockStyle.Fill };
    private readonly ReplacementSheetControl _replacementSheetView = new() { Dock = DockStyle.Fill };

    private DataGridView? _issueGrid;
    private DataGridView? _rawDraftGrid;
    private DataGridView? _lessonDraftGrid;
    private Panel? _transferIssuesPanel;
    private Label? _transferIssuesTitle;
    private DataGridView? _transferIssuesGrid;
    private CheckBox? _onlyErrorsCheck;
    private Label? _importSummaryLabel;
    private Label? _publishSummaryLabel;
    private ToolStripMenuItem? _expertMenuItem;
    private Panel? _publishCard;
    private readonly ToolStripStatusLabel _status = new("Откройте пакет расписания или импортируйте книгу Excel.") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    private readonly Dictionary<string, DataTable> _data = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DataGridView> _grids = new(StringComparer.Ordinal);
    private Dictionary<string, List<Dictionary<string, string>>> _package = PackageSchema.EmptyPackage();
    private string? _loadedFrom;
    private bool _dirty;
    private string _searchQuery = "";
    private bool _expertMode;
    private ImportDraft? _draft;
    private DataTable? _draftTable;
    private DataTable? _lessonDraftTable;
    private bool _draftDirty;
    private readonly System.Windows.Forms.Timer _validationTimer = new() { Interval = 350 };
    private readonly AppSettings _settings = AppSettings.Load();
    private bool _lookupRefreshPending;
    private bool _suppressDraftSync;
    private bool _suppressTableEvents;
    private Label? _dictHintLabel;
    private Button? _dictFillBellsBtn;
    private ToolStrip? _topToolbar;
    private ToolStripButton? _importToolbarBtn;
    private ToolStripButton? _publishToolbarBtn;
    private ToolStripButton? _helpToolbarBtn;
    private ToolStripButton? _tutorialToolbarBtn;
    private OnboardingTourOverlay? _activeTourOverlay;

    public MainForm()
    {
        Text = "Расписание ПК БГТУ — рабочее место учебной части";
        AutoScaleMode = AutoScaleMode.Font;
        Font = new Font("Segoe UI", 9.5F);
        BackColor = UiTheme.SurfaceBg;
        KeyPreview = true;
        StartPosition = FormStartPosition.CenterScreen;

        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        MinimumSize = new Size(Math.Min(1100, area.Width - 20), Math.Min(680, area.Height - 20));
        Size = new Size(Math.Min(1380, area.Width - 40), Math.Min(860, area.Height - 40));
        WindowState = FormWindowState.Maximized;

        _validationTimer.Tick += (_, _) =>
        {
            _validationTimer.Stop();
            ValidatePackage(showMessage: false);
            if (_lookupRefreshPending)
            {
                _lookupRefreshPending = false;
                ConfigureLookupColumns();
            }

            _scheduleGridView.Bind(_package);
            _replacementSheetView.Bind(_package);
        };

        var top = BuildToolbar();
        var status = new StatusStrip();
        status.Items.Add(_status);
        Controls.Add(_tabs);
        Controls.Add(status);
        Controls.Add(top);
        status.Dock = DockStyle.Bottom;
        top.Dock = DockStyle.Top;

        _scheduleGridView.PackageChanged += ApplyExternalPackageUpdate;
        _replacementSheetView.PackageChanged += ApplyExternalPackageUpdate;
        _replacementSheetView.ConfigureTermRequested += OpenTermSettings;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F1)
            {
                e.Handled = true;
                OpenHelp();
            }
        };

        BuildTabs();
        LoadDataTables(PackageSchema.EmptyPackage());
        UpdatePublishSummary(PackageValidator.Validate(_package));

        Shown += (_, _) =>
        {
            if (!_settings.TutorialCompleted)
            {
                BeginInvoke(StartOnboardingTour);
            }
        };
    }

    private ToolStrip BuildToolbar()
    {
        var top = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            ImageScalingSize = new Size(18, 18),
            Padding = new Padding(8, 6, 8, 6),
            BackColor = Color.White,
            CanOverflow = true
        };
        _topToolbar = top;

        _importToolbarBtn = Button("Импорт из Excel…", (_, _) => ImportSourceWorkbook(), bold: true);
        _importToolbarBtn.ForeColor = UiTheme.InfoFill;
        top.Items.Add(_importToolbarBtn);
        top.Items.Add(Button("Открыть пакет…", (_, _) => OpenPackage()));
        _publishToolbarBtn = Button("Сохранить и опубликовать…", (_, _) => PublishPackage(), bold: true);
        _publishToolbarBtn.ForeColor = UiTheme.PrimaryFill;
        top.Items.Add(_publishToolbarBtn);
        top.Items.Add(Button("Печать в Excel…", (_, _) => ExportWeeklyPrintable()));
        top.Items.Add(new ToolStripSeparator());

        var more = new ToolStripDropDownButton("Дополнительно") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        more.DropDownItems.Add("Параметры семестра и звонков…", null, (_, _) => OpenTermSettings());
        more.DropDownItems.Add("Заполнить стандартные звонки (пары 0–5)", null, (_, _) => FillStandardBells());
        more.DropDownItems.Add("Проверить расписание", null, (_, _) => ValidatePackage(showMessage: true));
        more.DropDownItems.Add("Новый пустой пакет", null, (_, _) => NewPackage());
        more.DropDownItems.Add(new ToolStripSeparator());
        more.DropDownItems.Add("Резервные копии…", null, (_, _) => OpenBackupManager());
        more.DropDownItems.Add("Настройки папок…", null, (_, _) => OpenSettings());
        more.DropDownItems.Add(new ToolStripSeparator());

        _expertMenuItem = new ToolStripMenuItem("Расширенный режим (служебные таблицы)") { CheckOnClick = true };
        _expertMenuItem.CheckedChanged += (_, _) => ToggleExpertMode(_expertMenuItem.Checked);
        more.DropDownItems.Add(_expertMenuItem);
        top.Items.Add(more);

        _helpToolbarBtn = Button("Руководство (F1)", (_, _) => OpenHelp());
        top.Items.Add(_helpToolbarBtn);
        _tutorialToolbarBtn = Button("Обучение", (_, _) => StartOnboardingTour(), bold: true);
        _tutorialToolbarBtn.ForeColor = UiTheme.WarningFill;
        top.Items.Add(_tutorialToolbarBtn);
        top.Items.Add(new ToolStripSeparator());
        top.Items.Add(new ToolStripLabel("Поиск:"));
        var search = new ToolStripTextBox { AutoSize = false, Width = 190, ToolTipText = "Поиск по группе, преподавателю, дисциплине или аудитории" };
        search.TextChanged += (_, _) => ApplySearch(search.Text);
        top.Items.Add(search);
        top.Items.Add(Button("×", (_, _) => { search.Clear(); ApplySearch(""); }));
        _tabs.SelectedIndexChanged += (_, _) => ApplySearch(search.Text);
        return top;
    }

    private static ToolStripButton Button(string text, EventHandler click, bool bold = false)
    {
        var button = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text };
        if (bold)
        {
            button.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        }

        button.Click += click;
        return button;
    }

    private void BuildTabs()
    {
        _scheduleTab.Controls.Add(_scheduleGridView);
        _replacementsTab.Controls.Add(_replacementSheetView);
        BuildImportTab();
        BuildDictionariesTab();
        BuildPublishTab();
        BuildTableGrids();

        _tabs.TabPages.AddRange([_scheduleTab, _replacementsTab, _importTab, _dictTab, _publishTab]);
    }

    private void BuildPublishTab()
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(14, 10, 14, 10),
            BackColor = UiTheme.SurfaceBg
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _publishCard = card;

        _publishSummaryLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = UiTheme.TextPrimary
        };

        var buttonsFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0) };
        var termBtn = new Button { Text = "Параметры семестра и звонков…", AutoSize = true, Height = 32, Margin = new Padding(0, 0, 8, 0) };
        UiTheme.StyleButton(termBtn, UiTone.Info);
        termBtn.Click += (_, _) => OpenTermSettings();
        var validateBtn = new Button { Text = "Проверить сейчас", AutoSize = true, Height = 32, Margin = new Padding(0, 0, 8, 0) };
        UiTheme.StyleButton(validateBtn, UiTone.Neutral);
        validateBtn.Click += (_, _) => ValidatePackage(showMessage: true);
        var publishBtn = new Button
        {
            Text = "Сохранить и опубликовать CSV + XLSX…",
            AutoSize = true,
            Height = 32
        };
        UiTheme.StyleButton(publishBtn, UiTone.Primary, bold: true);
        publishBtn.Click += (_, _) => PublishPackage();
        buttonsFlow.Controls.AddRange([termBtn, validateBtn, publishBtn]);

        card.Controls.Add(_publishSummaryLabel, 0, 0);
        card.Controls.Add(buttonsFlow, 0, 1);

        var issueGrid = new DataGridView
        {
            Name = "IssueGrid",
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        UiTheme.StyleGrid(issueGrid);
        AttachRowNumbers(issueGrid, 44);
        _issueGrid = issueGrid;
        issueGrid.Columns.Add("Severity", "Важность");
        issueGrid.Columns.Add("Code", "Код");
        issueGrid.Columns.Add("Table", "Раздел");
        issueGrid.Columns.Add("Row", "№ строки");
        issueGrid.Columns.Add("Message", "Что нужно исправить");
        issueGrid.Columns.Add("TableKey", "");
        issueGrid.Columns["Severity"]!.FillWeight = 14;
        issueGrid.Columns["Code"]!.FillWeight = 15;
        issueGrid.Columns["Code"]!.Visible = _expertMode;
        issueGrid.Columns["Table"]!.FillWeight = 18;
        issueGrid.Columns["Row"]!.FillWeight = 9;
        issueGrid.Columns["Message"]!.FillWeight = 44;
        issueGrid.Columns["TableKey"]!.Visible = false;
        issueGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || issueGrid.Rows[e.RowIndex].Cells["TableKey"].Value is not string table)
            {
                return;
            }

            if (table == "Manifest" && !_expertMode)
            {
                OpenTermSettings();
                return;
            }

            if (!_grids.TryGetValue(table, out var target))
            {
                return;
            }

            SelectTablePage(table);
            if (int.TryParse(Convert.ToString(issueGrid.Rows[e.RowIndex].Cells["Row"].Value), out var uiRow) && uiRow >= 1 && uiRow - 1 < target.Rows.Count)
            {
                var firstVisibleCol = target.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Visible)?.Index ?? 0;
                target.CurrentCell = target.Rows[uiRow - 1].Cells[firstVisibleCol];
                target.FirstDisplayedScrollingRowIndex = Math.Max(0, uiRow - 1);
            }
        };

        _publishTab.Controls.Add(issueGrid);
        _publishTab.Controls.Add(card);
    }

    private void ToggleExpertMode(bool enabled)
    {
        _expertMode = enabled;
        if (enabled)
        {
            if (!_tabs.TabPages.Contains(_expertTab))
            {
                _tabs.TabPages.Add(_expertTab);
            }
        }
        else
        {
            if (_tabs.TabPages.Contains(_expertTab))
            {
                _tabs.TabPages.Remove(_expertTab);
            }
        }

        ApplyGridColumnVisibility();
        if (_issueGrid?.Columns.Contains("Code") == true)
        {
            _issueGrid.Columns["Code"]!.Visible = enabled;
        }

        _status.Text = enabled
            ? "Включён расширенный режим: отображаются служебные таблицы и коды."
            : "Обычный режим: отображаются основные рабочие разделы.";
    }

    private void NewPackage()
    {
        if (!MayDiscard()) return;
        LoadDataTables(PackageSchema.EmptyPackage());
        _loadedFrom = null;
        _dirty = true;
        ValidatePackage(showMessage: false);
        _status.Text = "Создан новый пакет. Задайте параметры семестра перед публикацией.";
    }

    private void OpenPackage()
    {
        if (!MayDiscard()) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Открыть пакет расписания (XLSX или CSV)",
            Filter = "Пакет расписания (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var package = Path.GetExtension(dialog.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase)
                ? PackageIO.Read(Path.GetDirectoryName(dialog.FileName)!)
                : PackageIO.Read(dialog.FileName);
            LoadDataTables(package);
            _loadedFrom = dialog.FileName;
            _settings.LastWorkingPath = Path.GetExtension(dialog.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(dialog.FileName)!
                : dialog.FileName;
            _settings.Save();
            _dirty = false;
            ValidatePackage(showMessage: false);
            var errors = PackageValidator.Validate(_package).Count(x => x.Severity == ValidationSeverity.Error);
            _status.Text = $"Пакет открыт: {Path.GetFileName(dialog.FileName)}. Ошибок проверки: {errors}.";
        }
        catch (Exception ex)
        {
            ShowError("Не удалось открыть пакет", ex);
        }
    }

    private void OpenTermSettings()
    {
        CommitGridEdits();
        using var form = new TermSettingsForm(_package);
        if (form.ShowDialog(this) != DialogResult.OK) return;
        LoadDataTables(form.UpdatedPackage);
        _dirty = true;
        ValidatePackage(showMessage: false);
        _status.Text = form.AddedBellsCount > 0
            ? $"Параметры семестра обновлены; добавлено слотов звонков: {form.AddedBellsCount}."
            : "Параметры семестра обновлены.";
    }

    private void FillStandardBells()
    {
        CommitGridEdits();
        var added = LegacyScheduleImporter.EnsureDefaultBellSchedule(_package);
        if (added == 0)
        {
            MessageBox.Show(this, "Все 36 стандартных слотов звонков (Пн–Сб, пары 0–5) уже присутствуют.", "Расписание звонков", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ReloadOneTable("BellSchedule");
        _dirty = true;
        ValidatePackage(showMessage: false);
        _status.Text = $"Добавлено стандартных слотов звонков: {added}.";
    }

    private void PublishPackage()
    {
        CommitGridEdits();
        var manifest = _package["Manifest"].FirstOrDefault();
        if (manifest is null ||
            string.IsNullOrWhiteSpace(manifest.GetValueOrDefault("AcademicYear")) ||
            string.IsNullOrWhiteSpace(manifest.GetValueOrDefault("Semester")) ||
            string.IsNullOrWhiteSpace(manifest.GetValueOrDefault("WeekAnchorDate")) ||
            string.IsNullOrWhiteSpace(manifest.GetValueOrDefault("AnchorWeekType")))
        {
            var answer = MessageBox.Show(
                this,
                "Перед публикацией нужно указать параметры семестра (учебный год, семестр и опорную неделю для числителя/знаменателя).\n\nОткрыть окно настройки сейчас?",
                "Параметры семестра не заполнены",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (answer == DialogResult.Yes)
            {
                OpenTermSettings();
            }
            else
            {
                _tabs.SelectedTab = _publishTab;
                return;
            }
        }

        var issues = PackageValidator.Validate(_package);
        ShowIssues(issues);
        UpdatePublishSummary(issues);
        var errors = issues.Where(x => x.Severity == ValidationSeverity.Error).ToArray();
        if (errors.Length > 0)
        {
            MessageBox.Show(this, $"Публикация остановлена: найдено ошибок ({errors.Length}).\nПосмотрите список на вкладке «5. Проверка и публикация» и дважды щёлкните по строке для перехода.", "Проверка пакета", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _tabs.SelectedTab = _publishTab;
            return;
        }

        var warnings = issues.Where(x => x.Severity == ValidationSeverity.Warning).ToArray();
        var note = warnings.Length == 0 ? "" : $"Предупреждений: {warnings.Length} (публикацию не блокируют).\n\n";
        if (MessageBox.Show(
                this,
                note +
                "Готовы все данные для публикации. На следующем шаге выберите отдельную папку для пакета (16 CSV-файлов и Пакет_расписания.xlsx).\n\n" +
                "Совет: не выбирайте сам «Рабочий стол» или «Документы» — лучше создать внутри них отдельную папку, например «Расписание_ПК_БГТУ».",
                "Сохранение и публикация",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        using var dialog = new FolderBrowserDialog
        {
            Description = "Выберите отдельную папку для сохранения пакета расписания",
            SelectedPath = Directory.Exists(_settings.DefaultPublishFolder) ? _settings.DefaultPublishFolder : ""
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var target = dialog.SelectedPath;
        var fullTarget = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (IsUnsafeRootOrSystemFolder(fullTarget))
        {
            MessageBox.Show(
                this,
                $"Папку «{target}» нельзя перезаписывать целиком, так как это системная или корневая папка.\n\nСоздайте внутри неё отдельную подпапку (например, «Расписание_ПК_БГТУ») и выберите её.",
                "Выбор безопасной папки",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
        {
            var parent = Path.GetDirectoryName(fullTarget) ?? "";
            var folderName = Path.GetFileName(fullTarget);
            var existingCount = Directory.EnumerateFileSystemEntries(target).Count();
            var honestWarning =
                $"Внимание! Папка «{target}» уже содержит объекты ({existingCount} шт.).\n\n" +
                "Как работает сохранение:\n" +
                $"1. Вся выбранная папка целиком (вместе со всеми её текущими файлами и подпапками) будет перемещена в резервную копию рядом:\n" +
                $"   {Path.Combine(parent, "." + folderName + ".bak-<время>")}\n" +
                "2. На её месте будет создана чистая папка только с новым пакетом (16 CSV и Пакет_расписания.xlsx).\n\n" +
                "Старые файлы не удаляются — их можно найти в папке «.bak-…» или восстановить через «Дополнительно → Резервные копии…».\n\n" +
                "Переместить старую папку в резервную копию и записать новый пакет?";
            if (MessageBox.Show(this, honestWarning, "Честное предупреждение перед заменой папки", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }
        }

        try
        {
            SetManifestPublishTime();
            var backupPath = PackageIO.Publish(target, _package);
            _loadedFrom = target;
            _settings.DefaultPublishFolder = target;
            _settings.Save();
            _dirty = false;
            ValidatePackage(showMessage: false);
            _status.Text = backupPath is null
                ? $"Пакет опубликован в {target}."
                : $"Пакет опубликован в {target}. Прежняя папка перенесена в: {backupPath}";
            var backupNote = backupPath is null
                ? ""
                : $"\n\nПрежняя папка полностью сохранена как резервная копия:\n{backupPath}";
            MessageBox.Show(
                this,
                $"Готово! В папку «{target}» сохранены русифицированные CSV-таблицы и {PackageLocalization.WorkbookFileName}.{backupNote}",
                "Публикация выполнена",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowError("Публикация не выполнена", ex);
        }
    }

    private static bool IsUnsafeRootOrSystemFolder(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(fullPath, root, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        Environment.SpecialFolder[] guarded =
        [
            Environment.SpecialFolder.Desktop,
            Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolder.Windows,
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86
        ];
        foreach (var folder in guarded)
        {
            var path = Environment.GetFolderPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.IsNullOrEmpty(path) && string.Equals(fullPath, path, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyExternalPackageUpdate(Dictionary<string, List<Dictionary<string, string>>> updated, string statusText)
    {
        LoadDataTables(updated);
        _dirty = true;
        ValidatePackage(showMessage: false);
        _status.Text = statusText;
    }

    private void ExportWeeklyPrintable()
    {
        CommitGridEdits();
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
            PrintableExporter.ExportWeeklyScheduleXlsx(dialog.FileName, _package);
            _status.Text = $"Печатное расписание сохранено: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            ShowError("Ошибка экспорта печатного XLSX", ex);
        }
    }

    private void OpenBackupManager()
    {
        var initial = !string.IsNullOrWhiteSpace(_settings.DefaultPublishFolder)
            ? _settings.DefaultPublishFolder
            : (_loadedFrom is not null && Directory.Exists(_loadedFrom) ? _loadedFrom : "");
        using var form = new BackupManagerForm(initial);
        if (form.ShowDialog(this) != DialogResult.OK || form.RestoredPackage is null) return;
        LoadDataTables(form.RestoredPackage);
        _loadedFrom = form.RestoredPath;
        _dirty = false;
        ValidatePackage(showMessage: false);
        _status.Text = $"Восстановлена резервная копия из {form.RestoredPath}.";
    }

    private void OpenSettings()
    {
        using var form = new SettingsForm(_settings);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            _status.Text = "Настройки приложения сохранены.";
        }
    }

    private void OpenHelp()
    {
        using var help = new HelpForm();
        help.ShowDialog(this);
    }

    private void StartOnboardingTour()
    {
        if (_activeTourOverlay is { IsDisposed: false })
        {
            _activeTourOverlay.Activate();
            return;
        }

        Rectangle? GetTabHeaderBounds(int tabIndex)
        {
            if (tabIndex < 0 || tabIndex >= _tabs.TabCount) return null;
            var rect = _tabs.GetTabRect(tabIndex);
            return RectangleToClient(_tabs.RectangleToScreen(rect));
        }

        Rectangle? GetToolBounds(ToolStripItem? item)
        {
            if (_topToolbar is null || item is null || !item.Visible) return null;
            return RectangleToClient(_topToolbar.RectangleToScreen(item.Bounds));
        }

        var steps = new List<TourStep>
        {
            new(
                "1. Визуальная сетка расписания (как в Excel)",
                "На вкладке «1. Расписание (сетка)» отображается матрица по дням недели, парам, времени звонков и группам. Сверху ячейки — числитель, снизу — знаменатель. Цвета показывают статус: зелёный — готово, синий — поток ЭИОС, жёлтый — внимание/подгруппы, красный — конфликт.",
                () => GetTabHeaderBounds(0),
                () => _tabs.SelectedTab = _scheduleTab),
            new(
                "2. Загрузка Excel и решение конфликтов по строкам",
                "Нажмите «Импорт из Excel…», выберите лист с расписанием и нажмите «2. Создать справочники». На вкладке «Очередь конфликтов» можно выделить сразу несколько строк и назначить каждой СВОЕГО преподавателя (макс. 2) и аудиторию (макс. 2).",
                () => GetToolBounds(_importToolbarBtn)),
            new(
                "3. Замены, смежные группы и занятость",
                "На вкладке «2. Замены на дату» можно оформить замену вручную (Мастер замен покажет рекомендации преподавателей по смежным группам и позволит объединить 2 группы), импортировать готовый лист замен из Excel или проверить свободные кабинеты и преподавателей.",
                () => GetTabHeaderBounds(1),
                () => _tabs.SelectedTab = _replacementsTab),
            new(
                "4. Семестр, чётность недель и звонки",
                "На вкладке «5. Проверка и публикация» настройте опорную неделю (Числитель/Знаменатель) и проверьте все конфликты. Двойной щелчок по строке ошибки сразу переводит к проблемному месту.",
                () => GetTabHeaderBounds(4),
                () => _tabs.SelectedTab = _publishTab),
            new(
                "5. Честное сохранение с резервной копией",
                "Кнопка «Сохранить и опубликовать…» записывает 16 CSV-таблиц и Пакет_расписания.xlsx. Если папка уже не пуста, программа заранее предупредит и перенесёт прежние файлы в скрытую резервную папку «.имя.bak-...» рядом, ничего не удаляя.",
                () => GetToolBounds(_publishToolbarBtn)),
            new(
                "6. Справка и повторное обучение",
                "Подробная пошаговая инструкция всегда доступна по кнопке «Руководство (F1)», а этот визуальный тур можно запустить снова в любой момент кнопкой «Обучение».",
                () => GetToolBounds(_tutorialToolbarBtn) ?? GetToolBounds(_helpToolbarBtn))
        };

        _activeTourOverlay = new OnboardingTourOverlay(
            this,
            steps,
            dontShowAgain =>
            {
                _activeTourOverlay = null;
                if (dontShowAgain && !_settings.TutorialCompleted)
                {
                    _settings.TutorialCompleted = true;
                    _settings.Save();
                }
            });
        _activeTourOverlay.Show(this);
    }

    private void SetManifestPublishTime()
    {
        if (_package["Manifest"].Count == 0) return;
        _package["Manifest"][0]["PublishedAt"] = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        ReloadOneTable("Manifest");
    }

    private void ValidatePackage(bool showMessage)
    {
        CommitGridEdits();
        var issues = PackageValidator.Validate(_package);
        ShowIssues(issues);
        UpdatePublishSummary(issues);
        var errors = issues.Count(x => x.Severity == ValidationSeverity.Error);
        var warnings = issues.Count(x => x.Severity == ValidationSeverity.Warning);
        _status.Text = $"Занятий: {_package["Schedule"].Count} | Замен: {_package["Replacements"].Count} | Ошибок: {errors} | Предупреждений: {warnings}.";
        _status.BackColor = errors > 0
            ? UiTheme.ErrorBg
            : warnings > 0
                ? UiTheme.WarningBg
                : UiTheme.AllowedBg;
        _status.ForeColor = errors > 0
            ? UiTheme.ErrorFg
            : warnings > 0
                ? UiTheme.WarningFg
                : UiTheme.AllowedFg;
        if (showMessage)
        {
            MessageBox.Show(this, $"Ошибок: {errors}\nПредупреждений: {warnings}", "Проверка данных", MessageBoxButtons.OK, errors == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
    }

    private void UpdatePublishSummary(List<ValidationIssue> issues)
    {
        if (_publishSummaryLabel is null) return;
        var m = _package["Manifest"].FirstOrDefault();
        var year = m?.GetValueOrDefault("AcademicYear", "") ?? "";
        var sem = m?.GetValueOrDefault("Semester", "") ?? "";
        var anchor = m?.GetValueOrDefault("WeekAnchorDate", "") ?? "";
        var anchorWeek = m?.GetValueOrDefault("AnchorWeekType", "") switch
        {
            "NUMERATOR" => "Числитель",
            "DENOMINATOR" => "Знаменатель",
            _ => "не задана"
        };
        var errors = issues.Count(x => x.Severity == ValidationSeverity.Error);
        var warnings = issues.Count(x => x.Severity == ValidationSeverity.Warning);
        var termMissing = string.IsNullOrWhiteSpace(year);
        var termText = termMissing
            ? "Параметры семестра не заданы (нажмите «Параметры семестра и звонков…»)"
            : $"Учебный год: {year}, семестр {sem}, опорная неделя: {anchor} ({anchorWeek})";
        var readiness = errors > 0
            ? $"[Публикация заблокирована — исправьте ошибки: {errors}]"
            : warnings > 0
                ? $"[Можно публиковать с предупреждениями: {warnings}]"
                : "[Пакет полностью готов к публикации]";
        _publishSummaryLabel.Text = $"{readiness}   {termText}\nЗанятий в сетке: {_package["Schedule"].Count}   |   Замен: {_package["Replacements"].Count}   |   Ошибок проверки: {errors}   |   Предупреждений: {warnings}";
        _publishSummaryLabel.ForeColor = errors > 0 ? UiTheme.ErrorFg : (termMissing || warnings > 0 ? UiTheme.WarningFg : UiTheme.AllowedFg);
        if (_publishCard is not null)
        {
            _publishCard.BackColor = errors > 0 ? UiTheme.ErrorBg : (termMissing || warnings > 0 ? UiTheme.WarningBg : UiTheme.AllowedBg);
        }
    }

    private void ShowIssues(List<ValidationIssue> issues)
    {
        if (_issueGrid is null) return;
        foreach (var target in _grids.Values)
        {
            foreach (DataGridViewRow row in target.Rows)
            {
                row.DefaultCellStyle.BackColor = Color.White;
                row.ErrorText = "";
            }
        }

        _issueGrid.Rows.Clear();
        foreach (var issue in issues)
        {
            var tableCaption = issue.Table is null ? "Общее" : TableCaptions.GetValueOrDefault(issue.Table, issue.Table);
            var uiRowText = issue.Row is >= 2 ? (issue.Row.Value - 1).ToString(CultureInfo.InvariantCulture) : "";
            var index = _issueGrid.Rows.Add(issue.Severity == ValidationSeverity.Error ? "Ошибка" : "Предупреждение", issue.Code, tableCaption, uiRowText, issue.Message, issue.Table ?? "");
            var isErr = issue.Severity == ValidationSeverity.Error;
            _issueGrid.Rows[index].DefaultCellStyle.BackColor = isErr ? UiTheme.ErrorBg : UiTheme.WarningBg;
            _issueGrid.Rows[index].DefaultCellStyle.ForeColor = isErr ? UiTheme.ErrorFg : UiTheme.WarningFg;
            if (isErr && issue.Table is not null && issue.Row is >= 2 && _grids.TryGetValue(issue.Table, out var target) && issue.Row.Value - 2 < target.Rows.Count)
            {
                target.Rows[issue.Row.Value - 2].DefaultCellStyle.BackColor = UiTheme.ErrorBg;
                target.Rows[issue.Row.Value - 2].ErrorText = issue.Message;
            }
        }
    }

    private bool MayDiscard() =>
        !_dirty || MessageBox.Show(this, "Есть несохранённые изменения. Продолжить без публикации?", "Несохранённые данные", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    private bool MayDiscardDraft() =>
        !_draftDirty || MessageBox.Show(this, "В черновике импорта есть несохранённые изменения. Продолжить?", "Несохранённый черновик", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

    private void MarkDirty()
    {
        _dirty = true;
        _validationTimer.Stop();
        _validationTimer.Start();
    }

    private static void ShowError(string title, Exception ex) =>
        MessageBox.Show(title + ":\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!MayDiscard() || !MayDiscardDraft())
        {
            e.Cancel = true;
            base.OnFormClosing(e);
            return;
        }

        if (_activeTourOverlay is { IsDisposed: false })
        {
            _activeTourOverlay.Close();
        }

        base.OnFormClosing(e);
    }
}
