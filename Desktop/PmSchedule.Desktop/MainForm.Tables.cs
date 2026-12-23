using System.Data;
using System.Globalization;
using PmSchedule.Desktop.Data;
using PmSchedule.Desktop.Import;
using PmSchedule.Desktop.UI;

namespace PmSchedule.Desktop;

internal sealed partial class MainForm
{
    private void BuildTableGrids()
    {
        foreach (var table in PackageSchema.Tables.Keys)
        {
            var tab = new TabPage(TableCaptions[table]) { Name = table };
            _tablePages[table] = tab;
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AutoGenerateColumns = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText,
                EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                MultiSelect = true,
                BindingContext = BindingContext
            };
            UiTheme.StyleGrid(grid);
            AttachRowNumbers(grid, 48);
            grid.DataError += (_, e) => { e.ThrowException = false; _status.Text = "Не удалось принять значение ячейки."; };
            grid.CellValueChanged += (_, _) =>
            {
                if (_suppressTableEvents) return;
                if (DictionaryTables.Contains(table)) _lookupRefreshPending = true;
                MarkDirty();
            };
            grid.UserDeletedRow += (_, _) =>
            {
                if (_suppressTableEvents) return;
                if (DictionaryTables.Contains(table)) _lookupRefreshPending = true;
                MarkDirty();
            };
            grid.UserDeletingRow += (_, e) =>
            {
                if (e.Row is not null && TryDescribeRowUsage(table, e.Row, out var blockReason))
                {
                    MessageBox.Show(this, blockReason, "Удаление запрещено", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                    return;
                }

                if (MessageBox.Show(this, "Удалить выбранную строку?", "Подтверждение удаления", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    e.Cancel = true;
                }
            };
            _grids[table] = grid;
            tab.Controls.Add(grid);
        }

        foreach (var table in DictionaryTabOrder)
        {
            _dictTabs.TabPages.Add(_tablePages[table]);
        }

        foreach (var table in ExpertTabOrder)
        {
            _expertTabs.TabPages.Add(_tablePages[table]);
        }

        _expertTab.Controls.Add(_expertTabs);
    }

    private void BuildDictionariesTab()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(12, 8, 12, 8),
            BackColor = UiTheme.SurfaceBg
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _dictHintLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = UiTheme.TextMuted,
            Margin = new Padding(0, 4, 12, 2)
        };
        _dictFillBellsBtn = new Button
        {
            Text = "Заполнить стандартные звонки (пары 0–5)",
            AutoSize = true,
            Height = 28,
            Margin = new Padding(0),
            Visible = false
        };
        UiTheme.StyleButton(_dictFillBellsBtn, UiTone.Primary, bold: true);
        _dictFillBellsBtn.Click += (_, _) => FillStandardBells();

        bar.Controls.Add(_dictHintLabel, 0, 0);
        bar.Controls.Add(_dictFillBellsBtn, 1, 0);

