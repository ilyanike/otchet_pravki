using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PmSchedule.Desktop.Data;

namespace PmSchedule.Desktop.Import;

internal sealed class DraftReplacement
{
    public string DraftId { get; set; } = Guid.NewGuid().ToString("D");
    public string Sheet { get; set; } = "";
    public string RowNumber { get; set; } = "";
    public string SourceDate { get; set; } = "";
    public string PairNumber { get; set; } = "";
    public string TargetPairNumber { get; set; } = "";
    public string GroupName { get; set; } = "";
    public string GroupId { get; set; } = "";
    public bool GroupInherited { get; set; }
    public bool ParityMissing { get; set; }
    public string InsteadOfText { get; set; } = "";
    public string ReplacementText { get; set; } = "";
    public string RoomText { get; set; } = "";
    public string ChangeType { get; set; } = "CHANGE";
    public string RootScheduleId { get; set; } = "";
    public string PreviousReplacementId { get; set; } = "";
    public string RevisionNumber { get; set; } = "1";
    public string SubgroupId { get; set; } = "";
    public string TargetSubjectId { get; set; } = "";
    public string TargetLessonTypeId { get; set; } = "";
    public List<string> TargetTeacherIds { get; set; } = [];
    public List<string> TargetRoomIds { get; set; } = [];
    public string TargetIsStream { get; set; } = "false";
    public string TargetStreamSessionId { get; set; } = "";
    public string Warning { get; set; } = "";
    public bool Confirmed { get; set; }
}

