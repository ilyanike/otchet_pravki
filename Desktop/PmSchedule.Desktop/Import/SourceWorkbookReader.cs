using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using PmSchedule.Desktop.Data;

namespace PmSchedule.Desktop.Import;

internal sealed class DraftCell
{
    [JsonPropertyName("Лист")]
    public string Sheet { get; set; } = "";

    [JsonPropertyName("Ячейка")]
    public string CellAddress { get; set; } = "";

    [JsonPropertyName("Объединение")]
    public string MergedRange { get; set; } = "";

    [JsonPropertyName("Исходное_значение")]
    public string OriginalValue { get; set; } = "";

    [JsonPropertyName("Исправленное_значение")]
    public string CorrectedValue { get; set; } = "";
}

internal sealed class ImportDraft
{
    [JsonPropertyName("Исходный_файл")]
    public string SourceFile { get; set; } = "";

    [JsonPropertyName("Дата_импорта")]
    public DateTimeOffset ImportedAt { get; set; }

    [JsonPropertyName("Ячейки")]
    public List<DraftCell> Cells { get; set; } = [];

    [JsonPropertyName("Исправления")]
    public List<DraftCorrection> Corrections { get; set; } = [];

    [JsonPropertyName("Распознанные_занятия")]
    public List<DraftLesson> ProposedLessons { get; set; } = [];

    [JsonPropertyName("Проблемы")]
    public List<DraftImportIssue> Issues { get; set; } = [];
}

internal sealed class DraftCellReference
{
    [JsonPropertyName("Поле")]
    public string Field { get; set; } = "";

    [JsonPropertyName("Ячейка")]
    public string CellAddress { get; set; } = "";

    [JsonPropertyName("Объединение")]
    public string MergedRange { get; set; } = "";

    [JsonPropertyName("Исходное_значение")]
    public string OriginalValue { get; set; } = "";
}

internal sealed class DraftLesson
{
    [JsonPropertyName("Код_черновика")]
    public string DraftId { get; set; } = Guid.NewGuid().ToString("D");

    [JsonPropertyName("Лист")]
    public string Sheet { get; set; } = "";

    [JsonPropertyName("Ячейка")]
    public string CellAddress { get; set; } = "";

    [JsonPropertyName("Объединение")]
    public string MergedRange { get; set; } = "";

    [JsonPropertyName("Исходное_значение")]
    public string OriginalValue { get; set; } = "";

    [JsonPropertyName("Источники")]
    public List<DraftCellReference> Sources { get; set; } = [];

    [JsonPropertyName("Название_группы")]
    public string GroupName { get; set; } = "";

    [JsonPropertyName("Код_группы")]
    public string GroupId { get; set; } = "";

    [JsonPropertyName("День_недели")]
    public string DayOfWeek { get; set; } = "";

    [JsonPropertyName("Чётность_недели")]
    public string WeekType { get; set; } = "";

    [JsonPropertyName("Пара")]
    public string PairNumber { get; set; } = "";

    [JsonPropertyName("Начало")]
    public string StartTime { get; set; } = "";

    [JsonPropertyName("Окончание")]
    public string EndTime { get; set; } = "";

    [JsonPropertyName("Название_подгруппы")]
    public string SubgroupName { get; set; } = "";

    [JsonPropertyName("Код_подгруппы")]
    public string SubgroupId { get; set; } = "";

    [JsonPropertyName("Название_дисциплины")]
    public string SubjectName { get; set; } = "";

    [JsonPropertyName("Код_дисциплины")]
    public string SubjectId { get; set; } = "";

    [JsonPropertyName("Код_типа_занятия")]
    public string LessonTypeId { get; set; } = "";

    [JsonPropertyName("Преподаватели")]
    public string TeacherNames { get; set; } = "";

    [JsonPropertyName("Коды_преподавателей")]
    public List<string> TeacherIds { get; set; } = [];

    [JsonPropertyName("Аудитории")]
    public string RoomNames { get; set; } = "";

    [JsonPropertyName("Коды_аудиторий")]
    public List<string> RoomIds { get; set; } = [];

    [JsonPropertyName("Потоковое")]
    public string IsStream { get; set; } = "";

    [JsonPropertyName("Код_потока")]
    public string StreamSessionId { get; set; } = "";

