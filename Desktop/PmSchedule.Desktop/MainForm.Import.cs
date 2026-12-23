using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Forms;
using PmSchedule.Desktop.Import;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop;

internal sealed partial class MainForm
{
    private sealed record ConflictCluster(
        int Priority,
        string PriorityLabel,
        string CategoryCode,
        string ClusterTitle,
        string Details,
        List<string> DraftIds);

    private CheckBox? _skipWarningsCheck;
    private DataGridView? _conflictQueueGrid;
    private Label? _conflictQueueHintLabel;
    private TabPage? _conflictQueueTab;
    private List<ConflictCluster> _conflictClusters = [];

    private void BuildImportTab()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = UiTheme.CardBg
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var stepFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
        var step1 = new Button { Text = "1. Загрузить Excel…", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(step1, UiTone.Info, bold: true);
        step1.Click += (_, _) => ImportSourceWorkbook();

        var step2 = new Button { Text = "2. Создать справочники", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(step2, UiTone.Neutral);
        step2.Click += (_, _) => AutoPopulateDictionaries();

        var step3 = new Button { Text = "3. Подтвердить корректные", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(step3, UiTone.Neutral);
        step3.Click += (_, _) => ConfirmAllValidDraftRows();

        var step4 = new Button { Text = "4. Перенести в расписание", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(step4, UiTone.Primary, bold: true);
        step4.Click += (_, _) => AddConfirmedDraftLessons();
        stepFlow.Controls.AddRange([step1, Arrow(), step2, Arrow(), step3, Arrow(), step4]);

        var toolFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
        var assignBtn = new Button { Text = "Назначить преподавателя / аудиторию…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(assignBtn, UiTone.Warning, bold: true);
        assignBtn.Click += (_, _) => AssignSelectedDraftRows();

        var batchAssignBtn = new Button { Text = "Назначить по строкам (разные)…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(batchAssignBtn, UiTone.Info, bold: true);
        batchAssignBtn.Click += (_, _) => AssignSelectedDraftRows(forceBatch: true);

        _onlyErrorsCheck = new CheckBox { Text = "Только строки с проблемами", AutoSize = true, Margin = new Padding(10, 6, 8, 0) };
        _onlyErrorsCheck.CheckedChanged += (_, _) => ApplyDraftFilter();

        _skipWarningsCheck = new CheckBox { Text = "Пропускать необязательные предупреждения", AutoSize = true, Checked = true, Margin = new Padding(4, 6, 10, 0) };
        _skipWarningsCheck.CheckedChanged += (_, _) =>
        {
            if (_draft is not null)
            {
                ShowDraft(_draft);
            }
        };

        var reparse = new Button { Text = "Повторно разобрать", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(reparse, UiTone.Neutral);
        reparse.Click += (_, _) => ReparseDraft();

        var save = new Button { Text = "Сохранить черновик…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(save, UiTone.Neutral);
        save.Click += (_, _) => SaveImportDraft();

        var load = new Button { Text = "Открыть черновик…", AutoSize = true, Height = 28 };
        UiTheme.StyleButton(load, UiTone.Neutral);
        load.Click += (_, _) => LoadImportDraft();

        toolFlow.Controls.AddRange([assignBtn, batchAssignBtn, _onlyErrorsCheck, _skipWarningsCheck, reparse, save, load]);

        _importSummaryLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = UiTheme.TextMuted,
            Margin = new Padding(2, 2, 0, 0),
            Text = "Шаг 1: выберите файл расписания (.xlsx) → Шаг 2: создайте справочники → Шаг 3: подтвердите готовые строки → Шаг 4: перенесите в расписание."
        };
        panel.Controls.Add(stepFlow, 0, 0);
        panel.Controls.Add(toolFlow, 0, 1);
        panel.Controls.Add(_importSummaryLabel, 0, 2);

        var rawGrid = new DataGridView
        {
            Name = "DraftGrid",
            Dock = DockStyle.Fill,
            AutoGenerateColumns = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            ReadOnly = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            BindingContext = BindingContext
        };
        UiTheme.StyleGrid(rawGrid);
        AttachRowNumbers(rawGrid, 52);
        rawGrid.DataBindingComplete += (_, _) =>
        {
            foreach (DataGridViewColumn column in rawGrid.Columns)
            {
                column.ReadOnly = column.Name != nameof(DraftCell.CorrectedValue);
            }
        };
        rawGrid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && _draft is not null && _draftTable is not null)
            {
                var cell = _draft.Cells[e.RowIndex];
                var corrected = Convert.ToString(rawGrid.Rows[e.RowIndex].Cells[nameof(DraftCell.CorrectedValue)].Value) ?? "";
                if (!StringComparer.Ordinal.Equals(cell.CorrectedValue, corrected))
                {
                    _draft.Corrections.Add(new DraftCorrection
                    {
                        Sheet = cell.Sheet,
                        CellAddress = cell.CellAddress,
                        PreviousValue = cell.CorrectedValue,
                        CorrectedValue = corrected,
                        ChangedAt = DateTimeOffset.Now
                    });
                    cell.CorrectedValue = corrected;
                    _draftDirty = true;
                }

                _status.Text = $"Ячейка {cell.Sheet}!{cell.CellAddress} изменена; нажмите «Повторно разобрать».";
            }
        };
        _rawDraftGrid = rawGrid;

        var lessonGrid = new DataGridView
        {
            Name = "LessonDraftGrid",
            Dock = DockStyle.Fill,
            AutoGenerateColumns = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            ReadOnly = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = true,
            BindingContext = BindingContext
        };
        UiTheme.StyleGrid(lessonGrid);
        AttachRowNumbers(lessonGrid, 52);
        lessonGrid.DataError += (_, e) => { e.ThrowException = false; };
        lessonGrid.EditingControlShowing += (_, e) =>
        {
            if (e.Control is ComboBox cb)
            {
                cb.BackColor = Color.White;
                cb.ForeColor = UiTheme.TextPrimary;
                cb.DropDownWidth = Math.Max(cb.Width, 260);
                cb.MaxDropDownItems = 14;
                cb.IntegralHeight = false;
            }
        };
        lessonGrid.CellValueChanged += (_, _) =>
        {
            if (_suppressDraftSync)
            {
                return;
            }

            _draftDirty = true;
            _status.Text = "Черновик занятий изменён.";
        };
        lessonGrid.DataBindingComplete += (_, _) => HighlightDraftRows();
        lessonGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            var colName = lessonGrid.Columns[e.ColumnIndex].Name;
            if (colName is "Подтверждено" or "GroupId" or "DayOfWeek" or "WeekType" or "PairNumber" or "SubjectId" or "IsStream")
            {
                return;
            }

            AssignSelectedDraftRows();
        };
        _lessonDraftGrid = lessonGrid;

        var transferPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 168,
            Visible = false,
            Padding = new Padding(6, 4, 6, 6),
            BackColor = UiTheme.ErrorBg
        };
        var transferHeader = new Panel { Dock = DockStyle.Top, Height = 28 };
        var transferTitle = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.ErrorFg,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Text = "Временные ошибки переноса (0)"
        };
        var clearTransferBtn = new Button { Text = "Очистить", Dock = DockStyle.Right, Width = 96 };
        UiTheme.StyleButton(clearTransferBtn, UiTone.Neutral);
        clearTransferBtn.Click += (_, _) =>
        {
            ClearTemporaryTransferIssues();
            if (_draft is not null)
            {
                ShowDraft(_draft);
            }
        };
        transferHeader.Controls.Add(transferTitle);
        transferHeader.Controls.Add(clearTransferBtn);

        var transferGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        UiTheme.StyleGrid(transferGrid);
        transferGrid.Columns.Add("RowNum", "№ строки");
        transferGrid.Columns.Add("Cell", "Ячейка");
        transferGrid.Columns.Add("Group", "Группа");
        transferGrid.Columns.Add("Message", "Причина ошибки / конфликта");
        transferGrid.Columns.Add("DraftId", "");
        transferGrid.Columns["RowNum"]!.FillWeight = 9;
        transferGrid.Columns["Cell"]!.FillWeight = 9;
        transferGrid.Columns["Group"]!.FillWeight = 13;
        transferGrid.Columns["Message"]!.FillWeight = 69;
        transferGrid.Columns["DraftId"]!.Visible = false;
        transferGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            var did = Convert.ToString(transferGrid.Rows[e.RowIndex].Cells["DraftId"].Value) ?? "";
            if (did.Length > 0)
            {
                JumpToDraftRow(did);
            }
        };
        transferPanel.Controls.Add(transferGrid);
        transferPanel.Controls.Add(transferHeader);
        _transferIssuesPanel = transferPanel;
        _transferIssuesTitle = transferTitle;
        _transferIssuesGrid = transferGrid;

        var lessonPage = new TabPage("Распознанные занятия") { Name = "Распознанные занятия", BackColor = UiTheme.SurfaceBg };
        lessonPage.Controls.Add(lessonGrid);
        lessonPage.Controls.Add(transferPanel);

        var queuePage = BuildConflictQueueTab();
        _conflictQueueTab = queuePage;

        var rawPage = new TabPage("Исходные ячейки Excel") { Name = "Исходные ячейки", BackColor = UiTheme.SurfaceBg };
        rawPage.Controls.Add(rawGrid);

        _importInnerTabs.TabPages.Add(lessonPage);
        _importInnerTabs.TabPages.Add(queuePage);
        _importInnerTabs.TabPages.Add(rawPage);
        _importTab.Controls.Add(_importInnerTabs);
        _importTab.Controls.Add(panel);

        static Label Arrow() => new() { Text = "→", AutoSize = true, Margin = new Padding(2, 6, 2, 0), ForeColor = UiTheme.TextMuted };
    }