        _dictTabs.SelectedIndexChanged += (_, _) =>
        {
            UpdateDictionaryHint();
            ApplySearchCurrent();
        };
        UpdateDictionaryHint();
        _dictTab.Controls.Add(_dictTabs);
        _dictTab.Controls.Add(bar);
    }

    private void UpdateDictionaryHint()
    {
        if (_dictHintLabel is null) return;
        var selected = _dictTabs.SelectedTab?.Name ?? "";
        if (_dictFillBellsBtn is not null)
        {
            _dictFillBellsBtn.Visible = selected == "BellSchedule";
        }

        _dictHintLabel.Text = selected switch
        {
            "Groups" => "Учебные группы. Названия и специальности заполняются автоматически при импорте Excel. Нижнюю пустую строку (*) заполнять не нужно.",
            "Teachers" => "Преподаватели. Если в исходном Excel указана только фамилия, вместо имени ставится «—»; при необходимости ФИО можно дополнить.",
            "Subjects" => "Дисциплины: название, тип занятия и отметка о потоке.",
            "Rooms" => "Аудитории и спортивный зал (спз — Новый корпус). Для добавления новой аудитории начните ввод в пустой строке.",
            "BellSchedule" => "Расписание звонков (пары 0–5 по дням недели). Для быстрого заполнения стандартной сетки БГТУ нажмите кнопку справа.",
            "WeekCalendar" => "Исключения календаря недель: обычные недели чередуются автоматически от опорной даты. Добавляйте понедельник только для каникул или сдвига чётности.",
            _ => "Редактирование справочников, звонков и календаря недель."
        };
    }

    private static void AttachRowNumbers(DataGridView grid, int width = 48)
    {
        grid.RowHeadersVisible = true;
        grid.RowHeadersWidth = width;
        grid.RowPostPaint += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            var isNewRow = grid.AllowUserToAddRows && e.RowIndex == grid.NewRowIndex;
            var text = isNewRow ? "*" : (e.RowIndex + 1).ToString(CultureInfo.InvariantCulture);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                grid.RowHeadersDefaultCellStyle.Font ?? grid.Font,
                new Rectangle(e.RowBounds.Left + 2, e.RowBounds.Top, grid.RowHeadersWidth - 6, e.RowBounds.Height),
                grid.RowHeadersDefaultCellStyle.ForeColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        };
    }

    private void ApplyGridColumnVisibility()
    {
        foreach (var (table, grid) in _grids)
        {
            NormalHiddenColumns.TryGetValue(table, out var normalHidden);
            foreach (DataGridViewColumn col in grid.Columns)
            {
                if (HiddenGuidColumns.Contains(col.Name) && string.Equals(col.Name, PrimaryIdFor(table), StringComparison.Ordinal))
                {
                    col.Visible = _expertMode;
                    continue;
                }

                if (normalHidden is not null && normalHidden.Contains(col.Name))
                {
                    col.Visible = _expertMode;
                }
            }
        }
    }

    private static string? PrimaryIdFor(string table) => table switch
    {
        "Groups" => "GroupId",
        "Teachers" => "TeacherId",
        "Subjects" => "SubjectId",
        "Rooms" => "RoomId",
        "Subgroups" => "SubgroupId",
        _ => null
    };

    private void SelectTablePage(string table)
    {
        if (DictionaryTabOrder.Contains(table))
        {
            _tabs.SelectedTab = _dictTab;
            _dictTabs.SelectedTab = _tablePages[table];
            return;
        }

        if (!_expertMode) ToggleExpertMode(true);
        if (_expertMenuItem is not null) _expertMenuItem.Checked = true;
        _tabs.SelectedTab = _expertTab;
        _expertTabs.SelectedTab = _tablePages[table];
    }

    private void LoadDataTables(Dictionary<string, List<Dictionary<string, string>>> package)
    {
        _package = package;
        _data.Clear();
        foreach (var (table, headers) in PackageSchema.Tables)
        {
            var dt = new DataTable(table) { CaseSensitive = true };
            foreach (var header in headers) dt.Columns.Add(header, typeof(string));
            foreach (var record in package[table])
            {
                var row = dt.NewRow();
                foreach (var header in headers) row[header] = record.GetValueOrDefault(header, "");
                dt.Rows.Add(row);
            }

            _data[table] = dt;
            _grids[table].DataSource = dt;
            foreach (DataGridViewColumn col in _grids[table].Columns)
            {
                col.SortMode = DataGridViewColumnSortMode.Automatic;
                col.HeaderText = FieldCaptions.GetValueOrDefault(col.Name, col.Name);
            }
        }

        ConfigureLookupColumns();
        ApplyGridColumnVisibility();
        _scheduleGridView.Bind(_package);
        _replacementSheetView.Bind(_package);
    }

    private void ConfigureLookupColumns()
    {
        void Lookup(string table, string column, string lookupTable, string id, params string[] labels)
        {
            var grid = _grids[table];
            var existing = grid.Columns[column];
            if (existing is null) return;
            var index = existing.Index;
            grid.Columns.Remove(column);
            var options = new DataTable();
            options.Columns.Add("Id", typeof(string));
            options.Columns.Add("Label", typeof(string));
            options.Rows.Add("", "— не выбрано —");
            var known = new HashSet<string>(StringComparer.Ordinal) { "" };
            foreach (DataRow row in _data[lookupTable].Rows)
            {
                var itemId = Convert.ToString(row[id]) ?? "";
                if (!known.Add(itemId)) continue;
                var name = string.Join(" ", labels.Select(x => Convert.ToString(row[x])).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase));
                options.Rows.Add(itemId, name);
            }

            foreach (DataRow row in _data[table].Rows)
            {
                var current = Convert.ToString(row[column]) ?? "";
                if (known.Add(current)) options.Rows.Add(current, current);
            }

            grid.Columns.Insert(index, new DataGridViewComboBoxColumn
            {
                Name = column,
                HeaderText = FieldCaptions.GetValueOrDefault(column, column),
                DataPropertyName = column,
                DataSource = options,
                ValueMember = "Id",
                DisplayMember = "Label",
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                FlatStyle = FlatStyle.Flat,
                SortMode = DataGridViewColumnSortMode.Automatic
            });
        }

        void ChoiceCombo(string table, string column, params (string Value, string Label)[] choices)
        {
            var grid = _grids[table];
            var existing = grid.Columns[column];
            if (existing is null) return;
            var index = existing.Index;
            grid.Columns.Remove(column);
            var options = new DataTable();
            options.Columns.Add("Id", typeof(string));
            options.Columns.Add("Label", typeof(string));
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (value, label) in choices)
            {
                if (known.Add(value)) options.Rows.Add(value, label);
            }

            if (known.Add(""))
            {
                var emptyRow = options.NewRow();
                emptyRow["Id"] = "";
                emptyRow["Label"] = "— не выбрано —";
                options.Rows.InsertAt(emptyRow, 0);
            }

            foreach (DataRow row in _data[table].Rows)
            {
                var current = Convert.ToString(row[column]) ?? "";
                if (known.Add(current)) options.Rows.Add(current, current);
            }

            grid.Columns.Insert(index, new DataGridViewComboBoxColumn
            {
                Name = column,
                HeaderText = FieldCaptions.GetValueOrDefault(column, column),
                DataPropertyName = column,
                DataSource = options,
                ValueMember = "Id",
                DisplayMember = "Label",
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                FlatStyle = FlatStyle.Flat,
                SortMode = DataGridViewColumnSortMode.Automatic
            });
        }

        var yesNo = new (string Value, string Label)[] { ("true", "Да"), ("false", "Нет") };
        var dayChoices = new (string Value, string Label)[]
        {
            ("MONDAY", "Понедельник"),
            ("TUESDAY", "Вторник"),
            ("WEDNESDAY", "Среда"),
            ("THURSDAY", "Четверг"),
            ("FRIDAY", "Пятница"),
            ("SATURDAY", "Суббота")
        };
        var weekChoices = new (string Value, string Label)[]
        {
            ("BOTH", "Обе недели"),
            ("NUMERATOR", "Числитель"),
            ("DENOMINATOR", "Знаменатель")
        };

        ChoiceCombo("Groups", "StudyForm", ("FULL_TIME", "Очная"));
        ChoiceCombo("Groups", "IsActive", yesNo);
        ChoiceCombo("Teachers", "IsActive", yesNo);
        ChoiceCombo("LessonTypes", "IsActive", yesNo);
        ChoiceCombo("RoomTypes", "IsActive", yesNo);
        ChoiceCombo("Rooms", "IsActive", yesNo);
        ChoiceCombo("Subgroups", "IsActive", yesNo);
        ChoiceCombo("Subjects", "IsStream", ("false", "Нет (обычное)"), ("true", "Да (поток)"));
        ChoiceCombo("BellSchedule", "DayOfWeek", dayChoices);
        ChoiceCombo("WeekCalendar", "IsExcluded", ("false", "Нет (учебная)"), ("true", "Да (исключена)"));
        ChoiceCombo("WeekCalendar", "WeekTypeOverride", ("", "— авто —"), ("NUMERATOR", "Числитель"), ("DENOMINATOR", "Знаменатель"));
        ChoiceCombo("Manifest", "AnchorWeekType", ("NUMERATOR", "Числитель"), ("DENOMINATOR", "Знаменатель"));
        ChoiceCombo("Schedule", "DayOfWeek", dayChoices);
        ChoiceCombo("Schedule", "WeekType", weekChoices);
        ChoiceCombo("Schedule", "IsStream", ("false", "Нет (обычное)"), ("true", "Да (поток)"));
        ChoiceCombo("Replacements", "ChangeType", ("CHANGE", "Замена"), ("CANCEL", "Отмена"), ("MOVE", "Перенос"));
        ChoiceCombo("Replacements", "TargetIsStream", ("false", "Нет (обычное)"), ("true", "Да (поток)"));

        Lookup("Subjects", "LessonTypeId", "LessonTypes", "LessonTypeId", "Name");
        Lookup("Rooms", "RoomTypeId", "RoomTypes", "RoomTypeId", "Name");
        Lookup("Subgroups", "GroupId", "Groups", "GroupId", "ShortName");
        Lookup("Schedule", "GroupId", "Groups", "GroupId", "ShortName");
        Lookup("Schedule", "SubgroupId", "Subgroups", "SubgroupId", "Name");
        Lookup("Schedule", "SubjectId", "Subjects", "SubjectId", "ShortName");
        Lookup("Schedule", "LessonTypeId", "LessonTypes", "LessonTypeId", "Name");
        Lookup("ScheduleTeachers", "TeacherId", "Teachers", "TeacherId", "DisplayName");
        Lookup("ScheduleRooms", "RoomId", "Rooms", "RoomId", "OriginalName");
        Lookup("ReplacementTeachers", "TeacherId", "Teachers", "TeacherId", "DisplayName");
        Lookup("ReplacementRooms", "RoomId", "Rooms", "RoomId", "OriginalName");
        Lookup("Replacements", "GroupId", "Groups", "GroupId", "ShortName");
        Lookup("Replacements", "SubgroupId", "Subgroups", "SubgroupId", "Name");
        Lookup("Replacements", "TargetSubjectId", "Subjects", "SubjectId", "ShortName");
        Lookup("Replacements", "TargetLessonTypeId", "LessonTypes", "LessonTypeId", "Name");
    }

    private void ApplySearch(string query)
    {
        _searchQuery = query;
        ApplySearchCurrent();
    }

    private void ApplySearchCurrent()
    {
        if (_tabs.SelectedTab == _importTab)
        {
            ApplyDraftFilter();
            return;
        }

        string? selected = null;
        if (_tabs.SelectedTab == _dictTab) selected = _dictTabs.SelectedTab?.Name;
        else if (_tabs.SelectedTab == _expertTab) selected = _expertTabs.SelectedTab?.Name;

        if (selected is null || !_data.TryGetValue(selected, out var table)) return;
        var value = _searchQuery.Trim();
        if (value.Length == 0)
        {
            table.DefaultView.RowFilter = "";
            return;
        }

        var escaped = EscapeLike(value);
        table.DefaultView.RowFilter = string.Join(
            " OR ",
            table.Columns.Cast<DataColumn>().Select(c => $"CONVERT([{c.ColumnName}], 'System.String') LIKE '%{escaped}%'"));
    }

    private static string EscapeLike(string value) =>
        value.Replace("'", "''", StringComparison.Ordinal)
            .Replace("[", "[[]", StringComparison.Ordinal)
            .Replace("%", "[%]", StringComparison.Ordinal)
            .Replace("*", "[*]", StringComparison.Ordinal);

    private void ReloadOneTable(string table)
    {
        var dt = _data[table];
        dt.Rows.Clear();
        foreach (var record in _package[table])
        {
            var row = dt.NewRow();
            foreach (var header in PackageSchema.Tables[table]) row[header] = record.GetValueOrDefault(header, "");
            dt.Rows.Add(row);
        }
    }

    private void CommitGridEdits()
    {
        foreach (var grid in _grids.Values)
        {
            grid.EndEdit();
            if (grid.DataSource is BindingSource source) source.EndEdit();
        }

        _suppressTableEvents = true;
        try
        {
            foreach (var (table, dt) in _data)
            {
                var rows = new List<Dictionary<string, string>>();
                foreach (DataRow row in dt.Rows)
                {
                    var record = PackageSchema.Tables[table].ToDictionary(h => h, h => Convert.ToString(row[h], CultureInfo.InvariantCulture) ?? "", StringComparer.Ordinal);
                    if (IsBlankTableRow(table, record)) continue;
                    EnsureRequiredDefaults(table, record, _package);
                    foreach (var header in PackageSchema.Tables[table])
                    {
                        var updatedValue = record.GetValueOrDefault(header, "");
                        if (!StringComparer.Ordinal.Equals(Convert.ToString(row[header], CultureInfo.InvariantCulture) ?? "", updatedValue))
                        {
                            row[header] = updatedValue;
                        }
                    }

                    rows.Add(record);
                }

                _package[table] = rows;
            }
        }
        finally
        {
            _suppressTableEvents = false;
        }
    }

    private static void EnsureRequiredDefaults(string table, Dictionary<string, string> r, Dictionary<string, List<Dictionary<string, string>>> package)
    {
        var primaryKey = table switch
        {
            "Groups" => "GroupId",
            "Teachers" => "TeacherId",
            "LessonTypes" => "LessonTypeId",
            "Subjects" => "SubjectId",
            "RoomTypes" => "RoomTypeId",
            "Rooms" => "RoomId",
            "Subgroups" => "SubgroupId",
            "Schedule" => "ScheduleId",
            "Replacements" => "ReplacementId",
            _ => null
        };
        if (primaryKey is not null && string.IsNullOrWhiteSpace(r.GetValueOrDefault(primaryKey)))
        {
            r[primaryKey] = Guid.NewGuid().ToString("D");
        }

        if (r.ContainsKey("IsActive") && string.IsNullOrWhiteSpace(r["IsActive"])) r["IsActive"] = "true";
        if (r.ContainsKey("Sequence") && string.IsNullOrWhiteSpace(r["Sequence"])) r["Sequence"] = "0";

        switch (table)
        {
            case "Groups":
                if (string.IsNullOrWhiteSpace(r["ShortName"]) && !string.IsNullOrWhiteSpace(r["FullName"]))
                    r["ShortName"] = r["FullName"].Trim();
                if (string.IsNullOrWhiteSpace(r["FullName"]) && !string.IsNullOrWhiteSpace(r["ShortName"]))
                    r["FullName"] = r["ShortName"].Trim();
                if (string.IsNullOrWhiteSpace(r["StudyForm"]))
                    r["StudyForm"] = "FULL_TIME";
                if (string.IsNullOrWhiteSpace(r["Course"]))
                    r["Course"] = "1";
                break;

            case "Teachers":
                if (string.IsNullOrWhiteSpace(r["FirstName"])) r["FirstName"] = "—";
                if (string.IsNullOrWhiteSpace(r["DisplayName"]))
                {
                    var nameParts = new[]
                    {
                        r["LastName"].Trim(),
                        r["FirstName"].Trim() == "—" ? "" : r["FirstName"].Trim(),
                        r["MiddleName"].Trim()
                    }.Where(x => x.Length > 0);
                    r["DisplayName"] = string.Join(" ", nameParts);
                }

                break;

            case "Subjects":
                if (string.IsNullOrWhiteSpace(r["IsStream"])) r["IsStream"] = "false";
                if (string.IsNullOrWhiteSpace(r["FullName"]) && !string.IsNullOrWhiteSpace(r["ShortName"]))
                    r["FullName"] = r["ShortName"].Trim();
                if (string.IsNullOrWhiteSpace(r["ShortName"]) && !string.IsNullOrWhiteSpace(r["FullName"]))
                    r["ShortName"] = LegacyScheduleImporter.AbbreviateSubjectName(r["FullName"], r["IsStream"] == "true");
                if (string.IsNullOrWhiteSpace(r["LessonTypeId"]))
                    r["LessonTypeId"] = package["LessonTypes"].FirstOrDefault()?.GetValueOrDefault("LessonTypeId", "") ?? "";
                break;

            case "Rooms":
                if (string.IsNullOrWhiteSpace(r["RoomNumber"]) && !string.IsNullOrWhiteSpace(r["OriginalName"]))
                    r["RoomNumber"] = r["OriginalName"].Trim();
                if (string.IsNullOrWhiteSpace(r["OriginalName"]) && !string.IsNullOrWhiteSpace(r["RoomNumber"]))
                    r["OriginalName"] = r["RoomNumber"].Trim();
                break;

            case "WeekCalendar":
                if (string.IsNullOrWhiteSpace(r["IsExcluded"])) r["IsExcluded"] = "false";
                break;

            case "Schedule":
                if (string.IsNullOrWhiteSpace(r["WeekType"])) r["WeekType"] = "BOTH";
                if (string.IsNullOrWhiteSpace(r["IsStream"])) r["IsStream"] = "false";
                break;
        }
    }

    private static bool IsBlankTableRow(string table, Dictionary<string, string> record)
    {
        if (record.Values.All(string.IsNullOrWhiteSpace)) return true;
        bool Empty(string key) => string.IsNullOrWhiteSpace(record.GetValueOrDefault(key, ""));
        return table switch
        {
            "Subgroups" => Empty("GroupId") && Empty("Name"),
            "Groups" => Empty("FullName") && Empty("ShortName") && Empty("Course") && Empty("Specialty"),
            "Teachers" => Empty("LastName") && Empty("FirstName") && Empty("DisplayName"),
            "Subjects" => Empty("FullName") && Empty("ShortName") && Empty("Code"),
            "Rooms" => Empty("OriginalName") && Empty("RoomNumber") && Empty("Description"),
            "LessonTypes" or "RoomTypes" => Empty("Name"),
            "BellSchedule" => Empty("DayOfWeek") && Empty("PairNumber") && Empty("StartTime") && Empty("EndTime"),
            "WeekCalendar" => Empty("WeekStartDate"),
            _ => false
        };
    }

    private bool TryDescribeRowUsage(string table, DataGridViewRow row, out string reason)
    {
        reason = "";
        string CellVal(string colName)
        {
            if (row.DataGridView is null || !row.DataGridView.Columns.Contains(colName)) return "";
            return (Convert.ToString(row.Cells[colName].Value, CultureInfo.InvariantCulture) ?? "").Trim();
        }

        CommitGridEdits();
        switch (table)
        {
            case "Groups":
            {
                var id = CellVal("GroupId");
                if (id.Length == 0) return false;
                var schedCount = _package["Schedule"].Count(x => x.GetValueOrDefault("GroupId") == id);
                var repCount = _package["Replacements"].Count(x => x.GetValueOrDefault("GroupId") == id);
                var subCount = _package["Subgroups"].Count(x => x.GetValueOrDefault("GroupId") == id);
                if (schedCount + repCount + subCount > 0)
                {
                    reason = $"Нельзя удалить группу «{CellVal("ShortName")}»: она используется в расписании ({schedCount}), заменах ({repCount}) или подгруппах ({subCount}).";
                    return true;
                }
                return false;
            }
            case "Teachers":
            {
                var id = CellVal("TeacherId");
                if (id.Length == 0) return false;
                var stCount = _package["ScheduleTeachers"].Count(x => x.GetValueOrDefault("TeacherId") == id);
                var rtCount = _package["ReplacementTeachers"].Count(x => x.GetValueOrDefault("TeacherId") == id);
                if (stCount + rtCount > 0)
                {
                    reason = $"Нельзя удалить преподавателя «{CellVal("DisplayName")}»: есть ссылки в основном расписании ({stCount}) и заменах ({rtCount}).";
                    return true;
                }
                return false;
            }
            case "Rooms":
            {
                var id = CellVal("RoomId");
                if (id.Length == 0) return false;
                var srCount = _package["ScheduleRooms"].Count(x => x.GetValueOrDefault("RoomId") == id);
                var rrCount = _package["ReplacementRooms"].Count(x => x.GetValueOrDefault("RoomId") == id);
                if (srCount + rrCount > 0)
                {
                    reason = $"Нельзя удалить аудиторию «{CellVal("OriginalName")}»: есть ссылки в расписании ({srCount}) и заменах ({rrCount}).";
                    return true;
                }
                return false;
            }
            case "Subjects":
            {
                var id = CellVal("SubjectId");
                if (id.Length == 0) return false;
                var sCount = _package["Schedule"].Count(x => x.GetValueOrDefault("SubjectId") == id);
                var rCount = _package["Replacements"].Count(x => x.GetValueOrDefault("TargetSubjectId") == id);
                if (sCount + rCount > 0)
                {
                    reason = $"Нельзя удалить дисциплину «{CellVal("ShortName")}»: используется в расписании ({sCount}) и заменах ({rCount}).";
                    return true;
                }
                return false;
            }
            case "LessonTypes":
            {
                var id = CellVal("LessonTypeId");
                if (id.Length == 0) return false;
                var subjCount = _package["Subjects"].Count(x => x.GetValueOrDefault("LessonTypeId") == id);
                var sCount = _package["Schedule"].Count(x => x.GetValueOrDefault("LessonTypeId") == id);
                if (subjCount + sCount > 0)
                {
                    reason = $"Нельзя удалить тип занятия «{CellVal("Name")}»: на него ссылаются дисциплины ({subjCount}) или занятия ({sCount}).";
                    return true;
                }
                return false;
            }
            case "RoomTypes":
            {
                var id = CellVal("RoomTypeId");
                if (id.Length == 0) return false;
                var rCount = _package["Rooms"].Count(x => x.GetValueOrDefault("RoomTypeId") == id);
                if (rCount > 0)
                {
                    reason = $"Нельзя удалить тип помещения «{CellVal("Name")}»: к нему привязаны аудитории ({rCount}).";
                    return true;
                }
                return false;
            }
            case "Subgroups":
            {
                var id = CellVal("SubgroupId");
                if (id.Length == 0) return false;
                var sCount = _package["Schedule"].Count(x => x.GetValueOrDefault("SubgroupId") == id);
                var rCount = _package["Replacements"].Count(x => x.GetValueOrDefault("SubgroupId") == id);
                if (sCount + rCount > 0)
                {
                    reason = $"Нельзя удалить подгруппу «{CellVal("Name")}»: используется в расписании ({sCount}) и заменах ({rCount}).";
                    return true;
                }
                return false;
            }
            case "Schedule":
            {
                var id = CellVal("ScheduleId");
                if (id.Length == 0) return false;
                var repCount = _package["Replacements"].Count(x => x.GetValueOrDefault("RootScheduleId") == id);
                if (repCount > 0)
                {
                    reason = $"Нельзя удалить базовое занятие: на него ссылаются замены ({repCount}). Сначала удалите связанные замены.";
                    return true;
                }
                return false;
            }
            case "Replacements":
            {
                var id = CellVal("ReplacementId");
                if (id.Length == 0) return false;
                if (_package["Replacements"].Any(x => x.GetValueOrDefault("PreviousReplacementId") == id))
                {
                    reason = "Нельзя удалить промежуточную редакцию замены, на которую ссылается более новая версия.";
                    return true;
                }
                return false;
            }
            default:
                return false;
        }
    }
}