    [JsonPropertyName("Подтверждено")]
    public bool Confirmed { get; set; }

    [JsonPropertyName("Перенесено_в_пакет")]
    public bool AddedToPackage { get; set; }
}

internal sealed record DraftImportIssue(
    [property: JsonPropertyName("Код_черновика")] string DraftId,
    [property: JsonPropertyName("Важность")] string Severity,
    [property: JsonPropertyName("Код")] string Code,
    [property: JsonPropertyName("Сообщение")] string Message,
    [property: JsonPropertyName("Лист")] string Sheet,
    [property: JsonPropertyName("Ячейка")] string CellAddress,
    [property: JsonPropertyName("Исходное_значение")] string OriginalValue);

internal sealed class DraftCorrection
{
    [JsonPropertyName("Лист")]
    public string Sheet { get; set; } = "";

    [JsonPropertyName("Ячейка")]
    public string CellAddress { get; set; } = "";

    [JsonPropertyName("Предыдущее_значение")]
    public string PreviousValue { get; set; } = "";

    [JsonPropertyName("Исправленное_значение")]
    public string CorrectedValue { get; set; } = "";

    [JsonPropertyName("Дата_изменения")]
    public DateTimeOffset ChangedAt { get; set; }
}

/// <summary>
/// Чтение исходных книг Excel (.xlsx) и сохранение/загрузка русифицированного черновика импорта.
/// </summary>
internal static class SourceWorkbookReader
{
    private static readonly JsonSerializerOptions SaveJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static ImportDraft Read(string path) => Read(path, PackageSchema.EmptyPackage());

    public static string[] GetVisibleSheetNames(string path)
    {
        using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

        var workbook = OpenXmlHelpers.LoadXml(archive, "xl/workbook.xml");
        var targets = OpenXmlHelpers.ReadWorkbookRelationships(archive);
        var names = new List<string>();

        foreach (var sheet in workbook.Root!.Element(OpenXmlHelpers.MainNs + "sheets")!.Elements(OpenXmlHelpers.MainNs + "sheet"))
        {
            var name = (string?)sheet.Attribute("name") ?? "";
            var state = (string?)sheet.Attribute("state") ?? "visible";
            if (IsSkippedSheet(name, state))
            {
                continue;
            }

            var id = (string?)sheet.Attribute(OpenXmlHelpers.RelNs + "id") ?? "";
            if (id.Length == 0 || !targets.TryGetValue(id, out var target))
            {
                continue;
            }

            var entryPath = OpenXmlHelpers.ResolveSheetEntryPath(target);
            var item = OpenXmlHelpers.FindEntry(archive, entryPath);
            if (item is null)
            {
                continue;
            }

            using var stream = item.Open();
            var doc = XDocument.Load(stream);
            var hasValues = doc.Descendants(OpenXmlHelpers.MainNs + "sheetData")
                .Elements(OpenXmlHelpers.MainNs + "row")
                .SelectMany(r => r.Elements(OpenXmlHelpers.MainNs + "c"))
                .Any(c => c.Element(OpenXmlHelpers.MainNs + "v") is not null || c.Element(OpenXmlHelpers.MainNs + "is") is not null);

            if (hasValues)
            {
                names.Add(name);
            }
        }

        return [.. names];
    }