    private TabPage BuildConflictQueueTab()
    {
        var page = new TabPage("Очередь конфликтов (0)") { Name = "Очередь конфликтов", BackColor = UiTheme.SurfaceBg, Padding = new Padding(6) };

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(8, 6, 8, 6),
            BackColor = UiTheme.CardBg
        };

        var fixClusterBtn = new Button { Text = "Исправить выделенные (по строкам)…", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(fixClusterBtn, UiTone.Primary, bold: true);
        fixClusterBtn.Click += (_, _) => FixSelectedConflictCluster();

        var makeStreamBtn = new Button { Text = "Перевести в поток (ЭИОС)", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(makeStreamBtn, UiTone.Info, bold: true);
        makeStreamBtn.Click += (_, _) => ConvertSelectedConflictClusterToStream();

        var dedupBtn = new Button { Text = "Исключить дубли (оставить 1-ю строку)…", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(dedupBtn, UiTone.Danger);
        dedupBtn.Click += (_, _) => RemoveDuplicatesInSelectedCluster();

        var jumpBtn = new Button { Text = "Показать в таблице занятий", AutoSize = true, Height = 29 };
        UiTheme.StyleButton(jumpBtn, UiTone.Neutral);
        jumpBtn.Click += (_, _) => SelectConflictClusterInGrid();

        actions.Controls.AddRange([fixClusterBtn, makeStreamBtn, dedupBtn, jumpBtn]);

        _conflictQueueHintLabel = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10, 6, 10, 6),
            BackColor = UiTheme.AllowedBg,
            ForeColor = UiTheme.AllowedFg,
            Text = "Загрузите файл Excel, чтобы увидеть сгруппированные ошибки и конфликты по порядку исправления (можно выделить несколько строк через Ctrl/Shift)."
        };

            var qGrid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                RowHeadersVisible = true,
                ScrollBars = ScrollBars.Both
            };
            UiTheme.StyleGrid(qGrid);
            AttachRowNumbers(qGrid, 48);
            qGrid.Columns.Add("Priority", "Этап исправления");
        qGrid.Columns.Add("Cluster", "Группа конфликта / ресурс");
        qGrid.Columns.Add("Count", "Строк");
        qGrid.Columns.Add("Details", "Что нужно исправить");
        qGrid.Columns["Priority"]!.Width = 110;
        qGrid.Columns["Cluster"]!.Width = 320;
        qGrid.Columns["Count"]!.Width = 70;
        qGrid.Columns["Details"]!.Width = 520;
        qGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                FixSelectedConflictCluster();
            }
        };
        _conflictQueueGrid = qGrid;

        page.Controls.Add(qGrid);
        page.Controls.Add(_conflictQueueHintLabel);
        page.Controls.Add(actions);
        return page;
    }

    private void ImportSourceWorkbook()
    {
        if (!MayDiscardDraft())
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Выберите файл расписания Excel",
            Filter = "Книги Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            CommitGridEdits();
            var visibleSheets = SourceWorkbookReader.GetVisibleSheetNames(dialog.FileName);
            string[]? selectedSheets = null;
            if (visibleSheets.Length > 1)
            {
                selectedSheets = PromptSheetSelection(visibleSheets);
                if (selectedSheets is null || selectedSheets.Length == 0)
                {
                    return;
                }
            }

            var draft = SourceWorkbookReader.Read(dialog.FileName, _package, selectedSheets);
            if (draft.ProposedLessons.Count == 0 && ReplacementSheetImporter.LooksLikeReplacementWorkbook(dialog.FileName, selectedSheets))
            {
                _tabs.SelectedTab = _replacementsTab;
                _replacementSheetView.ImportFromFile(dialog.FileName, selectedSheets);
                return;
            }

            _draftDirty = false;
            ShowDraft(draft);
            _tabs.SelectedTab = _importTab;
            _importInnerTabs.SelectedIndex = 0;

            var errors = draft.Issues.Count(x => x.Severity == "ERROR");
            if (draft.ProposedLessons.Count == 0)
            {
                _status.Text = "На выбранных листах не найдено расписание занятий.";
                MessageBox.Show(
                    this,
                    "На выбранных листах не удалось распознать таблицу основного расписания или лист замен.\n\n" +
                    "Проверьте, что выбран нужный лист книги Excel (обычно первый лист с группами и парами), либо для замен используйте таблицу со столбцами «ГРУППА / ПАРА / ВМЕСТО / ЗАМЕНА».",
                    "Импорт из Excel",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            _status.Text = $"Загружено занятий: {draft.ProposedLessons.Count}. Нажмите «2. Создать справочники», затем «3. Подтвердить корректные».";
            if (errors > 0)
            {
                MessageBox.Show(
                    this,
                    $"Файл прочитан: распознано занятий — {draft.ProposedLessons.Count}.\n\n" +
                    "Дальнейшие шаги:\n" +
                    "1. Нажмите «2. Создать справочники» — программа сама создаст группы, звонки, преподавателей, дисциплины и аудитории.\n" +
                    "2. Откройте вкладку «Очередь конфликтов», чтобы группами исправить оставшиеся ошибки.\n" +
                    "3. Нажмите «3. Подтвердить корректные» и «4. Перенести в расписание».",
                    "Импорт из Excel",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            ShowError("Импорт файла Excel не выполнен", ex);
        }
    }

    private string[]? PromptSheetSelection(string[] sheetNames)
    {
        using var picker = new Form
        {
            Text = "Выберите листы книги Excel",
            AutoScaleMode = AutoScaleMode.Font,
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimumSize = new Size(380, 240),
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(440, 275),
            Font = new Font("Segoe UI", 9.5F),
            BackColor = UiTheme.SurfaceBg
        };
        var label = new Label
        {
            Text = "В книге найдено несколько листов. Отметьте нужные листы (для основного расписания обычно первый лист):",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(12, 10, 12, 6)
        };
        var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, Margin = new Padding(12, 0, 12, 6) };
        for (var i = 0; i < sheetNames.Length; i++)
        {
            list.Items.Add(sheetNames[i], i == 0);
        }

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 50),
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(10, 8, 10, 10)
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var selectAll = new Button { Text = "Выбрать все", AutoSize = true, Height = 32, Anchor = AnchorStyles.Left };
        UiTheme.StyleButton(selectAll, UiTone.Neutral);
        selectAll.Click += (_, _) =>
        {
            for (var i = 0; i < list.Items.Count; i++)
            {
                list.SetItemChecked(i, true);
            }
        };

        var right = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0)
        };
        var cancel = new Button { Text = "Отмена", Width = 96, Height = 32, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
        UiTheme.StyleButton(cancel, UiTone.Neutral);
        var ok = new Button { Text = "Импортировать", Width = 135, Height = 32, Margin = new Padding(0) };
        UiTheme.StyleButton(ok, UiTone.Primary, bold: true);
        ok.Click += (_, _) =>
        {
            if (list.CheckedItems.Count == 0)
            {
                MessageBox.Show(picker, "Отметьте хотя бы один лист.", "Выбор листа", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            picker.DialogResult = DialogResult.OK;
            picker.Close();
        };
        right.Controls.Add(cancel);
        right.Controls.Add(ok);
        bottom.Controls.Add(selectAll, 0, 0);
        bottom.Controls.Add(right, 1, 0);

        picker.AcceptButton = ok;
        picker.CancelButton = cancel;
        picker.Controls.AddRange([list, label, bottom]);
        return picker.ShowDialog(this) == DialogResult.OK ? list.CheckedItems.Cast<string>().ToArray() : null;
    }

    private void LoadImportDraft()
    {
        if (!MayDiscardDraft())
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Открыть черновик импорта",
            Filter = "Черновик расписания (*.json)|*.json",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            CommitGridEdits();
            var draft = SourceWorkbookReader.Load(dialog.FileName);
            LegacyScheduleImporter.Validate(draft, _package);
            _draftDirty = false;
            ShowDraft(draft);
            _tabs.SelectedTab = _importTab;
            _importInnerTabs.SelectedIndex = 0;
            _status.Text = $"Черновик загружен: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            ShowError("Не удалось открыть черновик", ex);
        }
    }

    private void ShowDraft(ImportDraft draft)
    {
        _suppressDraftSync = true;
        try
        {
            _draft = draft;
            _draftTable = new DataTable("DraftCells");
            _draftTable.Columns.Add(nameof(DraftCell.Sheet));
            _draftTable.Columns.Add(nameof(DraftCell.CellAddress));
            _draftTable.Columns.Add(nameof(DraftCell.MergedRange));
            _draftTable.Columns.Add(nameof(DraftCell.OriginalValue));
            _draftTable.Columns.Add(nameof(DraftCell.CorrectedValue));
            foreach (var cell in draft.Cells)
            {
                _draftTable.Rows.Add(cell.Sheet, cell.CellAddress, cell.MergedRange, cell.OriginalValue, cell.CorrectedValue);
            }

            if (_rawDraftGrid is not null)
            {
                _rawDraftGrid.DataSource = _draftTable;
                var rawHeaders = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [nameof(DraftCell.Sheet)] = "Лист",
                    [nameof(DraftCell.CellAddress)] = "Ячейка",
                    [nameof(DraftCell.MergedRange)] = "Объединение",
                    [nameof(DraftCell.OriginalValue)] = "Исходное значение",
                    [nameof(DraftCell.CorrectedValue)] = "Исправленное значение"
                };
                foreach (DataGridViewColumn col in _rawDraftGrid.Columns)
                {
                    if (rawHeaders.TryGetValue(col.Name, out var caption))
                    {
                        col.HeaderText = caption;
                    }
                }
            }

            _lessonDraftTable = CreateLessonDraftTable(draft);
            if (_lessonDraftGrid is not null)
            {
                _lessonDraftGrid.Columns.Clear();
                _lessonDraftGrid.DataSource = _lessonDraftTable;
                ConfigureDraftLessonColumns();
                HighlightDraftRows();
            }

            ApplyDraftFilter();
            UpdateImportSummary();
            RefreshTransferIssuesPanel();
            RefreshConflictQueue();
        }
        finally
        {
            _suppressDraftSync = false;
        }
    }

    private void ClearTemporaryTransferIssues()
    {
        _draft?.Issues.RemoveAll(x => x.Code.StartsWith("TRANSFER_", StringComparison.Ordinal));
        RefreshTransferIssuesPanel();
    }

    private void RefreshTransferIssuesPanel()
    {
        if (_transferIssuesPanel is null || _transferIssuesGrid is null || _transferIssuesTitle is null)
        {
            return;
        }

        _transferIssuesGrid.Rows.Clear();
        if (_draft is null)
        {
            _transferIssuesPanel.Visible = false;
            return;
        }

        var transferIssues = _draft.Issues.Where(x => x.Code.StartsWith("TRANSFER_", StringComparison.Ordinal)).ToList();
        if (transferIssues.Count == 0)
        {
            _transferIssuesPanel.Visible = false;
            return;
        }

        var indexById = _draft.ProposedLessons
            .Select((r, i) => (r.DraftId, Index: i + 1, r))
            .ToDictionary(x => x.DraftId, x => (x.Index, x.r), StringComparer.Ordinal);
        var groupNames = _package["Groups"]
            .Where(x => x.GetValueOrDefault("GroupId", "").Length > 0)
            .GroupBy(x => x["GroupId"], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().GetValueOrDefault("ShortName", ""), StringComparer.Ordinal);

        foreach (var issue in transferIssues)
        {
            var rowNum = "";
            var cellAddr = issue.CellAddress;
            var groupLabel = "";
            if (issue.DraftId.Length > 0 && indexById.TryGetValue(issue.DraftId, out var info))
            {
                rowNum = info.Index.ToString(CultureInfo.InvariantCulture);
                if (string.IsNullOrEmpty(cellAddr))
                {
                    cellAddr = info.r.CellAddress;
                }

                groupLabel = info.r.GroupId.Length > 0 && groupNames.TryGetValue(info.r.GroupId, out var gn) && gn.Length > 0
                    ? gn
                    : info.r.GroupName;
            }

            _transferIssuesGrid.Rows.Add(rowNum, cellAddr, groupLabel, issue.Message, issue.DraftId);
        }

        _transferIssuesTitle.Text = $"Временные ошибки переноса ({transferIssues.Count}) — двойной щелчок переходит к строке (исчезнут после правки или «Очистить»):";
        _transferIssuesPanel.Visible = true;
    }

    private void RefreshConflictQueue()
    {
        if (_conflictQueueGrid is null || _conflictQueueHintLabel is null || _conflictQueueTab is null)
        {
            return;
        }

        _conflictQueueGrid.Rows.Clear();
        _conflictClusters = [];

        if (_draft is null)
        {
            _conflictQueueTab.Text = "Очередь конфликтов (0)";
            _conflictQueueHintLabel.BackColor = UiTheme.SurfaceBg;
            _conflictQueueHintLabel.ForeColor = UiTheme.TextMuted;
            _conflictQueueHintLabel.Text = "Сначала загрузите файл Excel на шаге 1.";
            return;
        }

        var pendingById = _draft.ProposedLessons
            .Where(x => !x.AddedToPackage)
            .ToDictionary(x => x.DraftId, StringComparer.Ordinal);

        var groups = _package["Groups"].Where(x => x.GetValueOrDefault("GroupId", "").Length > 0)
            .ToDictionary(x => x["GroupId"], x => x.GetValueOrDefault("ShortName", ""), StringComparer.Ordinal);
        var subjects = _package["Subjects"].Where(x => x.GetValueOrDefault("SubjectId", "").Length > 0)
            .ToDictionary(x => x["SubjectId"], x => x.GetValueOrDefault("ShortName", ""), StringComparer.Ordinal);

        string DayRu(string d) => d switch
        {
            "MONDAY" => "Пн", "TUESDAY" => "Вт", "WEDNESDAY" => "Ср",
            "THURSDAY" => "Чт", "FRIDAY" => "Пт", "SATURDAY" => "Сб", _ => d
        };

        var errors = _draft.Issues
            .Where(i => i.Severity == "ERROR" && i.DraftId.Length > 0 && pendingById.ContainsKey(i.DraftId))
            .ToList();

        var grouped = new Dictionary<(int Priority, string Category, string Key), (string PrioLabel, string Title, HashSet<string> DraftIds, List<string> Messages)>();

        foreach (var issue in errors)
        {
            var lesson = pendingById[issue.DraftId];
            var slot = $"{DayRu(lesson.DayOfWeek)}, {lesson.PairNumber} пара";
            var subjName = lesson.SubjectId.Length > 0 && subjects.TryGetValue(lesson.SubjectId, out var sn) ? sn : lesson.SubjectName;
            var grpName = lesson.GroupId.Length > 0 && groups.TryGetValue(lesson.GroupId, out var gn) ? gn : lesson.GroupName;

            int priority;
            string prioLabel;
            string key;
            string title;

            if (issue.Code == "CONFLICT_TEACHER")
            {
                priority = 2;
                prioLabel = "2. Конфликт преподавателя";
                var m = Regex.Match(issue.Message, @"преп\.\s+(.+?)\s*\(", RegexOptions.IgnoreCase);
                var who = m.Success ? m.Groups[1].Value.Trim() : lesson.TeacherNames;
                key = $"{lesson.DayOfWeek}|{lesson.PairNumber}|{who}";
                title = $"{slot} — {who}";
            }
            else if (issue.Code == "CONFLICT_ROOM")
            {
                priority = 3;
                prioLabel = "3. Конфликт аудитории";
                var m = Regex.Match(issue.Message, @"ауд\.\s+(.+?)\s*\(", RegexOptions.IgnoreCase);
                var where = m.Success ? m.Groups[1].Value.Trim() : lesson.RoomNames;
                key = $"{lesson.DayOfWeek}|{lesson.PairNumber}|{where}";
                title = $"{slot} — каб. {where}";
            }
            else if (issue.Code == "CONFLICT_GROUP")
            {
                priority = 4;
                prioLabel = "4. Накладка группы / дубли";
                key = $"{lesson.DayOfWeek}|{lesson.PairNumber}|{lesson.GroupId}|{grpName}";
                title = $"{slot} — группа {grpName}";
            }
            else
            {
                priority = 1;
                prioLabel = "1. Не заполнены поля";
                key = $"{issue.Code}|{subjName}|{lesson.DayOfWeek}|{lesson.PairNumber}";
                title = string.IsNullOrWhiteSpace(subjName) ? $"{slot} — {issue.Code}" : $"{subjName} ({slot})";
            }

            var gKey = (priority, issue.Code, key);
            if (!grouped.TryGetValue(gKey, out var entry))
            {
                entry = (prioLabel, title, new HashSet<string>(StringComparer.Ordinal), new List<string>());
                grouped[gKey] = entry;
            }

            entry.DraftIds.Add(lesson.DraftId);
            if (entry.Messages.Count < 4 && !entry.Messages.Contains(issue.Message, StringComparer.Ordinal))
            {
                entry.Messages.Add(issue.Message);
            }
        }

        _conflictClusters = grouped
            .OrderBy(kv => kv.Key.Priority)
            .ThenByDescending(kv => kv.Value.DraftIds.Count)
            .ThenBy(kv => kv.Value.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(kv => new ConflictCluster(
                kv.Key.Priority,
                kv.Value.PrioLabel,
                kv.Key.Category,
                kv.Value.Title,
                string.Join(" | ", kv.Value.Messages),
                kv.Value.DraftIds.ToList()))
            .ToList();

        foreach (var c in _conflictClusters)
        {
            var idx = _conflictQueueGrid.Rows.Add(c.PriorityLabel, c.ClusterTitle, c.DraftIds.Count, c.Details);
            _conflictQueueGrid.Rows[idx].DefaultCellStyle.BackColor = c.Priority switch
            {
                1 => UiTheme.WarningBg,
                2 => UiTheme.ErrorBg,
                3 => UiTheme.ErrorBg,
                _ => UiTheme.StreamBg
            };
            _conflictQueueGrid.Rows[idx].DefaultCellStyle.ForeColor = c.Priority switch
            {
                1 => UiTheme.WarningFg,
                4 => UiTheme.StreamFg,
                _ => UiTheme.ErrorFg
            };
        }

        _conflictQueueTab.Text = $"Очередь конфликтов ({_conflictClusters.Count})";
        if (_conflictClusters.Count == 0)
        {
            _conflictQueueHintLabel.BackColor = UiTheme.AllowedBg;
            _conflictQueueHintLabel.ForeColor = UiTheme.AllowedFg;
            _conflictQueueHintLabel.Text = "Конфликты и блокирующие ошибки отсутствуют! Можно нажать «3. Подтвердить корректные» и «4. Перенести в расписание».";
        }
        else
        {
            _conflictQueueHintLabel.BackColor = UiTheme.WarningBg;
            _conflictQueueHintLabel.ForeColor = UiTheme.WarningFg;
            _conflictQueueHintLabel.Text = $"Найдено проблемных групп: {_conflictClusters.Count}. Рекомендуемый порядок: 1) заполнить пропуски → 2) преподаватели (или поток ЭИОС) → 3) аудитории → 4) накладки групп.";
        }
    }

    private List<ConflictCluster> SelectedConflictClusters()
    {
        if (_conflictQueueGrid is null || _conflictQueueGrid.SelectedRows.Count == 0)
        {
            return [];
        }

        return _conflictQueueGrid.SelectedRows
            .Cast<DataGridViewRow>()
            .Select(r => r.Index)
            .OrderBy(i => i)
            .Where(i => i >= 0 && i < _conflictClusters.Count)
            .Select(i => _conflictClusters[i])
            .ToList();
    }

    private ConflictCluster? SelectedConflictCluster() => SelectedConflictClusters().FirstOrDefault();

    private void FixSelectedConflictCluster()
    {
        if (_draft is null)
        {
            return;
        }

        var clusters = SelectedConflictClusters();
        if (clusters.Count == 0)
        {
            MessageBox.Show(this, "Выберите одну или несколько строк в очереди конфликтов (можно через Ctrl или Shift).", "Очередь конфликтов", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var idSet = clusters.SelectMany(c => c.DraftIds).ToHashSet(StringComparer.Ordinal);
        var lessons = _draft.ProposedLessons.Where(x => idSet.Contains(x.DraftId) && !x.AddedToPackage).ToList();
        if (lessons.Count == 0)
        {
            return;
        }

        if (lessons.Count > 1)
        {
            ApplyBatchAssignFormToLessons(lessons);
        }
        else
        {
            ApplyAssignFormToLessons(lessons);
        }
    }

    private void ConvertSelectedConflictClusterToStream()
    {
        if (_draft is null)
        {
            return;
        }

        var clusters = SelectedConflictClusters();
        if (clusters.Count == 0)
        {
            MessageBox.Show(this, "Выберите одну или несколько строк конфликтов для перевода в поток ЭИОС.", "Поток ЭИОС", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var idSet = clusters.SelectMany(c => c.DraftIds).ToHashSet(StringComparer.Ordinal);
        var lessons = _draft.ProposedLessons.Where(x => idSet.Contains(x.DraftId) && !x.AddedToPackage).ToList();
        if (lessons.Count == 0)
        {
            return;
        }

        var first = lessons[0];
        var streamSubjId = EnsureStreamSubjectForLesson(first);
        var streamTag = NormalizeTag(string.IsNullOrWhiteSpace(first.SubjectName) ? "STREAM" : first.SubjectName);
        var sharedSessionId = $"STR-{first.DayOfWeek}-{first.PairNumber}-{streamTag}";

        foreach (var lesson in lessons)
        {
            lesson.IsStream = "true";
            lesson.StreamSessionId = sharedSessionId;
            lesson.RoomIds = [];
            lesson.RoomNames = "";
            if (!string.IsNullOrEmpty(streamSubjId))
            {
                lesson.SubjectId = streamSubjId;
                var sRow = _package["Subjects"].FirstOrDefault(x => x.GetValueOrDefault("SubjectId", "") == streamSubjId);
                if (sRow is not null)
                {
                    lesson.LessonTypeId = sRow.GetValueOrDefault("LessonTypeId", lesson.LessonTypeId);
                }
            }
        }

        ClearTemporaryTransferIssues();
        LegacyScheduleImporter.Validate(_draft, _package);
        var errIds = _draft.Issues.Where(x => x.Severity == "ERROR" && x.DraftId.Length > 0).Select(x => x.DraftId).ToHashSet(StringComparer.Ordinal);
        foreach (var lesson in lessons)
        {
            if (!errIds.Contains(lesson.DraftId))
            {
                lesson.Confirmed = true;
            }
        }

        LegacyScheduleImporter.Validate(_draft, _package);
        _draftDirty = true;
        LoadDataTables(_package);
        ShowDraft(_draft);
        _status.Text = $"Переведено в поток ЭИОС ({sharedSessionId}): {lessons.Count} строк.";
    }

    private string EnsureStreamSubjectForLesson(DraftLesson sample)
    {
        var baseName = sample.SubjectName.Trim();
        var currentSubject = _package["Subjects"].FirstOrDefault(x => x.GetValueOrDefault("SubjectId", "") == sample.SubjectId);
        if (currentSubject is not null && currentSubject.GetValueOrDefault("IsStream", "") == "true")
        {
            return sample.SubjectId;
        }

        if (currentSubject is not null)
        {
            baseName = currentSubject.GetValueOrDefault("FullName", baseName);
        }

        var existingStream = _package["Subjects"].FirstOrDefault(x =>
            x.GetValueOrDefault("IsStream", "") == "true"
            && (x.GetValueOrDefault("FullName", "").Equals(baseName, StringComparison.OrdinalIgnoreCase)
                || x.GetValueOrDefault("FullName", "").Equals(baseName + " (поток)", StringComparison.OrdinalIgnoreCase)
                || x.GetValueOrDefault("ShortName", "").Equals(sample.SubjectName, StringComparison.OrdinalIgnoreCase)));
        if (existingStream is not null)
        {
            return existingStream.GetValueOrDefault("SubjectId", "");
        }

        var usedAsNonStream = _package["Schedule"].Any(s => s.GetValueOrDefault("SubjectId", "") == sample.SubjectId && s.GetValueOrDefault("IsStream", "") != "true")
            || (_draft?.ProposedLessons.Any(l => !l.AddedToPackage && l.SubjectId == sample.SubjectId && l.IsStream != "true") ?? false);

        var lectureTypeId = _package["LessonTypes"].FirstOrDefault(x => x.GetValueOrDefault("Name", "").Equals("Лекция", StringComparison.OrdinalIgnoreCase))?["LessonTypeId"]
            ?? _package["LessonTypes"].FirstOrDefault()?["LessonTypeId"] ?? "";

        if (currentSubject is not null && !usedAsNonStream)
        {
            currentSubject["IsStream"] = "true";
            if (!string.IsNullOrEmpty(lectureTypeId))
            {
                currentSubject["LessonTypeId"] = lectureTypeId;
            }

            _dirty = true;
            return sample.SubjectId;
        }

        var cleanName = string.IsNullOrWhiteSpace(baseName) ? "Потоковое занятие" : baseName;
        var streamFull = cleanName.Contains("поток", StringComparison.OrdinalIgnoreCase) ? cleanName : $"{cleanName} (поток)";
        var streamShort = LegacyScheduleImporter.AbbreviateSubjectName(cleanName, isStream: true);
        var newId = Guid.NewGuid().ToString("D");
        _package["Subjects"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SubjectId"] = newId,
            ["FullName"] = streamFull,
            ["ShortName"] = streamShort,
            ["Code"] = "",
            ["LessonTypeId"] = lectureTypeId,
            ["IsStream"] = "true",
            ["Notes"] = "Создано при переводе конфликта в поток"
        });
        _dirty = true;
        return newId;
    }

    private void RemoveDuplicatesInSelectedCluster()
    {
        if (_draft is null)
        {
            return;
        }

        var cluster = SelectedConflictCluster();
        if (cluster is null)
        {
            MessageBox.Show(this, "Выберите группу в очереди конфликтов.", "Исключение дублей", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var idSet = cluster.DraftIds.ToHashSet(StringComparer.Ordinal);
        var lessons = _draft.ProposedLessons.Where(x => idSet.Contains(x.DraftId) && !x.AddedToPackage).ToList();
        if (lessons.Count == 0)
        {
            return;
        }

        if (lessons.Count == 1)
        {
            if (MessageBox.Show(
                    this,
                    $"Исключить эту ошибочную строку ({lessons[0].GroupName}, {lessons[0].CellAddress}: «{lessons[0].OriginalValue}») из импорта?",
                    "Исключение строки",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            _draft.ProposedLessons.RemoveAll(x => x.DraftId == lessons[0].DraftId);
        }
        else
        {
            var keep = lessons[0];
            var toRemove = lessons.Skip(1).Select(x => x.DraftId).ToHashSet(StringComparer.Ordinal);
            if (MessageBox.Show(
                    this,
                    $"В группе конфликта строк: {lessons.Count}.\n\nОставить 1-ю запись ({keep.GroupName}, {keep.CellAddress}: «{keep.OriginalValue}») и исключить остальные {toRemove.Count} дублирующих строк из импорта?",
                    "Исключение дублей",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }

            _draft.ProposedLessons.RemoveAll(x => toRemove.Contains(x.DraftId));
        }

        ClearTemporaryTransferIssues();
        LegacyScheduleImporter.Validate(_draft, _package);
        _draftDirty = true;
        ShowDraft(_draft);
        _status.Text = "Выбранные дубли исключены из черновика импорта.";
    }

    private void SelectConflictClusterInGrid()
    {
        var cluster = SelectedConflictCluster();
        if (cluster is null || cluster.DraftIds.Count == 0)
        {
            return;
        }

        _importInnerTabs.SelectedIndex = 0;
        if (_lessonDraftGrid is null)
        {
            return;
        }

        var idSet = cluster.DraftIds.ToHashSet(StringComparer.Ordinal);
        if (_lessonDraftTable is not null && !string.IsNullOrEmpty(_lessonDraftTable.DefaultView.RowFilter))
        {
            if (_onlyErrorsCheck is not null)
            {
                _onlyErrorsCheck.Checked = false;
            }

            _lessonDraftTable.DefaultView.RowFilter = "";
            HighlightDraftRows();
        }

        _lessonDraftGrid.ClearSelection();
        var firstVisibleIdx = -1;
        for (var i = 0; i < _lessonDraftGrid.Rows.Count; i++)
        {
            var did = Convert.ToString(_lessonDraftGrid.Rows[i].Cells["DraftId"].Value) ?? "";
            if (idSet.Contains(did))
            {
                _lessonDraftGrid.Rows[i].Selected = true;
                if (firstVisibleIdx < 0)
                {
                    firstVisibleIdx = i;
                }
            }
        }

        if (firstVisibleIdx >= 0)
        {
            _lessonDraftGrid.FirstDisplayedScrollingRowIndex = firstVisibleIdx;
        }
    }

    private void JumpToDraftRow(string draftId)
    {
        if (_lessonDraftGrid is null)
        {
            return;
        }

        for (var i = 0; i < _lessonDraftGrid.Rows.Count; i++)
        {
            if (string.Equals(Convert.ToString(_lessonDraftGrid.Rows[i].Cells["DraftId"].Value), draftId, StringComparison.Ordinal))
            {
                SelectAndScroll(_lessonDraftGrid, i);
                return;
            }
        }

        if (_lessonDraftTable is not null && !string.IsNullOrEmpty(_lessonDraftTable.DefaultView.RowFilter))
        {
            if (_onlyErrorsCheck is not null)
            {
                _onlyErrorsCheck.Checked = false;
            }

            _lessonDraftTable.DefaultView.RowFilter = "";
            HighlightDraftRows();
            for (var i = 0; i < _lessonDraftGrid.Rows.Count; i++)
            {
                if (string.Equals(Convert.ToString(_lessonDraftGrid.Rows[i].Cells["DraftId"].Value), draftId, StringComparison.Ordinal))
                {
                    SelectAndScroll(_lessonDraftGrid, i);
                    return;
                }
            }
        }

        static void SelectAndScroll(DataGridView grid, int rowIndex)
        {
            grid.ClearSelection();
            grid.Rows[rowIndex].Selected = true;
            var col = grid.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.Visible)?.Index ?? 0;
            grid.CurrentCell = grid.Rows[rowIndex].Cells[col];
            grid.FirstDisplayedScrollingRowIndex = Math.Max(0, rowIndex);
        }
    }

    private DataTable CreateLessonDraftTable(ImportDraft draft)
    {
        var table = new DataTable("ProposedLessons");
        table.Columns.Add("Подтверждено", typeof(bool));
        foreach (var column in new[]
        {
            "GroupId", "DayOfWeek", "WeekType", "PairNumber", "SubjectId",
            "Проблемы", "Преподаватели", "Аудитории", "IsStream",
            "Предупреждения"
        })
        {
            table.Columns.Add(column, typeof(string));
        }

        table.Columns.Add("Перенесено", typeof(bool));
        foreach (var column in new[]
        {
            "Адрес", "Исходный текст", "Лист",
            "DraftId", "LessonTypeId", "SubgroupId", "TeacherIds", "RoomIds", "StreamSessionId", "Объединение"
        })
        {
            table.Columns.Add(column, typeof(string));
        }

        var teacherMap = _package["Teachers"]
            .Where(x => x.GetValueOrDefault("TeacherId", "").Length > 0)
            .GroupBy(x => x.GetValueOrDefault("TeacherId", ""), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().GetValueOrDefault("DisplayName", ""), StringComparer.Ordinal);
        var roomMap = _package["Rooms"]
            .Where(x => x.GetValueOrDefault("RoomId", "").Length > 0)
            .GroupBy(x => x.GetValueOrDefault("RoomId", ""), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().GetValueOrDefault("OriginalName", ""), StringComparer.Ordinal);

        var skipOptional = _skipWarningsCheck?.Checked ?? true;

        foreach (var row in draft.ProposedLessons)
        {
            var errors = draft.Issues
                .Where(x => x.DraftId == row.DraftId && x.Severity == "ERROR")
                .Select(x => x.Message)
                .ToArray();
            var warnings = skipOptional
                ? []
                : draft.Issues
                    .Where(x => x.DraftId == row.DraftId && x.Severity == "WARNING" && x.Code != "ROW_CONFIRM")
                    .Select(x => x.Message)
                    .ToArray();
            var teacherLabel = row.TeacherIds.Count > 0
                ? string.Join("; ", row.TeacherIds.Select(id => teacherMap.GetValueOrDefault(id, id)))
                : (string.IsNullOrWhiteSpace(row.TeacherNames) ? "— не указан —" : row.TeacherNames + " (не в справ.)");
            var roomLabel = row.IsStream == "true"
                ? "— поток (без ауд.) —"
                : (row.RoomIds.Count > 0
                    ? string.Join("; ", row.RoomIds.Select(id => roomMap.GetValueOrDefault(id, id)))
                    : (string.IsNullOrWhiteSpace(row.RoomNames) ? "— не указана —" : row.RoomNames + " (не в справ.)"));

            table.Rows.Add(
                row.Confirmed,
                row.GroupId,
                row.DayOfWeek,
                row.WeekType,
                row.PairNumber,
                row.SubjectId,
                string.Join(" | ", errors),
                teacherLabel,
                roomLabel,
                row.IsStream,
                string.Join(" | ", warnings),
                row.AddedToPackage,
                row.CellAddress,
                row.OriginalValue,
                row.Sheet,
                row.DraftId,
                row.LessonTypeId,
                row.SubgroupId,
                string.Join('|', row.TeacherIds),
                string.Join('|', row.RoomIds),
                row.StreamSessionId,
                row.MergedRange);
        }

        return table;
    }

    private void ConfigureDraftLessonColumns()
    {
        if (_lessonDraftGrid is null || _lessonDraftTable is null)
        {
            return;
        }

        void Combo(string property, string caption, (string Value, string Label)[] choices)
        {
            var old = _lessonDraftGrid.Columns[property];
            if (old is null)
            {
                return;
            }

            var index = old.Index;
            _lessonDraftGrid.Columns.Remove(property);

            var list = new DataTable();
            list.Columns.Add("Value", typeof(string));
            list.Columns.Add("Caption", typeof(string));
            list.Rows.Add("", "— выбрать —");
            var known = new HashSet<string>(StringComparer.Ordinal) { "" };
            foreach (var (value, label) in choices)
            {
                if (known.Add(value))
                {
                    list.Rows.Add(value, label);
                }
            }

            foreach (DataRow row in _lessonDraftTable.Rows)
            {
                var current = Convert.ToString(row[property], CultureInfo.InvariantCulture) ?? "";
                if (known.Add(current))
                {
                    list.Rows.Add(current, current);
                }
            }

            _lessonDraftGrid.Columns.Insert(index, new DataGridViewComboBoxColumn
            {
                Name = property,
                HeaderText = caption,
                DataPropertyName = property,
                DataSource = list,
                ValueMember = "Value",
                DisplayMember = "Caption",
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
            });
        }

        void RefCombo(string property, string caption, string table, string id, params string[] labels)
        {
            var old = _lessonDraftGrid.Columns[property];
            if (old is null)
            {
                return;
            }

            var index = old.Index;
            _lessonDraftGrid.Columns.Remove(property);

            var list = new DataTable();
            list.Columns.Add("Value", typeof(string));
            list.Columns.Add("Caption", typeof(string));
            list.Rows.Add("", "— не сопоставлено —");
            var known = new HashSet<string>(StringComparer.Ordinal) { "" };
            foreach (DataRow row in _data[table].Rows)
            {
                var itemId = Convert.ToString(row[id]) ?? "";
                if (!known.Add(itemId))
                {
                    continue;
                }

                var name = string.Join(" ", labels.Select(x => Convert.ToString(row[x])).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase));
                list.Rows.Add(itemId, name);
            }

            foreach (DataRow row in _lessonDraftTable.Rows)
            {
                var current = Convert.ToString(row[property], CultureInfo.InvariantCulture) ?? "";
                if (known.Add(current))
                {
                    list.Rows.Add(current, $"[{current}]");
                }
            }

            _lessonDraftGrid.Columns.Insert(index, new DataGridViewComboBoxColumn
            {
                Name = property,
                HeaderText = caption,
                DataPropertyName = property,
                DataSource = list,
                ValueMember = "Value",
                DisplayMember = "Caption",
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
            });
        }

        RefCombo("GroupId", "Группа", "Groups", "GroupId", "ShortName");
        RefCombo("SubjectId", "Дисциплина", "Subjects", "SubjectId", "ShortName");
        Combo("DayOfWeek", "День",
        [
            ("MONDAY", "Пн (Понедельник)"),
            ("TUESDAY", "Вт (Вторник)"),
            ("WEDNESDAY", "Ср (Среда)"),
            ("THURSDAY", "Чт (Четверг)"),
            ("FRIDAY", "Пт (Пятница)"),
            ("SATURDAY", "Сб (Суббота)")
        ]);
        Combo("WeekType", "Чётность", [("BOTH", "Обе недели"), ("NUMERATOR", "Числитель"), ("DENOMINATOR", "Знаменатель")]);
        Combo("PairNumber", "Пара", [("0", "0"), ("1", "1"), ("2", "2"), ("3", "3"), ("4", "4"), ("5", "5")]);
        Combo("IsStream", "Поток", [("false", "Нет"), ("true", "Да (поток)")]);

        if (_lessonDraftGrid.Columns.Contains("Исходный текст"))
        {
            var col = _lessonDraftGrid.Columns["Исходный текст"]!;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            col.Width = 225;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        }

        if (_lessonDraftGrid.Columns.Contains("Преподаватели"))
        {
            var col = _lessonDraftGrid.Columns["Преподаватели"]!;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            col.Width = 175;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        }

        if (_lessonDraftGrid.Columns.Contains("Аудитории"))
        {
            var col = _lessonDraftGrid.Columns["Аудитории"]!;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            col.Width = 130;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        }

        if (_lessonDraftGrid.Columns.Contains("Проблемы"))
        {
            var col = _lessonDraftGrid.Columns["Проблемы"]!;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            col.Width = 360;
            col.MinimumWidth = 260;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        }

        if (_lessonDraftGrid.Columns.Contains("Предупреждения"))
        {
            var skipOptional = _skipWarningsCheck?.Checked ?? true;
            var col = _lessonDraftGrid.Columns["Предупреждения"]!;
            col.Visible = !skipOptional;
            col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            col.Width = 230;
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        }

        var singleSheet = _draft?.ProposedLessons.Select(x => x.Sheet).Distinct().Count() <= 1;
        if (_lessonDraftGrid.Columns.Contains("Лист"))
        {
            _lessonDraftGrid.Columns["Лист"]!.Visible = !singleSheet;
        }

        foreach (var hidden in new[] { "DraftId", "LessonTypeId", "SubgroupId", "TeacherIds", "RoomIds", "StreamSessionId", "Объединение" })
        {
            if (_lessonDraftGrid.Columns.Contains(hidden))
            {
                _lessonDraftGrid.Columns[hidden]!.Visible = _expertMode;
            }
        }

        foreach (var ro in new[] { "Лист", "Адрес", "Исходный текст", "Преподаватели", "Аудитории", "Перенесено", "Проблемы", "Предупреждения" })
        {
            if (_lessonDraftGrid.Columns.Contains(ro))
            {
                _lessonDraftGrid.Columns[ro]!.ReadOnly = true;
            }
        }
    }

    private void HighlightDraftRows()
    {
        if (_lessonDraftGrid is null || !_lessonDraftGrid.Columns.Contains("Проблемы") || !_lessonDraftGrid.Columns.Contains("Перенесено"))
        {
            return;
        }

        var hasWarnCol = _lessonDraftGrid.Columns.Contains("Предупреждения");
        var skipOptional = _skipWarningsCheck?.Checked ?? true;

        for (var i = 0; i < _lessonDraftGrid.Rows.Count; i++)
        {
            var gridRow = _lessonDraftGrid.Rows[i];
            if (gridRow.IsNewRow)
            {
                continue;
            }

            var err = Convert.ToString(gridRow.Cells["Проблемы"].Value) ?? "";
            var warn = hasWarnCol && !skipOptional ? Convert.ToString(gridRow.Cells["Предупреждения"].Value) ?? "" : "";
            var added = gridRow.Cells["Перенесено"].Value is true;
            var isStream = Convert.ToString(gridRow.Cells["IsStream"].Value) == "true";

            foreach (DataGridViewCell cell in gridRow.Cells)
            {
                cell.Style.BackColor = Color.Empty;
                cell.Style.ForeColor = Color.Empty;
            }

            if (added)
            {
                gridRow.DefaultCellStyle.BackColor = UiTheme.AllowedBg;
                gridRow.DefaultCellStyle.ForeColor = UiTheme.AllowedFg;
                continue;
            }

            // Keep rows clean and legible — only color the status cells themselves
            gridRow.DefaultCellStyle.BackColor = (i % 2 == 0) ? Color.White : Color.FromArgb(248, 250, 252);
            gridRow.DefaultCellStyle.ForeColor = UiTheme.TextPrimary;

            if (err.Length > 0)
            {
                gridRow.Cells["Проблемы"].Style.BackColor = UiTheme.ErrorBg;
                gridRow.Cells["Проблемы"].Style.ForeColor = UiTheme.ErrorFg;
            }
            else
            {
                gridRow.Cells["Проблемы"].Style.BackColor = UiTheme.AllowedBg;
                gridRow.Cells["Проблемы"].Style.ForeColor = UiTheme.AllowedFg;
            }

            if (warn.Length > 0 && hasWarnCol)
            {
                gridRow.Cells["Предупреждения"].Style.BackColor = UiTheme.WarningBg;
                gridRow.Cells["Предупреждения"].Style.ForeColor = UiTheme.WarningFg;
            }

            if (isStream)
            {
                gridRow.Cells["IsStream"].Style.BackColor = UiTheme.StreamBg;
                gridRow.Cells["IsStream"].Style.ForeColor = UiTheme.StreamFg;
            }
        }
    }

    private void ApplyDraftFilter()
    {
        if (_lessonDraftTable is null)
        {
            return;
        }

        var filters = new List<string>();
        if (_onlyErrorsCheck?.Checked == true)
        {
            var skipOptional = _skipWarningsCheck?.Checked ?? true;
            filters.Add(skipOptional
                ? "[Проблемы] <> ''"
                : "([Проблемы] <> '' OR [Предупреждения] <> '')");
        }

        var q = _searchQuery.Trim();
        if (q.Length > 0 && _tabs.SelectedTab == _importTab)
        {
            var escaped = EscapeLike(q);
            filters.Add($"([Исходный текст] LIKE '%{escaped}%' OR [Преподаватели] LIKE '%{escaped}%' OR [Аудитории] LIKE '%{escaped}%' OR [Проблемы] LIKE '%{escaped}%')");
        }

        _lessonDraftTable.DefaultView.RowFilter = string.Join(" AND ", filters);
        HighlightDraftRows();
    }

    private void UpdateImportSummary()
    {
        if (_importSummaryLabel is null)
        {
            return;
        }

        if (_draft is null)
        {
            _importSummaryLabel.Text = "Шаг 1: выберите файл расписания (.xlsx) → Шаг 2: создайте справочники → Шаг 3: подтвердите готовые строки → Шаг 4: перенесите в расписание.";
            _importSummaryLabel.ForeColor = UiTheme.TextMuted;
            return;
        }

        var total = _draft.ProposedLessons.Count;
        var errorIds = _draft.Issues.Where(x => x.Severity == "ERROR" && x.DraftId.Length > 0).Select(x => x.DraftId).ToHashSet(StringComparer.Ordinal);
        var withErrors = _draft.ProposedLessons.Count(x => !x.AddedToPackage && errorIds.Contains(x.DraftId));
        var ready = _draft.ProposedLessons.Count(x => x.Confirmed && !x.AddedToPackage && !errorIds.Contains(x.DraftId));
        var added = _draft.ProposedLessons.Count(x => x.AddedToPackage);
        _importSummaryLabel.Text = $"Распознано занятий: {total}   |   Готовы к переносу: {total - withErrors - added}   |   Блокирующих ошибок/конфликтов: {withErrors}   |   Подтверждено: {ready}   |   Перенесено: {added}";
        _importSummaryLabel.ForeColor = withErrors > 0 ? UiTheme.ErrorFg : UiTheme.AllowedFg;
    }

    private void SyncDraftTables()
    {
        if (_draft is null)
        {
            return;
        }

        _rawDraftGrid?.EndEdit();
        _lessonDraftGrid?.EndEdit();
        if (_draftTable is not null)
        {
            for (var i = 0; i < _draft.Cells.Count && i < _draftTable.Rows.Count; i++)
            {
                _draft.Cells[i].CorrectedValue = Convert.ToString(_draftTable.Rows[i][nameof(DraftCell.CorrectedValue)]) ?? "";
            }
        }

        if (_lessonDraftTable is null)
        {
            return;
        }

        var byId = _draft.ProposedLessons.ToDictionary(x => x.DraftId, StringComparer.Ordinal);
        foreach (DataRow data in _lessonDraftTable.Rows)
        {
            if (!byId.TryGetValue(Convert.ToString(data["DraftId"]) ?? "", out var row))
            {
                continue;
            }

            row.GroupId = TextVal(data, "GroupId");
            row.DayOfWeek = TextVal(data, "DayOfWeek");
            row.WeekType = TextVal(data, "WeekType");
            row.PairNumber = TextVal(data, "PairNumber");
            row.SubjectId = TextVal(data, "SubjectId");
            row.LessonTypeId = TextVal(data, "LessonTypeId");
            row.SubgroupId = TextVal(data, "SubgroupId");
            row.TeacherIds = SplitIds(TextVal(data, "TeacherIds"));
            row.RoomIds = SplitIds(TextVal(data, "RoomIds"));
            row.IsStream = TextVal(data, "IsStream");
            row.StreamSessionId = TextVal(data, "StreamSessionId");
            row.Confirmed = data["Подтверждено"] != DBNull.Value && Convert.ToBoolean(data["Подтверждено"], CultureInfo.InvariantCulture);
        }

        _draftDirty = true;

        static string TextVal(DataRow row, string column) => Convert.ToString(row[column], CultureInfo.InvariantCulture) ?? "";

        static List<string> SplitIds(string text) => text
            .Split(['|', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private void ReparseDraft()
    {
        if (_draft is null)
        {
            return;
        }

        ClearTemporaryTransferIssues();
        SyncDraftTables();
        LegacyScheduleImporter.Parse(_draft, _package);
        ShowDraft(_draft);
        _status.Text = $"Разбор обновлён: занятий {_draft.ProposedLessons.Count}, ошибок {_draft.Issues.Count(x => x.Severity == "ERROR")}.";
    }

    private void AutoPopulateDictionaries()
    {
        if (_draft is null)
        {
            MessageBox.Show(this, "Сначала выполните шаг 1 — загрузите файл расписания Excel.", "Импорт", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ClearTemporaryTransferIssues();
        CommitGridEdits();
        SyncDraftTables();
        var added = LegacyScheduleImporter.AutoPopulateMissingDictionaries(_draft, _package);
        LoadDataTables(_package);
        ShowDraft(_draft);
        if (added.Groups + added.Bells + added.Teachers + added.Subjects + added.Rooms > 0)
        {
            _dirty = true;
        }

        var remainingErrors = _draft.Issues.Where(x => x.Severity == "ERROR" && x.DraftId.Length > 0).Select(x => x.DraftId).Distinct().Count();
        _status.Text = $"Справочники созданы: групп +{added.Groups}, звонков +{added.Bells}, преп. +{added.Teachers}, дисц. +{added.Subjects}, ауд. +{added.Rooms}.";
        MessageBox.Show(
            this,
            $"Справочники обновлены:\n" +
            $"• Учебных групп: +{added.Groups}\n" +
            $"• Слотов звонков: +{added.Bells}\n" +
            $"• Преподавателей: +{added.Teachers}\n" +
            $"• Дисциплин: +{added.Subjects}\n" +
            $"• Аудиторий: +{added.Rooms}\n\n" +
            (remainingErrors == 0
                ? "Ошибок не осталось! Нажмите «3. Подтвердить корректные» и «4. Перенести в расписание»."
                : $"Строк с ошибками/конфликтами: {remainingErrors}. Откройте вкладку «Очередь конфликтов», чтобы исправить их группами, или подтвердите уже готовые строки."),
            "Шаг 2 выполнен",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void ConfirmAllValidDraftRows()
    {
        if (_draft is null)
        {
            MessageBox.Show(this, "Сначала загрузите файл расписания Excel.", "Импорт", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ClearTemporaryTransferIssues();
        SyncDraftTables();
        var newlyConfirmed = LegacyScheduleImporter.AutoConfirmValidLessons(_draft, _package);
        ShowDraft(_draft);
        var totalConfirmed = _draft.ProposedLessons.Count(x => x.Confirmed && !x.AddedToPackage);
        var errorIds = _draft.Issues.Where(x => x.Severity == "ERROR" && x.DraftId.Length > 0).Select(x => x.DraftId).Distinct().Count();
        _status.Text = $"Подтверждено строк: {totalConfirmed} (новых +{newlyConfirmed}). С ошибками осталось: {errorIds}.";
    }

    private void AssignSelectedDraftRows(bool forceBatch = false)
    {
        if (_draft is null || _lessonDraftGrid is null)
        {
            return;
        }

        SyncDraftTables();
        var selectedIds = _lessonDraftGrid.SelectedRows
            .Cast<DataGridViewRow>()
            .Select(r => Convert.ToString(r.Cells["DraftId"].Value) ?? "")
            .Where(id => id.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        if (selectedIds.Count == 0 && _lessonDraftGrid.CurrentRow is not null)
        {
            var id = Convert.ToString(_lessonDraftGrid.CurrentRow.Cells["DraftId"].Value) ?? "";
            if (id.Length > 0)
            {
                selectedIds.Add(id);
            }
        }

        var lessons = _draft.ProposedLessons.Where(x => selectedIds.Contains(x.DraftId) && !x.AddedToPackage).ToList();
        if (lessons.Count == 0)
        {
            MessageBox.Show(this, "Выделите в таблице одну или несколько ещё не перенесённых строк (можно зажать Shift или Ctrl).", "Назначение параметров", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (forceBatch || lessons.Count > 1)
        {
            ApplyBatchAssignFormToLessons(lessons);
        }
        else
        {
            ApplyAssignFormToLessons(lessons);
        }
    }

    private void ApplyBatchAssignFormToLessons(List<DraftLesson> lessons)
    {
        if (_draft is null || lessons.Count == 0)
        {
            return;
        }

        using var form = new BatchDraftAssignForm(_package, _draft, lessons);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (form.AddedTeachers.Count > 0 || form.AddedRooms.Count > 0)
        {
            _package["Teachers"].AddRange(form.AddedTeachers);
            _package["Rooms"].AddRange(form.AddedRooms);
            LoadDataTables(_package);
            _dirty = true;
        }

        foreach (var item in form.Assignments)
        {
            var lesson = item.Lesson;
            if (item.IsStream)
            {
                lesson.IsStream = "true";
                lesson.RoomIds = [];
                lesson.RoomNames = "";
                var streamSubjId = EnsureStreamSubjectForLesson(lesson);
                if (!string.IsNullOrEmpty(streamSubjId))
                {
                    lesson.SubjectId = streamSubjId;
                }

                lesson.StreamSessionId = $"STR-{lesson.DayOfWeek}-{lesson.PairNumber}-{NormalizeTag(lesson.SubjectName)}";
            }
            else
            {
                lesson.IsStream = "false";
                lesson.StreamSessionId = "";
                lesson.RoomIds = [.. item.RoomIds];
                lesson.RoomNames = string.Join("; ", item.RoomNames);
            }

            lesson.TeacherIds = [.. item.TeacherIds];
            lesson.TeacherNames = string.Join("; ", item.TeacherNames);
        }

        ClearTemporaryTransferIssues();
        LegacyScheduleImporter.Validate(_draft, _package);
        if (form.AutoConfirm)
        {
            var errIds = _draft.Issues.Where(x => x.Severity == "ERROR" && x.DraftId.Length > 0).Select(x => x.DraftId).ToHashSet(StringComparer.Ordinal);
            foreach (var lesson in lessons)
            {
                if (!errIds.Contains(lesson.DraftId))
                {
                    lesson.Confirmed = true;
                }
            }

            LegacyScheduleImporter.Validate(_draft, _package);
        }

        _draftDirty = true;
        LoadDataTables(_package);
        ShowDraft(_draft);
        _status.Text = $"Построчно обновлено строк в черновике: {lessons.Count}.";
    }

    private void ApplyAssignFormToLessons(List<DraftLesson> lessons)
    {
        if (_draft is null || lessons.Count == 0)
        {
            return;
        }

        using var form = new DraftLessonAssignForm(_package, lessons);
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (form.AddedTeachers.Count > 0 || form.AddedRooms.Count > 0)
        {
            _package["Teachers"].AddRange(form.AddedTeachers);
            _package["Rooms"].AddRange(form.AddedRooms);
            LoadDataTables(_package);
            _dirty = true;
        }

        foreach (var lesson in lessons)
        {
            if (form.ApplyWeek)
            {
                lesson.WeekType = form.SelectedWeekType;
            }

            if (form.ApplyStream)
            {
                if (form.SelectedIsStream)
                {
                    lesson.IsStream = "true";
                    lesson.RoomIds = [];
                    lesson.RoomNames = "";
                    var streamSubjId = EnsureStreamSubjectForLesson(lesson);
                    if (!string.IsNullOrEmpty(streamSubjId))
                    {
                        lesson.SubjectId = streamSubjId;
                    }

                    lesson.StreamSessionId = $"STR-{lesson.DayOfWeek}-{lesson.PairNumber}-{NormalizeTag(lesson.SubjectName)}";
                }
                else
                {
                    lesson.IsStream = "false";
                    lesson.StreamSessionId = "";
                }
            }

            if (form.ApplyTeachers && (!form.OnlyWhenEmpty || lesson.TeacherIds.Count == 0))
            {
                lesson.TeacherIds = [.. form.SelectedTeacherIds];
                lesson.TeacherNames = string.Join("; ", form.SelectedTeacherNames);
            }

            if (form.ApplyRooms && lesson.IsStream != "true" && (!form.OnlyWhenEmpty || lesson.RoomIds.Count == 0))
            {
                lesson.RoomIds = [.. form.SelectedRoomIds];
                lesson.RoomNames = string.Join("; ", form.SelectedRoomNames);
            }
        }

        ClearTemporaryTransferIssues();
        LegacyScheduleImporter.Validate(_draft, _package);
        if (form.AutoConfirm)
        {
            var errIds = _draft.Issues.Where(x => x.Severity == "ERROR" && x.DraftId.Length > 0).Select(x => x.DraftId).ToHashSet(StringComparer.Ordinal);
            foreach (var lesson in lessons)
            {
                if (!errIds.Contains(lesson.DraftId))
                {
                    lesson.Confirmed = true;
                }
            }

            LegacyScheduleImporter.Validate(_draft, _package);
        }

        _draftDirty = true;
        LoadDataTables(_package);
        ShowDraft(_draft);
        _status.Text = $"Обновлено строк в черновике: {lessons.Count}.";
    }

    private void AddConfirmedDraftLessons()
    {
        if (_draft is null)
        {
            MessageBox.Show(this, "Сначала загрузите файл расписания Excel.", "Импорт", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ClearTemporaryTransferIssues();
        SyncDraftTables();
        LegacyScheduleImporter.Validate(_draft, _package);
        var errorIds = _draft.Issues.Where(x => x.Severity == "ERROR" && x.DraftId.Length > 0).Select(x => x.DraftId).ToHashSet(StringComparer.Ordinal);
        var candidates = _draft.ProposedLessons.Where(x => x.Confirmed && !x.AddedToPackage && !errorIds.Contains(x.DraftId)).ToArray();
        if (candidates.Length == 0)
        {
            ShowDraft(_draft);
            var blockedCount = _draft.ProposedLessons.Count(x => !x.AddedToPackage && errorIds.Contains(x.DraftId));
            var hint = blockedCount > 0
                ? $"Нет готовых подтверждённых строк: у {blockedCount} строк есть ошибки или конфликты (см. вкладку «Очередь конфликтов»)."
                : "Нет подтверждённых строк без ошибок. Сначала нажмите «2. Создать справочники», затем «3. Подтвердить корректные».";
            MessageBox.Show(this, hint, "Импорт расписания", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var proposed = _package.ToDictionary(x => x.Key, x => x.Value.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(), StringComparer.Ordinal);
        foreach (var item in candidates)
        {
            proposed["Schedule"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ScheduleId"] = item.DraftId,
                ["DayOfWeek"] = item.DayOfWeek,
                ["WeekType"] = item.WeekType,
                ["PairNumber"] = item.PairNumber,
                ["StartTime"] = item.StartTime,
                ["EndTime"] = item.EndTime,
                ["GroupId"] = item.GroupId,
                ["SubgroupId"] = item.SubgroupId,
                ["SubjectId"] = item.SubjectId,
                ["LessonTypeId"] = item.LessonTypeId,
                ["IsStream"] = item.IsStream,
                ["StreamSessionId"] = item.StreamSessionId,
                ["Comment"] = ""
            });
            proposed["ScheduleTeachers"].AddRange(item.TeacherIds.Select((id, i) => new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ScheduleId"] = item.DraftId,
                ["TeacherId"] = id,
                ["Sequence"] = i.ToString(CultureInfo.InvariantCulture)
            }));
            proposed["ScheduleRooms"].AddRange(item.RoomIds.Select((id, i) => new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ScheduleId"] = item.DraftId,
                ["RoomId"] = id,
                ["Sequence"] = i.ToString(CultureInfo.InvariantCulture)
            }));
        }

        var candidateById = candidates.ToDictionary(c => c.DraftId, StringComparer.Ordinal);
        string ResolveDraftId(ValidationIssue issue)
        {
            if (issue.Row is not >= 2)
            {
                return "";
            }

            var idx = issue.Row.Value - 2;
            var tableName = issue.Table;
            if (tableName is "Schedule" or "ScheduleTeachers" or "ScheduleRooms" && idx >= 0 && idx < proposed[tableName].Count)
            {
                var sid = proposed[tableName][idx].GetValueOrDefault("ScheduleId", "");
                if (candidateById.ContainsKey(sid))
                {
                    return sid;
                }
            }

            return "";
        }

        var addedErrors = PackageValidator.Validate(proposed)
            .Where(i => i.Severity == ValidationSeverity.Error && i.Table is "Schedule" or "ScheduleTeachers" or "ScheduleRooms" or "BellSchedule")
            .Select(i => (Issue: i, DraftId: ResolveDraftId(i)))
            .Where(x => x.DraftId.Length > 0 || x.Issue.Table == "BellSchedule")
            .ToArray();
        if (addedErrors.Length > 0)
        {
            foreach (var (err, did) in addedErrors)
            {
                candidateById.TryGetValue(did, out var lesson);
                _draft.Issues.Add(new(did, "ERROR", "TRANSFER_" + err.Code, err.Message, lesson?.Sheet ?? "", lesson?.CellAddress ?? "", lesson?.OriginalValue ?? ""));
            }

            ShowDraft(_draft);
            var preview = addedErrors.Take(5).Select(x =>
            {
                if (x.DraftId.Length > 0 && candidateById.TryGetValue(x.DraftId, out var l))
                {
                    return $"• [{l.CellAddress}] {x.Issue.Message}";
                }

                return "• " + x.Issue.Message;
            });
            MessageBox.Show(
                this,
                $"Перенос остановлен: найдено ошибок/конфликтов — {addedErrors.Length} (первые 5):\n\n" +
                string.Join("\n", preview) +
                "\n\nПолный список показан на панели «Временные ошибки переноса» и во вкладке «Очередь конфликтов».",
                "Импорт расписания",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        _package = proposed;
        foreach (var row in candidates)
        {
            row.AddedToPackage = true;
        }

        LoadDataTables(_package);
        _dirty = true;
        ShowDraft(_draft);
        ValidatePackage(showMessage: false);
        _status.Text = $"В основное расписание перенесено занятий: {candidates.Length}.";
        if (MessageBox.Show(this, $"В основное расписание успешно добавлено занятий: {candidates.Length}.\n\nПерейти к просмотру сетки расписания?", "Импорт завершён", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
        {
            _tabs.SelectedTab = _scheduleTab;
        }
    }

    private void SaveImportDraft()
    {
        if (_draft is null)
        {
            MessageBox.Show(this, "Сначала загрузите файл расписания Excel.", "Нет черновика", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Сохранить черновик импорта",
            Filter = "Черновик расписания (*.json)|*.json",
            FileName = "Черновик-импорта.json",
            AddExtension = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (File.Exists(dialog.FileName)
            && MessageBox.Show(
                this,
                $"Файл «{Path.GetFileName(dialog.FileName)}» уже существует.\n\nПеред перезаписью прежняя версия будет сохранена рядом в этой же папке с именем «{Path.GetFileName(dialog.FileName)}.bak-ГГГГММДД-ЧЧММСС».\n\nПерезаписать черновик?",
                "Подтверждение сохранения черновика",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            SyncDraftTables();
            SourceWorkbookReader.Save(_draft, dialog.FileName);
            _draftDirty = false;
            _status.Text = $"Черновик сохранён: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            ShowError("Не удалось сохранить черновик", ex);
        }
    }

    private static string NormalizeTag(string value)
    {
        var norm = new string(value.Trim().ToUpperInvariant().Replace('Ё', 'Е').Where(char.IsLetterOrDigit).ToArray());
        return norm.Length == 0 ? "STREAM" : norm[..Math.Min(12, norm.Length)];
    }
}