internal sealed record SourceLessonChoice(
    string ScheduleId,
    string PairNumber,
    string SubgroupId,
    string SubgroupName,
    string SubjectName,
    string TeachersLabel,
    string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Импорт ежедневного листа замен из Excel (.xlsx).
/// </summary>
internal static class ReplacementSheetImporter
{
    private static readonly (string AliasNorm, string[] TargetWords)[] SubjectAliases =
    [
        ("ФИЗРА", ["ФИЗ", "КУЛЬТУР"]),
        ("ФК", ["ФИЗИЧЕСК", "КУЛЬТУР"]),
        ("ИНЯЗ", ["ИНОСТРАН", "ЯЗЫК"]),
        ("ИНФ", ["ИНФОРМАТ"]),
        ("ОСНОВЫАЛГОРИТМ", ["ОСНОВ", "АЛГОРИТМ"]),
        ("КОМПСЕТИ", ["КОМПЬЮТЕР", "СЕТ"]),
        ("ТЕХОСНАСТКА", ["ТЕХНОЛОГ", "ОСНАСТК"]),
        ("ТЕХМЕХАНИКА", ["ТЕХНИЧ", "МЕХАНИК"]),
        ("ИНДПР", ["ИНДИВИДУАЛЬН", "ПРОЕКТ"]),
        ("ФИНГРАМ", ["ФИНАНС", "ГРАМОТ"]),
        ("ФИНРАМОТН", ["ФИНАНС", "ГРАМОТ"]),
        ("ОБЖ", ["БЕЗОПАСН", "ЖИЗНЕДЕЯТ"]),
        ("ОБЗР", ["ОСНОВ", "БЕЗОПАСН"])
    ];

    public static bool LooksLikeReplacementWorkbook(string path, IReadOnlyCollection<string>? selectedSheets = null)
    {
        try
        {
            return ReadXlsx(path, PackageSchema.EmptyPackage(), selectedSheets).Count > 0;
        }
        catch
        {
            return false;
        }
    }

    public static List<DraftReplacement> ReadXlsx(
        string path,
        Dictionary<string, List<Dictionary<string, string>>> package,
        IReadOnlyCollection<string>? selectedSheets = null)
    {
        using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

        var workbook = OpenXmlHelpers.LoadXml(archive, "xl/workbook.xml");
        var targets = OpenXmlHelpers.ReadWorkbookRelationships(archive);
        var shared = OpenXmlHelpers.ReadSharedStrings(archive);
        var allowedSheets = selectedSheets is { Count: > 0 }
            ? new HashSet<string>(selectedSheets, StringComparer.Ordinal)
            : null;
        var results = new List<DraftReplacement>();

        foreach (var sheet in workbook.Root!.Element(OpenXmlHelpers.MainNs + "sheets")!.Elements(OpenXmlHelpers.MainNs + "sheet"))
        {
            var name = (string?)sheet.Attribute("name") ?? "";
            var state = (string?)sheet.Attribute("state") ?? "visible";
            if (name.Length == 0 || state != "visible")
            {
                continue;
            }

            if (allowedSheets is not null && !allowedSheets.Contains(name))
            {
                continue;
            }

            if (allowedSheets is null && name.Contains("архив", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var id = (string?)sheet.Attribute(OpenXmlHelpers.RelNs + "id") ?? "";
            if (id.Length == 0 || !targets.TryGetValue(id, out var target))
            {
                continue;
            }

            var entry = OpenXmlHelpers.ResolveSheetEntryPath(target);
            if (OpenXmlHelpers.FindEntry(archive, entry) is null)
            {
                continue;
            }

            var doc = OpenXmlHelpers.LoadXml(archive, entry);
            var rows = new SortedDictionary<int, Dictionary<int, string>>();
            foreach (var r in doc.Descendants(OpenXmlHelpers.MainNs + "sheetData").Elements(OpenXmlHelpers.MainNs + "row"))
            {
                var rIdx = int.TryParse((string?)r.Attribute("r"), out var parsedRow) ? parsedRow : rows.Count + 1;
                var cells = new Dictionary<int, string>();
                foreach (var c in r.Elements(OpenXmlHelpers.MainNs + "c"))
                {
                    var addr = (string?)c.Attribute("r") ?? "A1";
                    var col = OpenXmlHelpers.ColumnIndex(addr);
                    var val = OpenXmlHelpers.ReadCellValue(c, shared);
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        cells[col] = val.Trim();
                    }
                }

                if (cells.Count > 0)
                {
                    rows[rIdx] = cells;
                }
            }

            ParseSheetRows(name, rows, package, results);
        }

        return results;
    }

    public static bool EvaluateReadiness(
        DraftReplacement item,
        Dictionary<string, List<Dictionary<string, string>>> package,
        out string blockingReason)
    {
        if (string.IsNullOrWhiteSpace(item.SourceDate)
            || !DateOnly.TryParseExact(item.SourceDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            blockingReason = "Не определена дата листа замен";
            return false;
        }

        if (item.ParityMissing)
        {
            blockingReason = "Для этой даты не определена чётность недели (настройте параметры семестра)";
            return false;
        }

        if (string.IsNullOrWhiteSpace(item.GroupId))
        {
            blockingReason = string.IsNullOrWhiteSpace(item.GroupName)
                ? "Не указана учебная группа"
                : $"Группа «{item.GroupName}» не найдена в основном расписании";
            return false;
        }

        if (string.IsNullOrWhiteSpace(item.RootScheduleId))
        {
            blockingReason = "Не выбрано исходное занятие из основного расписания";
            return false;
        }

        var sourcePairNumber = item.PairNumber;
        if (string.IsNullOrWhiteSpace(sourcePairNumber))
        {
            var sourceLesson = package["Schedule"].FirstOrDefault(x => V(x, "ScheduleId") == item.RootScheduleId);
            sourcePairNumber = sourceLesson is null ? "" : V(sourceLesson, "PairNumber");
        }
        ResolveExistingChain(item.RootScheduleId, item.SourceDate, sourcePairNumber, package, out _, out _, out var chainError);
        if (!string.IsNullOrEmpty(chainError))
        {
            blockingReason = chainError;
            return false;
        }

        if (item.ChangeType == "CANCEL")
        {
            blockingReason = "";
            return true;
        }

        if (string.IsNullOrWhiteSpace(item.TargetSubjectId))
        {
            blockingReason = "Не выбрана дисциплина замены";
            return false;
        }

        if (item.TargetTeacherIds.Count == 0)
        {
            blockingReason = "Не выбран преподаватель замены";
            return false;
        }

        if (item.TargetTeacherIds.Count > 2)
        {
            blockingReason = "На замену можно назначить максимум 2 преподавателей (подгруппы)";
            return false;
        }

        if (item.TargetIsStream == "true")
        {
            if (string.IsNullOrWhiteSpace(item.TargetStreamSessionId))
            {
                blockingReason = "Для потоковой замены не задан код потока";
                return false;
            }
        }
        else if (item.TargetRoomIds.Count == 0)
        {
            blockingReason = "Не указана аудитория замены";
            return false;
        }
        else if (item.TargetRoomIds.Count > 2)
        {
            blockingReason = "На замену можно назначить максимум 2 аудитории (подгруппы)";
            return false;
        }

        var schedRow = package["Schedule"].FirstOrDefault(x => V(x, "ScheduleId") == item.RootScheduleId);
        if (schedRow is not null)
        {
            var baseTeachers = package["ScheduleTeachers"]
                .Where(x => V(x, "ScheduleId") == item.RootScheduleId)
                .Select(x => V(x, "TeacherId"))
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            var baseRooms = package["ScheduleRooms"]
                .Where(x => V(x, "ScheduleId") == item.RootScheduleId)
                .Select(x => V(x, "RoomId"))
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToArray();
            var newTeachers = item.TargetTeacherIds.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var newRooms = item.TargetRoomIds.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var isStreamNow = V(schedRow, "IsStream") == "true";
            var newStream = item.TargetIsStream == "true";
            if (V(schedRow, "SubjectId") == item.TargetSubjectId
                && isStreamNow == newStream
                && (!newStream || V(schedRow, "StreamSessionId") == item.TargetStreamSessionId)
                && newTeachers.SequenceEqual(baseTeachers, StringComparer.Ordinal)
                && (newStream || newRooms.SequenceEqual(baseRooms, StringComparer.Ordinal)))
            {
                blockingReason = "Замена полностью повторяет исходное занятие — выберите другого преподавателя, аудиторию или дисциплину";
                return false;
            }
        }

        blockingReason = "";
        return true;
    }

    public static void RecomputeWarning(
        DraftReplacement item,
        Dictionary<string, List<Dictionary<string, string>>> package)
    {
        var notes = new List<string>();
        if (item.GroupInherited)
        {
            notes.Add("Группа взята из строки выше — проверьте");
        }

        if (item.TargetTeacherIds.Count == 2 || (item.TargetIsStream != "true" && item.TargetRoomIds.Count == 2))
        {
            notes.Add("Выбрано 2 преп./ауд. (подгруппа — проверьте)");
        }

        if (!EvaluateReadiness(item, package, out var blockingReason) && !string.IsNullOrWhiteSpace(blockingReason))
        {
            notes.Add(blockingReason);
        }

        item.Warning = string.Join("; ", notes);
    }

    public static void ResolveExistingChain(
        string rootScheduleId,
        string sourceDate,
        string pairNumber,
        Dictionary<string, List<Dictionary<string, string>>> package,
        out string previousReplacementId,
        out int nextRevision,
        out string? conflictError)
    {
        previousReplacementId = "";
        nextRevision = 1;
        conflictError = null;

        if (string.IsNullOrWhiteSpace(rootScheduleId))
        {
            return;
        }

        var chain = package["Replacements"]
            .Where(r => V(r, "RootScheduleId") == rootScheduleId)
            .OrderBy(r => int.TryParse(V(r, "RevisionNumber"), out var n) ? n : 0)
            .ToList();
        if (chain.Count == 0)
        {
            return;
        }

        var last = chain[^1];
        var lastType = V(last, "ChangeType");
        if (lastType == "CANCEL")
        {
            conflictError = "Для выбранного занятия уже оформлена отмена";
            return;
        }

        var expectedDate = lastType == "MOVE" ? V(last, "TargetDate") : V(last, "SourceDate");
        var expectedPair = lastType == "MOVE" ? V(last, "TargetPairNumber") : V(last, "SourcePairNumber");
        if (expectedDate != sourceDate || expectedPair != pairNumber)
        {
            conflictError = $"Занятие уже имеет замену на {expectedDate} ({expectedPair} пара)";
            return;
        }

        previousReplacementId = V(last, "ReplacementId");
        nextRevision = chain.Count + 1;
    }

    public static List<SourceLessonChoice> FindSourceCandidates(
        Dictionary<string, List<Dictionary<string, string>>> package,
        string dateIso,
        string groupId,
        string? pairFilter = null)
    {
        var list = new List<SourceLessonChoice>();
        if (string.IsNullOrWhiteSpace(groupId)
            || !DateOnly.TryParseExact(dateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return list;
        }

        var manifest = package["Manifest"].FirstOrDefault() ?? new Dictionary<string, string>();
        var parity = PackageValidator.GetWeekParity(date, manifest, package["WeekCalendar"]);
        if (string.IsNullOrEmpty(parity))
        {
            return list;
        }

        var dayName = PackageValidator.DayName(date);
        var subjects = package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subgroups = package["Subgroups"].ToDictionary(x => V(x, "SubgroupId"), x => V(x, "Name"), StringComparer.Ordinal);
        var teachers = package["Teachers"].ToDictionary(x => V(x, "TeacherId"), x => V(x, "DisplayName"), StringComparer.Ordinal);
        var stMap = package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => int.TryParse(V(x, "Sequence"), out var n) ? n : 0).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);

        foreach (var s in package["Schedule"])
        {
            if (V(s, "GroupId") != groupId || V(s, "DayOfWeek") != dayName)
            {
                continue;
            }

            var wk = V(s, "WeekType");
            if (wk != "BOTH" && wk != parity)
            {
                continue;
            }

            var pair = V(s, "PairNumber");
            if (!string.IsNullOrEmpty(pairFilter) && pair != pairFilter)
            {
                continue;
            }

            var sid = V(s, "ScheduleId");
            var sgId = V(s, "SubgroupId");
            var sgName = string.IsNullOrEmpty(sgId) ? "вся группа" : subgroups.GetValueOrDefault(sgId, sgId);
            var subjName = subjects.GetValueOrDefault(V(s, "SubjectId"), "");
            var tLabel = string.Join(", ", stMap.GetValueOrDefault(sid, []).Select(tid => teachers.GetValueOrDefault(tid, tid)));
            var label = $"{pair} пара — {subjName}"
                + (string.IsNullOrWhiteSpace(tLabel) ? "" : $" ({tLabel})")
                + (string.IsNullOrEmpty(sgId) ? "" : $" [{sgName}]");

            list.Add(new SourceLessonChoice(sid, pair, sgId, sgName, subjName, tLabel, label));
        }

        return list.OrderBy(x => int.TryParse(x.PairNumber, out var p) ? p : 99).ThenBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void ParseSheetRows(
        string sheetName,
        SortedDictionary<int, Dictionary<int, string>> rows,
        Dictionary<string, List<Dictionary<string, string>>> package,
        List<DraftReplacement> results)
    {
        var currentDate = "";
        var sawReplacementBanner = false;
        int colGroup = -1, colPair = -1, colInstead = -1, colReplace = -1, colRoom = -1;
        var lastGroup = "";
        var manifest = package["Manifest"].FirstOrDefault() ?? new Dictionary<string, string>();
        var hasAnchor = !string.IsNullOrWhiteSpace(V(manifest, "WeekAnchorDate"))
            && !string.IsNullOrWhiteSpace(V(manifest, "AnchorWeekType"));

        foreach (var (rowNum, cols) in rows)
        {
            foreach (var cell in cols.Values)
            {
                if (cell.Contains("изменени", StringComparison.OrdinalIgnoreCase)
                    && cell.Contains("занят", StringComparison.OrdinalIgnoreCase))
                {
                    sawReplacementBanner = true;
                }

                var dateMatch = Regex.Match(cell, @"(\d{2})\.(\d{2})\.(\d{4})");
                if (dateMatch.Success
                    && DateOnly.TryParseExact(
                        $"{dateMatch.Groups[3].Value}-{dateMatch.Groups[2].Value}-{dateMatch.Groups[1].Value}",
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var parsedDate))
                {
                    currentDate = parsedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    lastGroup = "";
                }
            }

            if (cols.Values.Any(v => v.Trim().Equals("ГРУППА", StringComparison.OrdinalIgnoreCase))
                && cols.Values.Any(v => v.Trim().Equals("ПАРА", StringComparison.OrdinalIgnoreCase)))
            {
                colGroup = cols.FirstOrDefault(x => x.Value.Trim().Equals("ГРУППА", StringComparison.OrdinalIgnoreCase)).Key;
                colPair = cols.FirstOrDefault(x => x.Value.Trim().Equals("ПАРА", StringComparison.OrdinalIgnoreCase)).Key;
                colInstead = cols.FirstOrDefault(x => x.Value.Trim().Equals("ВМЕСТО", StringComparison.OrdinalIgnoreCase)).Key;
                colReplace = cols.FirstOrDefault(x => x.Value.Trim().Equals("ЗАМЕНА", StringComparison.OrdinalIgnoreCase)).Key;
                colRoom = cols.FirstOrDefault(x =>
                    x.Value.Contains("кабинет", StringComparison.OrdinalIgnoreCase)
                    || x.Value.Contains("аудитор", StringComparison.OrdinalIgnoreCase)).Key;
                lastGroup = "";
                continue;
            }

            if (colPair < 0 && sawReplacementBanner)
            {
                var p1 = cols.GetValueOrDefault(1, "");
                if (Regex.IsMatch(p1, @"^\s*[0-5]\s*пара\b", RegexOptions.IgnoreCase))
                {
                    colGroup = 0;
                    colPair = 1;
                    colInstead = 2;
                    colReplace = 3;
                    colRoom = 4;
                }
            }

            if (colPair < 0 || colReplace < 0)
            {
                continue;
            }

            var pairRaw = cols.GetValueOrDefault(colPair, "").Trim();
            var pairMatch = Regex.Match(pairRaw, @"^\s*(?:пара\s*)?([0-5])\s*(?:пара)?\s*$", RegexOptions.IgnoreCase);
            // Номер пары может отсутствовать (внеурочное занятие или неполный лист замен).
            // Пустое значение допустимо; заполненное, но некорректное значение пропускаем.
            if (pairRaw.Length > 0 && !pairMatch.Success)
            {
                continue;
            }
            var parsedPairNumber = pairMatch.Success ? pairMatch.Groups[1].Value : "";

            var groupText = colGroup >= 0 ? cols.GetValueOrDefault(colGroup, "") : "";
            var groupInherited = false;
            if (groupText.Length > 0)
            {
                lastGroup = groupText;
            }
            else if (lastGroup.Length > 0)
            {
                groupText = lastGroup;
                groupInherited = true;
            }

            var insteadText = colInstead >= 0 ? cols.GetValueOrDefault(colInstead, "") : "";
            if (insteadText.Trim().Equals("замен нет", StringComparison.OrdinalIgnoreCase))
            {
                insteadText = "";
            }

            var replaceText = cols.GetValueOrDefault(colReplace, "");
            var roomText = colRoom >= 0 ? cols.GetValueOrDefault(colRoom, "") : "";
            if (replaceText.Trim().Equals("замен нет", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (replaceText.Length == 0 && insteadText.Length == 0)
            {
                continue;
            }

            var item = new DraftReplacement
            {
                Sheet = sheetName,
                RowNumber = rowNum.ToString(CultureInfo.InvariantCulture),
                SourceDate = currentDate,
                PairNumber = parsedPairNumber,
                TargetPairNumber = parsedPairNumber,
                GroupName = groupText,
                GroupInherited = groupInherited,
                InsteadOfText = insteadText,
                ReplacementText = replaceText,
                RoomText = roomText
            };

            var warnings = new List<string>();
            if (groupInherited)
            {
                warnings.Add("Группа взята из строки выше — проверьте");
            }

            if (string.IsNullOrEmpty(currentDate))
            {
                warnings.Add("Не определена дата листа замен");
            }

            if (string.IsNullOrWhiteSpace(item.PairNumber))
            {
                warnings.Add("Не указан номер пары — строка не блокируется; исходное занятие определяется по группе и дате");
            }

            var groupRow = package["Groups"].FirstOrDefault(x => Eq(V(x, "FullName"), groupText) || Eq(V(x, "ShortName"), groupText));
            if (groupRow is not null)
            {
                item.GroupId = V(groupRow, "GroupId");
            }
            else
            {
                warnings.Add($"Группа «{groupText}» не найдена в основном расписании");
            }

            var isCancel = replaceText.Trim().Equals("нет", StringComparison.OrdinalIgnoreCase);
            item.ChangeType = isCancel ? "CANCEL" : "CHANGE";

            if (item.GroupId.Length > 0
                && DateOnly.TryParseExact(currentDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var srcDate))
            {
                var dayName = PackageValidator.DayName(srcDate);
                var parity = PackageValidator.GetWeekParity(srcDate, manifest, package["WeekCalendar"]);
                if (string.IsNullOrEmpty(parity))
                {
                    item.ParityMissing = true;
                    warnings.Add(hasAnchor
                        ? "Неделя исключена в календаре недель"
                        : "Не настроена опорная неделя («Параметры семестра и звонков…»)");
                }
                else
                {
                    var candidates = package["Schedule"].Where(s =>
                        V(s, "GroupId") == item.GroupId
                        && V(s, "DayOfWeek") == dayName
                        && (string.IsNullOrWhiteSpace(item.PairNumber) || V(s, "PairNumber") == item.PairNumber)
                        && (V(s, "WeekType") == "BOTH" || V(s, "WeekType") == parity)).ToList();

                    if (candidates.Count == 1)
                    {
                        LinkRoot(item, candidates[0], package, warnings);
                    }
                    else if (candidates.Count > 1)
                    {
                        var scored = candidates
                            .Select(c => (Candidate: c, Score: ScoreRootCandidate(c, insteadText, package)))
                            .OrderByDescending(x => x.Score)
                            .ToList();

                        if (scored[0].Score > 0 && (scored.Count == 1 || scored[0].Score > scored[1].Score))
                        {
                            LinkRoot(item, scored[0].Candidate, package, warnings);
                        }
                        else
                        {
                            warnings.Add($"Найдено несколько занятий в этот слот ({candidates.Count}) — выберите нужное через «Исправить строку…»");
                        }
                    }
                    else
                    {
                        warnings.Add(string.IsNullOrWhiteSpace(insteadText)
                            ? "Пусто «Вместо» (используйте Мастер замен)"
                            : "Занятие не найдено в расписании на эту дату и чётность");
                    }
                }
            }

            if (!isCancel)
            {
                ParseReplacementTarget(item, replaceText, roomText, package, warnings);
            }

            item.Warning = string.Join("; ", warnings);
            results.Add(item);
        }
    }

    private static int ScoreRootCandidate(
        Dictionary<string, string> candidate,
        string insteadText,
        Dictionary<string, List<Dictionary<string, string>>> package)
    {
        if (string.IsNullOrWhiteSpace(insteadText))
        {
            return 0;
        }

        var score = 0;
        var normInstead = Norm(insteadText);

        var subj = package["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == V(candidate, "SubjectId"));
        if (subj is not null)
        {
            var resolved = ResolveSubjectFuzzy(ExtractSubjectPart(insteadText), [subj]);
            if (resolved is not null)
            {
                score += 4;
            }
            else
            {
                var fullAndShort = $"{V(subj, "ShortName")} {V(subj, "FullName")}";
                var hits = ExtractWords(fullAndShort).Count(w => w.Length >= 3 && insteadText.Contains(w, StringComparison.OrdinalIgnoreCase));
                score += hits * 2;
            }
        }

        var schedId = V(candidate, "ScheduleId");
        var teacherIds = package["ScheduleTeachers"]
            .Where(x => V(x, "ScheduleId") == schedId)
            .Select(x => V(x, "TeacherId"))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var t in package["Teachers"].Where(t => teacherIds.Contains(V(t, "TeacherId"))))
        {
            var last = V(t, "LastName");
            var display = V(t, "DisplayName");
            if (last.Length >= 3 && (insteadText.Contains(last, StringComparison.OrdinalIgnoreCase) || StemInText(last, normInstead)))
            {
                score += 6;
            }
            else if (display.Length >= 3 && insteadText.Contains(display, StringComparison.OrdinalIgnoreCase))
            {
                score += 6;
            }
        }

        var sgId = V(candidate, "SubgroupId");
        if (sgId.Length > 0)
        {
            var sg = package["Subgroups"].FirstOrDefault(x => V(x, "SubgroupId") == sgId);
            var sgName = sg is null ? "" : V(sg, "Name");
            if (sgName.Length > 0 && insteadText.Contains(sgName, StringComparison.OrdinalIgnoreCase))
            {
                score += 5;
            }
        }

        return score;
    }

    private static bool StemInText(string word, string normalizedHaystack)
    {
        var w = Norm(word);
        if (w.Length < 4)
        {
            return w.Length > 0 && normalizedHaystack.Contains(w, StringComparison.Ordinal);
        }

        var stem = w[..Math.Max(4, w.Length - 2)];
        return normalizedHaystack.Contains(stem, StringComparison.Ordinal);
    }

    private static void LinkRoot(
        DraftReplacement item,
        Dictionary<string, string> root,
        Dictionary<string, List<Dictionary<string, string>>> package,
        List<string> warnings)
    {
        var rootId = V(root, "ScheduleId");
        var chainPairNumber = string.IsNullOrWhiteSpace(item.PairNumber) ? V(root, "PairNumber") : item.PairNumber;
        ResolveExistingChain(rootId, item.SourceDate, chainPairNumber, package, out var prevId, out var revNum, out var conflictError);

        item.RootScheduleId = rootId;
        item.SubgroupId = V(root, "SubgroupId");
        item.PreviousReplacementId = prevId;
        item.RevisionNumber = revNum.ToString(CultureInfo.InvariantCulture);

        if (!string.IsNullOrEmpty(conflictError))
        {
            warnings.Add(conflictError);
        }
    }

    private static void ParseReplacementTarget(
        DraftReplacement item,
        string replaceText,
        string roomText,
        Dictionary<string, List<Dictionary<string, string>>> package,
        List<string> warnings)
    {
        var (subjPart, teacherPart) = SplitSubjectAndTeachers(replaceText, package["Teachers"]);

        var subject = ResolveSubjectFuzzy(subjPart, package["Subjects"]);
        if (subject is not null)
        {
            item.TargetSubjectId = V(subject, "SubjectId");
            item.TargetLessonTypeId = V(subject, "LessonTypeId");
            item.TargetIsStream = V(subject, "IsStream");
        }
        else
        {
            warnings.Add($"Дисциплина «{subjPart}» не найдена в справочнике");
        }

        if (teacherPart.Length > 0)
        {
            foreach (var tName in SplitTeacherList(teacherPart))
            {
                var teacher = ResolveTeacherFuzzy(tName, package["Teachers"]);
                if (teacher is not null)
                {
                    var tid = V(teacher, "TeacherId");
                    if (!item.TargetTeacherIds.Contains(tid, StringComparer.Ordinal))
                    {
                        item.TargetTeacherIds.Add(tid);
                    }
                }
                else
                {
                    warnings.Add($"Преподаватель «{tName}» не найден в справочнике");
                }
            }
        }
        else
        {
            warnings.Add("Не распознан преподаватель замены");
        }

        if (roomText.Contains("поток", StringComparison.OrdinalIgnoreCase)
            || replaceText.Contains("поток", StringComparison.OrdinalIgnoreCase))
        {
            item.TargetIsStream = "true";
            item.TargetStreamSessionId = $"STR-REP-{item.SourceDate}-{item.PairNumber}-{Norm(subjPart)}";
        }
        else if (roomText.Length > 0)
        {
            item.TargetIsStream = "false";
            foreach (var rName in roomText.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var cleanRoom = Regex.Replace(rName, @"^каб\.?\s*", "", RegexOptions.IgnoreCase).Trim();
                var room = package["Rooms"].FirstOrDefault(x =>
                    Eq(Regex.Replace(V(x, "OriginalName"), @"^каб\.?\s*", "", RegexOptions.IgnoreCase), cleanRoom)
                    || Eq(Regex.Replace(V(x, "RoomNumber"), @"^каб\.?\s*", "", RegexOptions.IgnoreCase), cleanRoom));
                if (room is not null)
                {
                    var rid = V(room, "RoomId");
                    if (!item.TargetRoomIds.Contains(rid, StringComparer.Ordinal))
                    {
                        item.TargetRoomIds.Add(rid);
                    }
                }
                else
                {
                    warnings.Add($"Аудитория «{cleanRoom}» не найдена в справочнике");
                }
            }
        }
        else
        {
            warnings.Add("Не указана аудитория замены");
        }
    }

    private static string ExtractSubjectPart(string text)
    {
        var parens = Regex.Match(text, @"^(.*?)\(([^)]+)\)\s*$");
        return parens.Success ? parens.Groups[1].Value.Trim() : text.Trim();
    }

    private static (string SubjectPart, string TeacherPart) SplitSubjectAndTeachers(
        string replaceText,
        List<Dictionary<string, string>> teachers)
    {
        var parens = Regex.Match(replaceText, @"^(.*?)\(([^)]+)\)\s*$");
        if (parens.Success)
        {
            return (parens.Groups[1].Value.Trim(), parens.Groups[2].Value.Trim());
        }

        var subjPart = replaceText.Trim();
        var tokens = subjPart.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var trailingTeachers = new List<string>();
        var cutIndex = tokens.Length;
        while (cutIndex >= 2)
        {
            var token = tokens[cutIndex - 1].Trim(',', ';');
            var matched = ResolveTeacherFuzzy(token, teachers) is not null;
            if (!matched && trailingTeachers.Count == 0 && char.IsUpper(token[0]) && !token.Contains('.'))
            {
                trailingTeachers.Insert(0, token);
                cutIndex--;
                break;
            }

            if (matched)
            {
                trailingTeachers.Insert(0, token);
                cutIndex--;
                continue;
            }

            break;
        }

        if (trailingTeachers.Count > 0 && cutIndex >= 1)
        {
            return (string.Join(' ', tokens.Take(cutIndex)), string.Join("; ", trailingTeachers));
        }

        return (subjPart, "");
    }

    internal static Dictionary<string, string>? ResolveSubjectFuzzy(
        string raw,
        List<Dictionary<string, string>> subjects)
    {
        var clean = raw.Trim();
        if (clean.Length == 0 || subjects.Count == 0)
        {
            return null;
        }

        var exact = subjects.FirstOrDefault(x =>
            Eq(V(x, "FullName"), clean)
            || Eq(V(x, "ShortName"), clean)
            || (V(x, "Code").Length > 0 && Eq(V(x, "Code"), clean)));
        if (exact is not null)
        {
            return exact;
        }

        var normInput = Norm(clean);
        foreach (var (alias, targetWords) in SubjectAliases)
        {
            if (normInput == alias || normInput.Contains(alias, StringComparison.Ordinal))
            {
                var aliased = subjects.FirstOrDefault(x =>
                {
                    var haystack = Norm($"{V(x, "FullName")} {V(x, "ShortName")}");
                    return targetWords.All(w => haystack.Contains(w, StringComparison.Ordinal));
                });
                if (aliased is not null)
                {
                    return aliased;
                }
            }
        }

        var inputWords = ExtractWords(clean).Select(Norm).Where(w => w.Length >= 2).ToArray();
        if (inputWords.Length == 0)
        {
            return null;
        }

        Dictionary<string, string>? best = null;
        var bestScore = 0;
        var tie = false;

        foreach (var subj in subjects)
        {
            var fullNorm = Norm(V(subj, "FullName"));
            var shortNorm = Norm(V(subj, "ShortName"));
            var subjWords = ExtractWords($"{V(subj, "FullName")} {V(subj, "ShortName")}")
                .Select(Norm)
                .Where(w => w.Length >= 2)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            var score = 0;
            var allMatched = true;
            foreach (var iw in inputWords)
            {
                if (subjWords.Any(sw => sw == iw))
                {
                    score += 4;
                }
                else if (subjWords.Any(sw => sw.StartsWith(iw, StringComparison.Ordinal) || iw.StartsWith(sw, StringComparison.Ordinal)))
                {
                    score += 3;
                }
                else if (iw.Length >= 4 && (fullNorm.Contains(iw[..Math.Min(5, iw.Length)], StringComparison.Ordinal)
                                            || shortNorm.Contains(iw[..Math.Min(5, iw.Length)], StringComparison.Ordinal)))
                {
                    score += 2;
                }
                else
                {
                    allMatched = false;
                }
            }

            if (!allMatched || score == 0)
            {
                continue;
            }

            if (score > bestScore)
            {
                best = subj;
                bestScore = score;
                tie = false;
            }
            else if (score == bestScore)
            {
                tie = true;
            }
        }

        return tie ? null : best;
    }

    private static Dictionary<string, string>? ResolveTeacherFuzzy(
        string raw,
        List<Dictionary<string, string>> teachers)
    {
        var clean = raw.Trim();
        if (clean.Length == 0)
        {
            return null;
        }

        var exact = teachers.FirstOrDefault(x =>
            Eq(V(x, "DisplayName"), clean)
            || Eq(V(x, "LastName"), clean));
        if (exact is not null)
        {
            return exact;
        }

        var firstWord = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? clean;
        return teachers.FirstOrDefault(x => Eq(V(x, "LastName"), firstWord) || Eq(V(x, "DisplayName"), firstWord));
    }

    private static string[] ExtractWords(string value) =>
        Regex.Split(value, @"[\s\.\-,;:()""'«»/]+", RegexOptions.CultureInvariant)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToArray();

    private static string[] SplitTeacherList(string text)
    {
        if (text.Contains(';') || text.Contains(','))
        {
            return text.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > 1 && parts.All(p => !Regex.IsMatch(p, @"^[А-ЯЁA-Z]\.(?:[А-ЯЁA-Z]\.)?$", RegexOptions.CultureInvariant)))
        {
            return parts;
        }

        return [text.Trim()];
    }

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();

    private static string Norm(string value) =>
        new(value.Trim().ToUpperInvariant().Replace('Ё', 'Е').Where(char.IsLetterOrDigit).ToArray());

    private static bool Eq(string a, string b) => Norm(a) == Norm(b);
}