    public static ImportDraft Read(
        string path,
        Dictionary<string, List<Dictionary<string, string>>> package,
        IReadOnlyCollection<string>? selectedSheets = null)
    {
        using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

        var workbook = OpenXmlHelpers.LoadXml(archive, "xl/workbook.xml");
        var targets = OpenXmlHelpers.ReadWorkbookRelationships(archive);
        var shared = OpenXmlHelpers.ReadSharedStrings(archive);

        var draft = new ImportDraft
        {
            SourceFile = Path.GetFullPath(path),
            ImportedAt = DateTimeOffset.Now
        };
        var filter = selectedSheets is { Count: > 0 }
            ? new HashSet<string>(selectedSheets, StringComparer.Ordinal)
            : null;

        foreach (var sheet in workbook.Root!.Element(OpenXmlHelpers.MainNs + "sheets")!.Elements(OpenXmlHelpers.MainNs + "sheet"))
        {
            var name = (string?)sheet.Attribute("name") ?? "";
            var state = (string?)sheet.Attribute("state") ?? "visible";
            if (IsSkippedSheet(name, state))
            {
                continue;
            }

            if (filter is not null && !filter.Contains(name))
            {
                continue;
            }

            var id = (string?)sheet.Attribute(OpenXmlHelpers.RelNs + "id") ?? "";
            if (id.Length == 0 || !targets.TryGetValue(id, out var target))
            {
                continue;
            }

            var entry = OpenXmlHelpers.ResolveSheetEntryPath(target);
            var doc = OpenXmlHelpers.LoadXml(archive, entry);
            var merges = doc.Descendants(OpenXmlHelpers.MainNs + "mergeCell")
                .Select(x => (string?)x.Attribute("ref"))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToArray();

            var cells = doc.Descendants(OpenXmlHelpers.MainNs + "sheetData")
                .Elements(OpenXmlHelpers.MainNs + "row")
                .SelectMany(r => r.Elements(OpenXmlHelpers.MainNs + "c"));

            foreach (var cell in cells)
            {
                var address = (string?)cell.Attribute("r") ?? "";
                if (address.Length == 0)
                {
                    continue;
                }

                var value = OpenXmlHelpers.ReadCellValue(cell, shared, "TRUE", "FALSE");
                var merge = merges.FirstOrDefault(x => Contains(x!, address)) ?? "";
                if (value.Length == 0 && merge.Length == 0)
                {
                    continue;
                }

                draft.Cells.Add(new DraftCell
                {
                    Sheet = name,
                    CellAddress = address,
                    MergedRange = merge,
                    OriginalValue = value,
                    CorrectedValue = value
                });
            }
        }

        if (draft.Cells.Count == 0)
        {
            throw new InvalidDataException("В книге не найдены заполненные ячейки на видимых листах.");
        }

        LegacyScheduleImporter.Parse(draft, package);
        return draft;
    }

    public static void Save(ImportDraft draft, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            var localized = LocalizeForSave(draft);
            var json = JsonSerializer.Serialize(localized, SaveJsonOptions);
            File.WriteAllText(temporary, json, new UTF8Encoding(true));
            if (File.Exists(path))
            {
                File.Replace(temporary, path, path + ".bak-" + DateTimeOffset.Now.ToString("yyyyMMddHHmmssfff"));
            }
            else
            {
                File.Move(temporary, path);
            }
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    public static ImportDraft Load(string path)
    {
        var raw = File.ReadAllText(path, Encoding.UTF8);
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        ImportDraft? draft;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("Ячейки", out _))
        {
            draft = JsonSerializer.Deserialize<ImportDraft>(raw);
        }
        else
        {
            draft = ReadLegacyDraft(root);
        }

        if (draft is null || draft.Cells is null || draft.Cells.Any(c => c.Sheet is null || c.CellAddress is null || c.OriginalValue is null || c.CorrectedValue is null))
        {
            throw new InvalidDataException("Черновик повреждён: отсутствуют обязательные данные ячеек.");
        }

        draft.Corrections ??= [];
        draft.ProposedLessons ??= [];
        draft.Issues ??= [];
        NormalizeAfterLoad(draft);
        return draft;
    }

    private static ImportDraft LocalizeForSave(ImportDraft draft) => new()
    {
        SourceFile = draft.SourceFile,
        ImportedAt = draft.ImportedAt,
        Cells = [.. draft.Cells],
        Corrections = [.. draft.Corrections],
        ProposedLessons = draft.ProposedLessons.Select(l => new DraftLesson
        {
            DraftId = l.DraftId,
            Sheet = l.Sheet,
            CellAddress = l.CellAddress,
            MergedRange = l.MergedRange,
            OriginalValue = l.OriginalValue,
            Sources = l.Sources.Select(s => new DraftCellReference
            {
                Field = ExportSourceField(s.Field),
                CellAddress = s.CellAddress,
                MergedRange = s.MergedRange,
                OriginalValue = s.OriginalValue
            }).ToList(),
            GroupName = l.GroupName,
            GroupId = l.GroupId,
            DayOfWeek = PackageLocalization.ExportDay(l.DayOfWeek),
            WeekType = PackageLocalization.ExportWeekType(l.WeekType),
            PairNumber = l.PairNumber,
            StartTime = l.StartTime,
            EndTime = l.EndTime,
            SubgroupName = l.SubgroupName,
            SubgroupId = l.SubgroupId,
            SubjectName = l.SubjectName,
            SubjectId = l.SubjectId,
            LessonTypeId = l.LessonTypeId,
            TeacherNames = l.TeacherNames,
            TeacherIds = [.. l.TeacherIds],
            RoomNames = l.RoomNames,
            RoomIds = [.. l.RoomIds],
            IsStream = PackageLocalization.ExportBool(l.IsStream),
            StreamSessionId = l.StreamSessionId,
            Confirmed = l.Confirmed,
            AddedToPackage = l.AddedToPackage
        }).ToList(),
        Issues = draft.Issues.Select(i => i with { Severity = ExportSeverity(i.Severity) }).ToList()
    };

    private static void NormalizeAfterLoad(ImportDraft draft)
    {
        foreach (var l in draft.ProposedLessons)
        {
            l.DayOfWeek = PackageLocalization.ImportDay(l.DayOfWeek.Trim(), l.DayOfWeek);
            l.WeekType = PackageLocalization.ImportWeekType(l.WeekType.Trim(), l.WeekType);
            l.IsStream = PackageLocalization.ImportBool(l.IsStream.Trim(), l.IsStream);
            l.Sources ??= [];
            l.TeacherIds ??= [];
            l.RoomIds ??= [];
            foreach (var s in l.Sources)
            {
                s.Field = ImportSourceField(s.Field);
            }
        }

        for (var i = 0; i < draft.Issues.Count; i++)
        {
            var issue = draft.Issues[i];
            draft.Issues[i] = issue with { Severity = ImportSeverity(issue.Severity) };
        }
    }

    private static ImportDraft? ReadLegacyDraft(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var draft = new ImportDraft
        {
            SourceFile = Str(root, "SourceFile"),
            ImportedAt = DateTimeOffset.TryParse(Str(root, "ImportedAt"), out var dt) ? dt : DateTimeOffset.Now
        };

        if (root.TryGetProperty("Cells", out var cellsEl) && cellsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in cellsEl.EnumerateArray())
            {
                draft.Cells.Add(new DraftCell
                {
                    Sheet = Str(c, "Sheet"),
                    CellAddress = Str(c, "CellAddress"),
                    MergedRange = Str(c, "MergedRange"),
                    OriginalValue = Str(c, "OriginalValue"),
                    CorrectedValue = Str(c, "CorrectedValue")
                });
            }
        }

        if (root.TryGetProperty("Corrections", out var corrEl) && corrEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in corrEl.EnumerateArray())
            {
                draft.Corrections.Add(new DraftCorrection
                {
                    Sheet = Str(c, "Sheet"),
                    CellAddress = Str(c, "CellAddress"),
                    PreviousValue = Str(c, "PreviousValue"),
                    CorrectedValue = Str(c, "CorrectedValue"),
                    ChangedAt = DateTimeOffset.TryParse(Str(c, "ChangedAt"), out var cd) ? cd : DateTimeOffset.Now
                });
            }
        }

        if (root.TryGetProperty("ProposedLessons", out var lessonsEl) && lessonsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var l in lessonsEl.EnumerateArray())
            {
                var lesson = new DraftLesson
                {
                    DraftId = Str(l, "DraftId"),
                    Sheet = Str(l, "Sheet"),
                    CellAddress = Str(l, "CellAddress"),
                    MergedRange = Str(l, "MergedRange"),
                    OriginalValue = Str(l, "OriginalValue"),
                    GroupName = Str(l, "GroupName"),
                    GroupId = Str(l, "GroupId"),
                    DayOfWeek = Str(l, "DayOfWeek"),
                    WeekType = Str(l, "WeekType"),
                    PairNumber = Str(l, "PairNumber"),
                    StartTime = Str(l, "StartTime"),
                    EndTime = Str(l, "EndTime"),
                    SubgroupName = Str(l, "SubgroupName"),
                    SubgroupId = Str(l, "SubgroupId"),
                    SubjectName = Str(l, "SubjectName"),
                    SubjectId = Str(l, "SubjectId"),
                    LessonTypeId = Str(l, "LessonTypeId"),
                    TeacherNames = Str(l, "TeacherNames"),
                    RoomNames = Str(l, "RoomNames"),
                    IsStream = Str(l, "IsStream"),
                    StreamSessionId = Str(l, "StreamSessionId"),
                    Confirmed = BoolProp(l, "Confirmed"),
                    AddedToPackage = BoolProp(l, "AddedToPackage")
                };

                if (l.TryGetProperty("TeacherIds", out var tids) && tids.ValueKind == JsonValueKind.Array)
                {
                    lesson.TeacherIds.AddRange(tids.EnumerateArray().Select(x => x.GetString() ?? ""));
                }

                if (l.TryGetProperty("RoomIds", out var rids) && rids.ValueKind == JsonValueKind.Array)
                {
                    lesson.RoomIds.AddRange(rids.EnumerateArray().Select(x => x.GetString() ?? ""));
                }

                if (l.TryGetProperty("Sources", out var srcs) && srcs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in srcs.EnumerateArray())
                    {
                        lesson.Sources.Add(new DraftCellReference
                        {
                            Field = Str(s, "Field"),
                            CellAddress = Str(s, "CellAddress"),
                            MergedRange = Str(s, "MergedRange"),
                            OriginalValue = Str(s, "OriginalValue")
                        });
                    }
                }

                draft.ProposedLessons.Add(lesson);
            }
        }

        if (root.TryGetProperty("Issues", out var issuesEl) && issuesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var i in issuesEl.EnumerateArray())
            {
                draft.Issues.Add(new DraftImportIssue(
                    Str(i, "DraftId"),
                    Str(i, "Severity"),
                    Str(i, "Code"),
                    Str(i, "Message"),
                    Str(i, "Sheet"),
                    Str(i, "CellAddress"),
                    Str(i, "OriginalValue")));
            }
        }

        return draft;

        static string Str(JsonElement el, string prop) =>
            el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        static bool BoolProp(JsonElement el, string prop) =>
            el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;
    }

    private static string ExportSeverity(string value) => value switch
    {
        "ERROR" => "Ошибка",
        "WARNING" => "Предупреждение",
        _ => value
    };

    private static string ImportSeverity(string value) => value.Trim().ToUpperInvariant() switch
    {
        "ОШИБКА" or "ERROR" => "ERROR",
        "ПРЕДУПРЕЖДЕНИЕ" or "WARNING" => "WARNING",
        _ => value
    };

    private static string ExportSourceField(string value) => value switch
    {
        "Group" => "Группа",
        "Day" => "День",
        "Pair" => "Пара",
        "Lesson" => "Занятие",
        "Week" => "Чётность",
        "Subject" => "Дисциплина",
        "Teacher" => "Преподаватель",
        "Room" => "Аудитория",
        "Subgroup" => "Подгруппа",
        "Stream" => "Поток",
        _ => value
    };

    private static string ImportSourceField(string value) => value.Trim() switch
    {
        "Группа" => "Group",
        "День" => "Day",
        "Пара" => "Pair",
        "Занятие" => "Lesson",
        "Чётность" => "Week",
        "Дисциплина" => "Subject",
        "Преподаватель" => "Teacher",
        "Аудитория" => "Room",
        "Подгруппа" => "Subgroup",
        "Поток" => "Stream",
        _ => value
    };

    private static bool IsSkippedSheet(string name, string state) =>
        name.Length == 0
        || state != "visible"
        || name.Contains("архив", StringComparison.OrdinalIgnoreCase)
        || name.Contains("archive", StringComparison.OrdinalIgnoreCase);

    private static bool Contains(string range, string address)
    {
        var parts = range.Split(':');
        if (parts.Length != 2)
        {
            return parts[0].Equals(address, StringComparison.OrdinalIgnoreCase);
        }

        var a = Cell(parts[0]);
        var b = Cell(parts[1]);
        var p = Cell(address);
        return p.Row >= a.Row && p.Row <= b.Row && p.Column >= a.Column && p.Column <= b.Column;
    }

    private static (int Row, int Column) Cell(string address)
    {
        var letters = new string(address.TakeWhile(char.IsLetter).ToArray());
        var digits = new string(address.SkipWhile(char.IsLetter).TakeWhile(char.IsDigit).ToArray());
        var col = 0;
        foreach (var ch in letters)
        {
            col = col * 26 + char.ToUpperInvariant(ch) - 'A' + 1;
        }

        return (int.TryParse(digits, out var row) ? row : 0, col);
    }
}
