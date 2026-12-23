using System.Globalization;
using System.Text.RegularExpressions;
using PmSchedule.Desktop.Data;

namespace PmSchedule.Desktop.Import;

internal static class LegacyScheduleImporter
{
    private sealed record CellValue(
        int Row,
        int Col,
        string Address,
        string Value,
        string Merge,
        int MergeRow = 0,
        int MergeCol = 0,
        bool IsMergedContext = false);

    private sealed record GroupColumn(int Col, string Name, string GroupId, string HeaderWeek, string HeaderSubgroup, CellValue Header);

    private static readonly string[] DayNames = ["MONDAY", "TUESDAY", "WEDNESDAY", "THURSDAY", "FRIDAY", "SATURDAY"];
    private static readonly HashSet<string> SubjectAcronyms = new(StringComparer.OrdinalIgnoreCase)
    {
        "МДК", "ЭВМ", "ПОПД", "ОПТО", "БЖ", "МСС", "МТП", "САПР", "ЧПУ", "ДОУ", "ОБЗР", "УП", "ПП", "ААС", "ЭИОС", "БГТУ", "ОБЖ", "ОПД", "ЭОП"
    };

    public static void Parse(ImportDraft draft, Dictionary<string, List<Dictionary<string, string>>> package)
    {
        draft.ProposedLessons.Clear();
        draft.Issues.Clear();
        foreach (var sheet in draft.Cells.GroupBy(x => x.Sheet, StringComparer.Ordinal))
        {
            var cells = sheet.Select(c =>
            {
                var (row, col) = Address(c.CellAddress);
                var mergeRow = 0;
                var mergeCol = 0;
                if (c.MergedRange.Length > 0)
                    (mergeRow, mergeCol, _, _) = Range(c.MergedRange);
                return new CellValue(row, col, c.CellAddress, c.CorrectedValue, c.MergedRange, mergeRow, mergeCol);
            }).Where(x => x.Row > 0 && x.Col >= 0).ToArray();
            if (cells.Length == 0) continue;
            var matrix = new SheetMatrix(sheet.Key, cells);
            if (TryParseRecordTable(draft, package, matrix)) continue;
            if (!TryParseGroupColumns(draft, package, matrix))
                draft.Issues.Add(new("", "ERROR", "LAYOUT_UNKNOWN", "Не найдена распознаваемая таблица: ожидаются заголовки колонок (день, пара, группа, дисциплина) либо строка групповых заголовков с колонками дня и пары.", sheet.Key, cells.OrderBy(x => x.Row).ThenBy(x => x.Col).First().Address, ""));
        }
        if (draft.ProposedLessons.Count == 0 && draft.Issues.Count == 0)
            draft.Issues.Add(new("", "ERROR", "NO_LESSONS", "На видимых листах не обнаружены заполненные ячейки занятий.", "", "", ""));
        Validate(draft, package);
    }

    public static int EnsureDefaultBellSchedule(Dictionary<string, List<Dictionary<string, string>>> package)
    {
        var added = 0;
        foreach (var day in DayNames)
        {
            for (var pair = 0; pair <= 5; pair++)
            {
                var pairText = pair.ToString(CultureInfo.InvariantCulture);
                if (package["BellSchedule"].Any(x => V(x, "DayOfWeek") == day && V(x, "PairNumber") == pairText))
                    continue;
                var (start, end) = DefaultBellTimes(day, pair);
                package["BellSchedule"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["DayOfWeek"] = day,
                    ["PairNumber"] = pairText,
                    ["StartTime"] = start,
                    ["EndTime"] = end
                });
                added++;
            }
        }
        return added;
    }

    public static (int Groups, int Bells, int Teachers, int Subjects, int Rooms) AutoPopulateMissingDictionaries(
        ImportDraft draft, Dictionary<string, List<Dictionary<string, string>>> package)
    {
        int addedGroups = 0, addedBells = 0, addedTeachers = 0, addedSubjects = 0, addedRooms = 0;
        var defaultLessonTypeId = package["LessonTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Другое", StringComparison.OrdinalIgnoreCase))?["LessonTypeId"]
                                  ?? package["LessonTypes"].FirstOrDefault()?["LessonTypeId"] ?? "";
        var lectureTypeId = package["LessonTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Лекция", StringComparison.OrdinalIgnoreCase))?["LessonTypeId"]
                            ?? defaultLessonTypeId;
        var defaultRoomTypeId = package["RoomTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Обычная учебная аудитория", StringComparison.OrdinalIgnoreCase))?["RoomTypeId"]
                                ?? package["RoomTypes"].FirstOrDefault()?["RoomTypeId"] ?? "";
        var gymRoomTypeId = package["RoomTypes"].FirstOrDefault(x => string.Equals(V(x, "Name"), "Спортивный зал", StringComparison.OrdinalIgnoreCase))?["RoomTypeId"]
                            ?? defaultRoomTypeId;

        foreach (var lesson in draft.ProposedLessons)
        {
            if (!string.IsNullOrWhiteSpace(lesson.GroupName) && ResolveGroup(package, lesson.GroupName) is null)
            {
                var cleanGroup = CleanGroupName(lesson.GroupName);
                var course = InferCourse(cleanGroup);
                package["Groups"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["GroupId"] = Guid.NewGuid().ToString("D"),
                    ["FullName"] = cleanGroup,
                    ["ShortName"] = cleanGroup,
                    ["Course"] = course.ToString(CultureInfo.InvariantCulture),
                    ["Specialty"] = InferSpecialty(cleanGroup),
                    ["StudyForm"] = "FULL_TIME",
                    ["IsActive"] = "true"
                });
                addedGroups++;
            }

            if (DayNames.Contains(lesson.DayOfWeek) && int.TryParse(lesson.PairNumber, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pair) && pair is >= 0 and <= 5)
            {
                var exists = package["BellSchedule"].Any(x => V(x, "DayOfWeek") == lesson.DayOfWeek && V(x, "PairNumber") == lesson.PairNumber);
                if (!exists)
                {
                    var (start, end) = ResolveFullPairTimes(lesson.DayOfWeek, pair, lesson.StartTime, lesson.EndTime);
                    package["BellSchedule"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["DayOfWeek"] = lesson.DayOfWeek,
                        ["PairNumber"] = lesson.PairNumber,
                        ["StartTime"] = start,
                        ["EndTime"] = end
                    });
                    addedBells++;
                }
            }

            foreach (var teacherName in SplitList(lesson.TeacherNames))
            {
                if (teacherName.Length == 0 || ResolveTeacher(package, teacherName) is not null) continue;
                var parts = teacherName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var last = parts.Length > 0 ? parts[0] : teacherName;
                var first = parts.Length > 1 ? parts[1] : "—";
                var middle = parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : "";
                package["Teachers"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["TeacherId"] = Guid.NewGuid().ToString("D"),
                    ["LastName"] = last,
                    ["FirstName"] = first,
                    ["MiddleName"] = middle,
                    ["DisplayName"] = teacherName.Trim(),
                    ["IsActive"] = "true",
                    ["Notes"] = ""
                });
                addedTeachers++;
            }

            foreach (var roomName in SplitList(lesson.RoomNames))
            {
                var cleanRoom = CleanRoomLabel(roomName);
                if (cleanRoom.Length == 0 || ResolveRoom(package, cleanRoom) is not null) continue;
                var isGym = cleanRoom.Equals("спз", StringComparison.OrdinalIgnoreCase);
                var building = isGym || cleanRoom.EndsWith("н", StringComparison.OrdinalIgnoreCase)
                    ? "Новый корпус"
                    : (Regex.IsMatch(cleanRoom, @"^\d+[а-яёa-z]*$", RegexOptions.IgnoreCase) ? "Старый корпус" : "");
                var typeId = isGym ? gymRoomTypeId : defaultRoomTypeId;
                package["Rooms"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["RoomId"] = Guid.NewGuid().ToString("D"),
                    ["OriginalName"] = cleanRoom,
                    ["RoomNumber"] = cleanRoom,
                    ["Building"] = building,
                    ["RoomTypeId"] = typeId,
                    ["Description"] = "",
                    ["Capacity"] = "",
                    ["IsActive"] = "true"
                });
                addedRooms++;
            }

            if (!string.IsNullOrWhiteSpace(lesson.SubjectName))
            {
                var isStream = lesson.IsStream == "true";
                if (ResolveSubject(package, lesson.SubjectName, lesson.IsStream) is null)
                {
                    var baseName = lesson.SubjectName.Trim();
                    var display = isStream && !baseName.Contains("поток", StringComparison.OrdinalIgnoreCase)
                        ? $"{baseName} (поток)"
                        : baseName;
                    var shortName = AbbreviateSubjectName(baseName, isStream);
                    package["Subjects"].Add(new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["SubjectId"] = Guid.NewGuid().ToString("D"),
                        ["FullName"] = display,
                        ["ShortName"] = shortName,
                        ["Code"] = "",
                        ["LessonTypeId"] = isStream ? lectureTypeId : defaultLessonTypeId,
                        ["IsStream"] = isStream ? "true" : "false",
                        ["Notes"] = ""
                    });
                    addedSubjects++;
                }
            }
        }

        Parse(draft, package);
        return (addedGroups, addedBells, addedTeachers, addedSubjects, addedRooms);
    }

    public static int AutoConfirmValidLessons(ImportDraft draft, Dictionary<string, List<Dictionary<string, string>>> package)
    {
        Validate(draft, package);
        var errorIds = draft.Issues
            .Where(x => x.Severity == "ERROR" && !string.IsNullOrWhiteSpace(x.DraftId))
            .Select(x => x.DraftId)
            .ToHashSet(StringComparer.Ordinal);
        var confirmedCount = 0;
        foreach (var row in draft.ProposedLessons)
        {
            if (row.AddedToPackage || errorIds.Contains(row.DraftId)) continue;
            if (!row.Confirmed)
            {
                row.Confirmed = true;
                confirmedCount++;
            }
        }
        Validate(draft, package);
        return confirmedCount;
    }

    private static (string Start, string End) ResolveFullPairTimes(string day, int pair, string parsedStart, string parsedEnd)
    {
        if (string.IsNullOrWhiteSpace(parsedStart) || string.IsNullOrWhiteSpace(parsedEnd))
            return DefaultBellTimes(day, pair);
        if (pair is >= 1 and <= 4 &&
            TimeOnly.TryParseExact(parsedStart, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var s) &&
            TimeOnly.TryParseExact(parsedEnd, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var e) &&
            (e - s).TotalMinutes < 70)
        {
            return DefaultBellTimes(day, pair);
        }
        return (parsedStart, parsedEnd);
    }

    private static string CleanGroupName(string raw) => Regex.Replace(raw.Trim(), @"\s*([-–])\s*", "$1");

    private static int InferCourse(string groupName)
    {
        var m = Regex.Match(groupName, @"^(\d{2})[-–]");
        if (m.Success && int.TryParse(m.Groups[1].Value, out var year))
        {
            var course = Math.Clamp(27 - year, 1, 5);
            return course;
        }
        return 1;
    }

    private static string InferSpecialty(string groupName)
    {
        var upper = groupName.ToUpperInvariant();
        if (upper.Contains("РУПО", StringComparison.Ordinal))
            return "09.02.11 Разработка и управление программным обеспечением";
        if (upper.Contains("ИСП", StringComparison.Ordinal))
            return "09.02.07 Информационные системы и программирование";
        if (upper.Contains("ОСАТПП", StringComparison.Ordinal))
            return "15.02.14 Оснащение средствами автоматизации технологических процессов и производств";
        if (upper.Contains("МТОЭРПО", StringComparison.Ordinal) || upper.Contains("МТОРПО", StringComparison.Ordinal))
            return "15.02.17 Монтаж, техническое обслуживание, эксплуатация и ремонт промышленного оборудования";
        if (upper.Contains("ЭБУ", StringComparison.Ordinal))
            return "38.02.01 Экономика и бухгалтерский учет";
        if (Regex.IsMatch(upper, @"(?:^|[-–])ТМ(?:$|[-–0-9])", RegexOptions.CultureInvariant))
            return upper.StartsWith("23-", StringComparison.Ordinal) || upper.StartsWith("23–", StringComparison.Ordinal)
                ? "15.02.08 Технология машиностроения"
                : "15.02.16 Технология машиностроения";
        return "";
    }

    internal static string AbbreviateSubjectName(string rawName, bool isStream = false)
    {
        var work = Regex.Replace(rawName.Trim(), @"\s*\(поток\)\s*", "", RegexOptions.IgnoreCase).Trim();
        work = Regex.Replace(work, @"\s+", " ");
        if (work.Length == 0) return "";

        var extraMatch = Regex.Match(work, @"^внеурочное\s+занятие\s*[«""]\s*([^»""]+?)\s*[»""]$", RegexOptions.IgnoreCase);
        if (extraMatch.Success)
        {
            work = extraMatch.Groups[1].Value.Trim();
        }
        else if (work.Equals("физическая культура", StringComparison.OrdinalIgnoreCase))
        {
            work = "Физкультура";
        }
        else if (work.Contains("безопасности и защиты Родины", StringComparison.OrdinalIgnoreCase))
        {
            work = "ОБЗР";
        }
        else if (work.Contains("безопасность жизнедеятельности", StringComparison.OrdinalIgnoreCase))
        {
            work = "БЖД";
        }
        else if (work.Equals("иностранный язык в профессиональной деятельности", StringComparison.OrdinalIgnoreCase))
        {
            work = "Иностр. язык (проф.)";
        }
        else if (work.Equals("иностранный язык", StringComparison.OrdinalIgnoreCase))
        {
            work = "Иностр. язык";
        }
        else if (work.Length > 24)
        {
            (string Pattern, string Replacement)[] replacements =
            [
                (@"\bпрограммирование\b", "прогр."),
                (@"\bразработка\b", "разраб."),
                (@"\bпроектирование\b", "проект."),
                (@"\bэксплуатация\b", "экспл."),
                (@"\bтехническое\s+обслуживание\b", "ТО"),
                (@"\bинформационные\b", "инф."),
                (@"\bинформационная\b", "инф."),
                (@"\bпрограммного\s+обеспечения\b", "ПО"),
                (@"\bпрограммных\b", "прогр."),
                (@"\bпрофессиональной\s+деятельности\b", "проф. деят."),
                (@"\bоборудования\b", "обор."),
                (@"\bтехнологических\b", "технол."),
                (@"\bтехнология\b", "технол."),
                (@"\bавтоматизированных\b", "автом."),
                (@"\bэкономика\b", "экон."),
                (@"\bбухгалтерский\s+учёт\b", "бухучёт"),
                (@"\bбухгалтерский\s+учет\b", "бухучёт"),
                (@"\bбезопасность\b", "безоп."),
                (@"\bуправление\b", "упр."),
                (@"\bпроизводства\b", "произв."),
                (@"\bорганизация\b", "орг."),
                (@"\bосновы\b", "осн."),
                (@"\bсистемы\b", "сист."),
                (@"\bбазы\s+данных\b", "БД")
            ];
            foreach (var (pattern, replacement) in replacements)
                work = Regex.Replace(work, pattern, replacement, RegexOptions.IgnoreCase);
        }

        if (work.Length > 28)
            work = work[..27].TrimEnd() + "…";

        if (isStream && !work.Contains("поток", StringComparison.OrdinalIgnoreCase))
            work += " (поток)";

        return work;
    }

    private static (string Start, string End) DefaultBellTimes(string day, int pair) => pair switch
    {
        0 => day == "MONDAY" ? ("08:15", "09:00") : ("07:30", "09:00"),
        1 => ("09:00", "10:35"),
        2 => ("10:50", "12:25"),
        3 => ("12:45", "14:20"),
        4 => ("14:30", "16:05"),
        5 => ("16:10", "16:55"),
        _ => ("09:00", "10:35")
    };

    public static void Validate(ImportDraft draft, Dictionary<string, List<Dictionary<string, string>>> package)
    {
        draft.Issues.RemoveAll(x =>
            x.Code.StartsWith("ROW_", StringComparison.Ordinal) ||
            x.Code.StartsWith("REF_", StringComparison.Ordinal) ||
            x.Code.StartsWith("SLOT_", StringComparison.Ordinal) ||
            x.Code.StartsWith("CONFLICT_", StringComparison.Ordinal));
        var index = package.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        var groupNames = index["Groups"].Where(x => V(x, "GroupId").Length > 0).GroupBy(x => V(x, "GroupId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "ShortName").Length > 0 ? V(g.First(), "ShortName") : V(g.First(), "FullName"), StringComparer.Ordinal);
        var subjectNames = index["Subjects"].Where(x => V(x, "SubjectId").Length > 0).GroupBy(x => V(x, "SubjectId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "ShortName").Length > 0 ? V(g.First(), "ShortName") : V(g.First(), "FullName"), StringComparer.Ordinal);
        var teacherNames = index["Teachers"].Where(x => V(x, "TeacherId").Length > 0).GroupBy(x => V(x, "TeacherId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "DisplayName"), StringComparer.Ordinal);
        var roomNames = index["Rooms"].Where(x => V(x, "RoomId").Length > 0).GroupBy(x => V(x, "RoomId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => V(g.First(), "OriginalName"), StringComparer.Ordinal);

        string DayRu(string d) => d switch { "MONDAY" => "Пн", "TUESDAY" => "Вт", "WEDNESDAY" => "Ср", "THURSDAY" => "Чт", "FRIDAY" => "Пт", "SATURDAY" => "Сб", _ => d };
        string WeekRu(string w) => w switch { "NUMERATOR" => "числитель", "DENOMINATOR" => "знаменатель", "BOTH" => "обе недели", _ => w };
        string DraftGroup(DraftLesson r) => r.GroupId.Length > 0 && groupNames.TryGetValue(r.GroupId, out var gn) ? gn : (r.GroupName.Length > 0 ? r.GroupName : "группа");
        string DraftSubject(DraftLesson r) => r.SubjectId.Length > 0 && subjectNames.TryGetValue(r.SubjectId, out var sn) ? sn : r.SubjectName;
        static bool WeeksOverlap(string a, string b) => a == "BOTH" || b == "BOTH" || a == b;

        foreach (var row in draft.ProposedLessons)
        {
            void Issue(string code, string message) => draft.Issues.Add(new(row.DraftId, "ERROR", code, message, row.Sheet, row.CellAddress, row.OriginalValue));
            var group = index["Groups"].FirstOrDefault(x => V(x, "GroupId") == row.GroupId);
            var subject = index["Subjects"].FirstOrDefault(x => V(x, "SubjectId") == row.SubjectId);
            if (group is null) Issue("REF_GROUP", $"Группа «{row.GroupName}» не сопоставлена со справочником.");
            if (!DayNames.Contains(row.DayOfWeek)) Issue("ROW_DAY", "Не определён день недели.");
            if (row.WeekType is not ("NUMERATOR" or "DENOMINATOR" or "BOTH")) Issue("ROW_WEEK", "Не определена чётность; выберите числитель, знаменатель или обе недели.");
            if (!int.TryParse(row.PairNumber, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pair) || pair is < 0 or > 5) Issue("ROW_PAIR", "Номер пары должен быть от 0 до 5.");
            if (subject is null) Issue("REF_SUBJECT", $"Дисциплина «{row.SubjectName}» не сопоставлена со справочником.");
            if (subject is not null && string.IsNullOrWhiteSpace(row.LessonTypeId)) row.LessonTypeId = V(subject, "LessonTypeId");
            if (subject is not null && !string.IsNullOrWhiteSpace(row.LessonTypeId) && !index["LessonTypes"].Any(x => V(x, "LessonTypeId") == row.LessonTypeId)) Issue("REF_LESSON_TYPE", "Тип занятия не найден в справочнике.");
            if (group is not null && !string.IsNullOrWhiteSpace(row.SubgroupId) && !index["Subgroups"].Any(x => V(x, "SubgroupId") == row.SubgroupId && V(x, "GroupId") == row.GroupId)) Issue("REF_SUBGROUP", "Подгруппа не принадлежит выбранной группе.");
            if (row.TeacherIds.Count == 0) Issue("REF_TEACHER", "Не указан преподаватель");
            if (row.TeacherIds.Count > 2) Issue("REF_TEACHER", "Максимум 2 преподавателя (занятие на подгруппы)");
            foreach (var id in row.TeacherIds.Distinct(StringComparer.Ordinal))
                if (!index["Teachers"].Any(x => V(x, "TeacherId") == id)) Issue("REF_TEACHER", $"Преподаватель {id} не найден");
            if (row.IsStream == "true")
            {
                if (subject is not null && V(subject, "IsStream") != "true") Issue("ROW_STREAM_SUBJECT", "Дисциплина не отмечена как потоковая.");
                if (string.IsNullOrWhiteSpace(row.StreamSessionId)) Issue("ROW_STREAM_ID", "Для потокового занятия задайте код потока.");
                if (row.RoomIds.Count > 0) Issue("ROW_STREAM_ROOM", "Потоковому занятию нельзя назначать физическую аудиторию.");
            }
            else if (row.IsStream == "false")
            {
                if (row.RoomIds.Count == 0) Issue("REF_ROOM", "Нет аудитории");
                if (row.RoomIds.Count > 2) Issue("REF_ROOM", "Максимум 2 аудитории (занятие на подгруппы)");
                if (row.RoomIds.Any(id => !index["Rooms"].Any(x => V(x, "RoomId") == id))) Issue("REF_ROOM", "Аудитории не найдены в справочнике");
                if (row.StreamSessionId.Length > 0) Issue("ROW_STREAM_ID", "Для обычного занятия код потока должен быть пуст.");
            }
            else Issue("ROW_STREAM", "Не определён тип занятия: потоковое или обычное.");
            if (row.TeacherIds.Count == 2 || (row.IsStream == "false" && row.RoomIds.Count == 2))
                draft.Issues.Add(new(row.DraftId, "WARNING", "ROW_SUBGROUP_RES", "Выбрано 2 преподавателя или 2 аудитории (занятие на подгруппу — проверьте корректность).", row.Sheet, row.CellAddress, row.OriginalValue));
            if (DayNames.Contains(row.DayOfWeek) && int.TryParse(row.PairNumber, out pair) && pair is >= 0 and <= 5)
            {
                var day = row.DayOfWeek;
                var bell = index["BellSchedule"].FirstOrDefault(x => V(x, "DayOfWeek") == day && V(x, "PairNumber") == row.PairNumber);
                if (bell is null) Issue("SLOT_BELL", $"В расписании звонков нет {row.PairNumber} пары ({DayRu(day)}).");
                else { row.StartTime = V(bell, "StartTime"); row.EndTime = V(bell, "EndTime"); }
            }
            if (!row.Confirmed) draft.Issues.Add(new(row.DraftId, "WARNING", "ROW_CONFIRM", "Проверьте поля и подтвердите строку перед переносом в расписание.", row.Sheet, row.CellAddress, row.OriginalValue));
        }

        // Проверка конфликтов между строками черновика (до нажатия «4. Перенести в расписание»)
        var pending = draft.ProposedLessons
            .Where(r => !r.AddedToPackage && DayNames.Contains(r.DayOfWeek) && r.WeekType is ("NUMERATOR" or "DENOMINATOR" or "BOTH") && int.TryParse(r.PairNumber, out var p) && p is >= 0 and <= 5)
            .ToArray();

        for (var i = 0; i < pending.Length; i++)
        {
            var a = pending[i];
            var aTeachersSorted = a.TeacherIds.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var aStream = a.IsStream == "true";
            for (var j = i + 1; j < pending.Length; j++)
            {
                var b = pending[j];
                if (a.DayOfWeek != b.DayOfWeek || a.PairNumber != b.PairNumber || !WeeksOverlap(a.WeekType, b.WeekType)) continue;
                var slotText = $"{DayRu(a.DayOfWeek)}, {a.PairNumber} пара ({WeekRu(a.WeekType)})";

                if (a.GroupId.Length > 0 && a.GroupId == b.GroupId && (a.SubgroupId.Length == 0 || b.SubgroupId.Length == 0 || a.SubgroupId == b.SubgroupId))
                {
                    var bRef = $"{DraftGroup(b)} ({b.CellAddress})";
                    var aRef = $"{DraftGroup(a)} ({a.CellAddress})";
                    draft.Issues.Add(new(a.DraftId, "ERROR", "CONFLICT_GROUP", $"Конфликт группы {DraftGroup(a)} ({slotText}) с ячейкой {b.CellAddress}.", a.Sheet, a.CellAddress, a.OriginalValue));
                    draft.Issues.Add(new(b.DraftId, "ERROR", "CONFLICT_GROUP", $"Конфликт группы {DraftGroup(b)} ({slotText}) с ячейкой {a.CellAddress}.", b.Sheet, b.CellAddress, b.OriginalValue));
                }

                var bStream = b.IsStream == "true";
                var bTeachersSorted = b.TeacherIds.OrderBy(x => x, StringComparer.Ordinal).ToArray();
                var sameStream = aStream && bStream && a.StreamSessionId.Length > 0 && a.StreamSessionId == b.StreamSessionId && a.SubjectId == b.SubjectId && aTeachersSorted.SequenceEqual(bTeachersSorted, StringComparer.Ordinal) && a.StartTime == b.StartTime && a.EndTime == b.EndTime;

                if (!sameStream)
                {
                    var sharedT = a.TeacherIds.Intersect(b.TeacherIds, StringComparer.Ordinal).Select(id => teacherNames.GetValueOrDefault(id, id)).ToArray();
                    if (sharedT.Length > 0)
                    {
                        var tList = string.Join(", ", sharedT);
                        draft.Issues.Add(new(a.DraftId, "ERROR", "CONFLICT_TEACHER", $"Конфликт преп. {tList} ({slotText}) с {DraftGroup(b)}.", a.Sheet, a.CellAddress, a.OriginalValue));
                        draft.Issues.Add(new(b.DraftId, "ERROR", "CONFLICT_TEACHER", $"Конфликт преп. {tList} ({slotText}) с {DraftGroup(a)}.", b.Sheet, b.CellAddress, b.OriginalValue));
                    }
                }

                if (!aStream && !bStream)
                {
                    var sharedR = a.RoomIds.Intersect(b.RoomIds, StringComparer.Ordinal).Select(id => roomNames.GetValueOrDefault(id, id)).ToArray();
                    if (sharedR.Length > 0)
                    {
                        var rList = string.Join(", ", sharedR);
                        draft.Issues.Add(new(a.DraftId, "ERROR", "CONFLICT_ROOM", $"Конфликт ауд. {rList} ({slotText}) с {DraftGroup(b)}.", a.Sheet, a.CellAddress, a.OriginalValue));
                        draft.Issues.Add(new(b.DraftId, "ERROR", "CONFLICT_ROOM", $"Конфликт ауд. {rList} ({slotText}) с {DraftGroup(a)}.", b.Sheet, b.CellAddress, b.OriginalValue));
                    }
                }
            }
        }

        // Проверка конфликтов с уже перенесёнными занятиями в Schedule
        if (index["Schedule"].Count > 0)
        {
            var stMap = index["ScheduleTeachers"].GroupBy(x => V(x, "ScheduleId")).ToDictionary(g => g.Key, g => g.Select(x => V(x, "TeacherId")).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
            var srMap = index["ScheduleRooms"].GroupBy(x => V(x, "ScheduleId")).ToDictionary(g => g.Key, g => g.Select(x => V(x, "RoomId")).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
            foreach (var a in pending)
            {
                var aStream = a.IsStream == "true";
                var aTeachersSorted = a.TeacherIds.OrderBy(x => x, StringComparer.Ordinal).ToArray();
                foreach (var s in index["Schedule"])
                {
                    if (V(s, "DayOfWeek") != a.DayOfWeek || V(s, "PairNumber") != a.PairNumber || !WeeksOverlap(a.WeekType, V(s, "WeekType"))) continue;
                    var sid = V(s, "ScheduleId");
                    var sGroup = groupNames.GetValueOrDefault(V(s, "GroupId"), V(s, "GroupId"));
                    var sSubj = subjectNames.GetValueOrDefault(V(s, "SubjectId"), V(s, "SubjectId"));
                    var slotText = $"{DayRu(a.DayOfWeek)}, {a.PairNumber} пара";

                    if (a.GroupId.Length > 0 && a.GroupId == V(s, "GroupId") && (a.SubgroupId.Length == 0 || V(s, "SubgroupId").Length == 0 || a.SubgroupId == V(s, "SubgroupId")))
                        draft.Issues.Add(new(a.DraftId, "ERROR", "CONFLICT_GROUP", $"Группа {DraftGroup(a)} ({slotText}) уже занята в основном расписании («{sSubj}»).", a.Sheet, a.CellAddress, a.OriginalValue));

                    var sStream = V(s, "IsStream") == "true";
                    var sTeachers = stMap.GetValueOrDefault(sid, []);
                    var sameStream = aStream && sStream && a.StreamSessionId.Length > 0 && a.StreamSessionId == V(s, "StreamSessionId") && a.SubjectId == V(s, "SubjectId") && aTeachersSorted.SequenceEqual(sTeachers, StringComparer.Ordinal) && a.StartTime == V(s, "StartTime") && a.EndTime == V(s, "EndTime");

                    if (!sameStream)
                    {
                        var sharedT = a.TeacherIds.Intersect(sTeachers, StringComparer.Ordinal).Select(id => teacherNames.GetValueOrDefault(id, id)).ToArray();
                        if (sharedT.Length > 0)
                            draft.Issues.Add(new(a.DraftId, "ERROR", "CONFLICT_TEACHER", $"Преподаватель {string.Join(", ", sharedT)} ({slotText}) уже занят в основном расписании у {sGroup} («{sSubj}»).", a.Sheet, a.CellAddress, a.OriginalValue));
                    }
                    if (!aStream && !sStream)
                    {
                        var sharedR = a.RoomIds.Intersect(srMap.GetValueOrDefault(sid, []), StringComparer.Ordinal).Select(id => roomNames.GetValueOrDefault(id, id)).ToArray();
                        if (sharedR.Length > 0)
                            draft.Issues.Add(new(a.DraftId, "ERROR", "CONFLICT_ROOM", $"Аудитория {string.Join(", ", sharedR)} ({slotText}) уже занята в основном расписании у {sGroup} («{sSubj}»).", a.Sheet, a.CellAddress, a.OriginalValue));
                    }
                }
            }
        }
    }

    private static bool TryParseRecordTable(ImportDraft draft, Dictionary<string, List<Dictionary<string, string>>> package, SheetMatrix sheet)
    {
        var aliases = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["Day"] = ["DAY", "WEEKDAY", "ДЕНЬ", "ДЕНЬНЕДЕЛИ"], ["Pair"] = ["PAIR", "PAIRNUMBER", "ПАРА", "НОМЕРПАРЫ"],
            ["Group"] = ["GROUP", "GROUPNAME", "ГРУППА", "УЧЕБНАЯГРУППА"], ["Subject"] = ["SUBJECT", "DISCIPLINE", "ДИСЦИПЛИНА", "ПРЕДМЕТ"],
            ["Week"] = ["WEEK", "WEEKTYPE", "НЕДЕЛЯ", "ЧЁТНОСТЬ", "ЧЕТНОСТЬ"], ["Teacher"] = ["TEACHER", "TEACHERS", "ПРЕПОДАВАТЕЛЬ", "ПРЕПОДАВАТЕЛИ"],
            ["Room"] = ["ROOM", "ROOMS", "АУДИТОРИЯ", "АУДИТОРИИ", "КАБИНЕТ"], ["Subgroup"] = ["SUBGROUP", "ПОДГРУППА"], ["Stream"] = ["STREAM", "ПОТОК"]
        };
        var headerRow = -1;
        Dictionary<string, int>? map = null;
        foreach (var cells in sheet.Rows())
        {
            var candidate = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var cell in cells)
            {
                var name = Norm(cell.Value);
                var match = aliases.FirstOrDefault(a => a.Value.Contains(name, StringComparer.Ordinal));
                if (match.Key is not null) candidate[match.Key] = cell.Col;
            }
            if (candidate.ContainsKey("Day") && candidate.ContainsKey("Pair") && candidate.ContainsKey("Group") && candidate.ContainsKey("Subject"))
            { headerRow = cells.First().Row; map = candidate; break; }
        }
        if (map is null || headerRow < 0) return false;
        foreach (var rowNumber in sheet.RowNumbers().Where(r => r > headerRow))
        {
            string Get(string key) => map.TryGetValue(key, out var col) ? sheet.Get(rowNumber, col).Value.Trim() : "";
            var subject = Get("Subject");
            if (subject.Length == 0) continue;
            var refs = map.Select(kv => new { kv.Key, Cell = sheet.Get(rowNumber, kv.Value) }).Where(x => x.Cell.Value.Length > 0)
                .Select(x => new DraftCellReference { Field = x.Key, CellAddress = x.Cell.Address, MergedRange = x.Cell.Merge, OriginalValue = x.Cell.Value }).ToList();
            var groupName = Get("Group");
            var group = ResolveGroup(package, groupName);
            var rowDraft = new DraftLesson { Sheet = sheet.Name, CellAddress = refs.FirstOrDefault(x => x.Field == "Subject")?.CellAddress ?? "", OriginalValue = subject, Sources = refs, GroupName = groupName, GroupId = group?.GetValueOrDefault("GroupId", "") ?? "", DayOfWeek = ParseDay(Get("Day")), WeekType = ParseWeek(Get("Week")), PairNumber = ParsePair(Get("Pair")), SubjectName = subject };
            ParseLessonText(draft, rowDraft, Get("Teacher"), Get("Room"), Get("Subgroup"), Get("Stream"), package);
            draft.ProposedLessons.Add(rowDraft);
        }
        return true;
    }

    private static bool TryParseGroupColumns(ImportDraft draft, Dictionary<string, List<Dictionary<string, string>>> package, SheetMatrix sheet)
    {
        var groupHeaders = sheet.Rows().Select(row =>
        {
            var candidates = new List<GroupColumn>();
            foreach (var cell in row)
            {
                if (cell.Value.Length == 0) continue;
                var group = ResolveGroup(package, cell.Value);
                if (group is null && !LooksLikeGroup(cell.Value)) continue;
                var range = cell.Merge.Length > 0 ? cell.Merge : cell.Address;
                var (_, c1, _, c2) = Range(range);
                for (var col = Math.Max(c1, 0); col <= Math.Max(c1, c2); col++)
                {
                    var sub = sheet.Get(cell.Row + 1, col).Value;
                    var week = sheet.Get(cell.Row + 1, col).Value;
                    if (ParseWeek(week).Length == 0) week = sheet.Get(cell.Row + 2, col).Value;
                    candidates.Add(new GroupColumn(col, CleanGroupName(cell.Value), group?.GetValueOrDefault("GroupId", "") ?? "", ParseWeek(week), ParseSubgroupName(sub), cell));
                }
            }
            return (Row: row.FirstOrDefault()?.Row ?? 0, Candidates: candidates.DistinctBy(x => x.Col).ToArray());
        }).OrderByDescending(x => x.Candidates.Length).ThenBy(x => x.Row).FirstOrDefault(x => x.Candidates.Length > 0);
        if (groupHeaders.Candidates is null || groupHeaders.Candidates.Length == 0) return false;

        var rows = sheet.RowNumbers().ToArray();
        var before = rows.Where(r => r <= groupHeaders.Row).ToArray();
        var dayCol = FindLabelColumn(sheet, before, ["DAY", "ДЕНЬ", "ДЕНЬНЕДЕЛИ", "ДНИНЕДЕЛИ"], fallback: 0);
        var pairCol = FindLabelColumn(sheet, before, ["PAIR", "ПАРА", "НОМЕРПАРЫ"], fallback: 1);
        var timeCol = FindLabelColumn(sheet, before, ["TIME", "ВРЕМЯ", "ВРЕМЯЗВОНКОВ"], fallback: 2);
        var weekCol = FindLabelColumn(sheet, before, ["WEEK", "ЧЁТНОСТЬ", "ЧЕТНОСТЬ", "НЕДЕЛЯ"], fallback: -1);
        var firstGroupCol = groupHeaders.Candidates.Min(x => x.Col);
        if (dayCol >= firstGroupCol) dayCol = Math.Max(0, firstGroupCol - 3);
        if (pairCol >= firstGroupCol || pairCol == dayCol) pairCol = dayCol + 1;
        if (timeCol >= firstGroupCol || timeCol == dayCol || timeCol == pairCol) timeCol = -1;

        var firstRecognizedDay = rows
            .Where(r => r > groupHeaders.Row)
            .Select(r => ParseDay(sheet.Get(r, dayCol).Value))
            .FirstOrDefault(d => d.Length > 0) ?? "";

        var currentDay = "";
        var currentPair = "";
        var lastPairRow = -1;
        var topSlotDrafts = new Dictionary<(string Day, string Pair, int Col), DraftLesson>();
        var emittedMerges = new HashSet<(int Row, string GroupName, string Subgroup, string Merge)>();

        foreach (var rowNumber in rows.Where(r => r > groupHeaders.Row))
        {
            var dayCell = sheet.Get(rowNumber, dayCol);
            var detectedDay = ParseDay(dayCell.Value);
            var dayWasCarried = detectedDay.Length == 0;
            if (detectedDay.Length > 0) { currentDay = detectedDay; currentPair = ""; lastPairRow = rowNumber; }

            var pairCell = sheet.Get(rowNumber, pairCol);
            var detectedPair = ParsePair(pairCell.Value);
            var isSubRow = detectedPair.Length == 0;
            if (detectedPair.Length > 0) { currentPair = detectedPair; lastPairRow = rowNumber; }
            var pair = detectedPair.Length > 0 ? detectedPair : currentPair;

            var day = detectedDay.Length > 0 ? detectedDay : currentDay;
            if (day.Length == 0 && detectedPair.Length > 0 && firstRecognizedDay.Length > 0)
            {
                day = firstRecognizedDay;
                currentDay = firstRecognizedDay;
                dayWasCarried = false;
            }
            if (day.Length == 0) continue;

            var timeText = timeCol >= 0 ? sheet.Get(rowNumber, timeCol).Value : "";
            var (parsedStart, parsedEnd) = ParseTimeRange(timeText);
            if (isSubRow && lastPairRow > 0 && rowNumber > lastPairRow + 1 && parsedStart.Length == 0)
                continue;

            foreach (var header in groupHeaders.Candidates)
            {
                var lessonCell = sheet.Get(rowNumber, header.Col);
                if (lessonCell.Value.Length == 0 || IsFooterOrSignatureText(lessonCell.Value)) continue;
                // Skip lower rows of a vertical merge so a 2-row merged block isn't duplicated,
                // while keeping all group columns of horizontal stream merges on the top row.
                if (lessonCell.MergeRow > 0 && rowNumber > lessonCell.MergeRow) continue;
                if (lessonCell.Merge.Length > 0 && !emittedMerges.Add((rowNumber, header.Name, header.HeaderSubgroup, lessonCell.Merge)))
                    continue;
                if (pair.Length == 0) continue;

                var refs = new List<DraftCellReference>
                {
                    SourceRef("Group", header.Header), SourceRef("Pair", pairCell), SourceRef("Lesson", lessonCell)
                };
                if (dayCell.Value.Length > 0) refs.Add(SourceRef("Day", dayCell));
                if (weekCol >= 0 && sheet.Get(rowNumber, weekCol).Value.Length > 0) refs.Add(SourceRef("Week", sheet.Get(rowNumber, weekCol)));

                var initialWeek = header.HeaderWeek.Length > 0 ? header.HeaderWeek : ParseWeek(weekCol >= 0 ? sheet.Get(rowNumber, weekCol).Value : "");
                var rowDraft = new DraftLesson
                {
                    Sheet = sheet.Name,
                    CellAddress = lessonCell.Address,
                    MergedRange = lessonCell.Merge,
                    OriginalValue = lessonCell.Value,
                    Sources = refs,
                    GroupName = header.Name,
                    GroupId = header.GroupId,
                    DayOfWeek = day,
                    WeekType = initialWeek,
                    PairNumber = pair,
                    StartTime = parsedStart,
                    EndTime = parsedEnd,
                    SubgroupName = header.HeaderSubgroup
                };

                var pairBeforeParse = rowDraft.PairNumber;
                var explicitWeekBefore = rowDraft.WeekType;
                ParseLessonText(draft, rowDraft, "", "", "", "", package);
                var hadExplicitWeek = explicitWeekBefore.Length > 0 || rowDraft.WeekType.Length > 0;
                var pairOverriddenInline = rowDraft.PairNumber != pairBeforeParse;

                if (isSubRow && !pairOverriddenInline)
                {
                    if (!hadExplicitWeek)
                        rowDraft.WeekType = "DENOMINATOR";
                    if (topSlotDrafts.TryGetValue((day, pair, header.Col), out var topDraft) && topDraft.WeekType == "BOTH")
                        topDraft.WeekType = "NUMERATOR";
                }
                else
                {
                    if (rowDraft.WeekType.Length == 0)
                        rowDraft.WeekType = "BOTH";
                    if (!isSubRow)
                        topSlotDrafts[(day, rowDraft.PairNumber, header.Col)] = rowDraft;
                }

                draft.ProposedLessons.Add(rowDraft);
                if (dayWasCarried && !dayCell.IsMergedContext && detectedPair.Length > 0)
                    draft.Issues.Add(new(rowDraft.DraftId, "WARNING", "ROW_DAY_CONTEXT", "День взят из предыдущей строки; при необходимости проверьте.", rowDraft.Sheet, dayCell.Address, dayCell.Value));
                if (isSubRow && pairOverriddenInline)
                    draft.Issues.Add(new(rowDraft.DraftId, "WARNING", "ROW_SUBROW_CONTEXT", "Номер пары переопределён из текста ячейки (например, «5 пара»); проверьте чётность.", rowDraft.Sheet, lessonCell.Address, lessonCell.Value));
            }
        }
        return true;
    }

    private static void ParseLessonText(ImportDraft draft, DraftLesson row, string teacherField, string roomField, string subgroupField, string streamField,
        Dictionary<string, List<Dictionary<string, string>>> package)
    {
        var lines = row.OriginalValue.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? subjectText = null;
        var teachers = new List<string>(); var rooms = new List<string>();
        var subgroup = subgroupField; var stream = streamField; var week = row.WeekType;
        var hasLabeledLines = false;
        foreach (var line in lines)
        {
            var (key, value) = Label(line);
            if (key.Length > 0) hasLabeledLines = true;
            if (key == "SUBJECT") subjectText = value;
            else if (key == "TEACHER") teachers.AddRange(SplitList(value));
            else if (key == "ROOM") rooms.AddRange(SplitList(value));
            else if (key == "SUBGROUP") subgroup = value;
            else if (key == "WEEK") week = ParseWeek(value);
            else if (key == "STREAM") stream = value;
        }
        if (teacherField.Length > 0) teachers.AddRange(SplitList(teacherField));
        if (roomField.Length > 0) rooms.AddRange(SplitList(roomField));
        if (subgroup.Length > 0) row.SubgroupName = ParseSubgroupName(subgroup);
        if (week.Length > 0) row.WeekType = week;

        if (!hasLabeledLines && lines.Length == 1 && teacherField.Length == 0 && roomField.Length == 0)
        {
            ParseInlineCollegeCell(row, lines[0], ref subjectText, teachers, rooms, ref stream);
        }

        if (row.WeekType.Length == 0)
        {
            var explicitWeek = ParseWeek(row.OriginalValue);
            if (explicitWeek.Length > 0) row.WeekType = explicitWeek;
        }
        var subjectLines = lines.Select(x => Label(x)).Where(x => x.Key == "SUBJECT").Select(x => x.Value).ToList();
        if (subjectLines.Count == 0 && subjectText is null) subjectLines.AddRange(lines.Where(x => Label(x).Key == ""));

        if (stream.Length == 0 && Regex.IsMatch(row.OriginalValue, "ПОТОК|STREAM", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) stream = "true";
        if (stream.Length > 0)
        {
            var (streamKey, streamValue) = Label(stream);
            var boolValue = ParseBool(streamValue);
            row.IsStream = boolValue.Length > 0 ? boolValue : streamKey == "STREAM" || Regex.IsMatch(stream, "ПОТОК|STREAM", RegexOptions.IgnoreCase) ? "true" : ParseBool(stream);
        }
        else if (rooms.Count > 0) row.IsStream = "false";

        subjectText ??= subjectLines.FirstOrDefault(x => ResolveSubject(package, x, row.IsStream) is not null);
        subjectText ??= subjectLines.FirstOrDefault(x => x.Length > 0);
        row.SubjectName = subjectText ?? "";
        var subject = ResolveSubject(package, row.SubjectName, row.IsStream);
        if (subject is not null)
        {
            row.SubjectId = V(subject, "SubjectId");
            row.LessonTypeId = V(subject, "LessonTypeId");
            if (row.IsStream.Length == 0)
                row.IsStream = V(subject, "IsStream");
        }
        else
        {
            if (row.IsStream.Length == 0) row.IsStream = "false";
            AddIssue(draft, row, "REF_SUBJECT", $"Дисциплина «{row.SubjectName}» требует сопоставления со справочником.");
        }

        if (teachers.Count == 0 && lines.Length > 1)
            teachers.AddRange(lines.Where(x => Label(x).Key == "" && ResolveTeacher(package, x) is not null));
        row.TeacherNames = string.Join("; ", teachers.Distinct(StringComparer.OrdinalIgnoreCase));
        row.TeacherIds = teachers.Select(x => ResolveTeacher(package, x)).Where(x => x is not null).Select(x => V(x!, "TeacherId")).Distinct(StringComparer.Ordinal).ToList();
        foreach (var name in teachers.Where(x => ResolveTeacher(package, x) is null)) AddIssue(draft, row, "REF_TEACHER", $"Преподаватель «{name}» не сопоставлен со справочником.");

        if (rooms.Count == 0 && lines.Length > 1)
            rooms.AddRange(lines.Where(x => Label(x).Key == "" && ResolveRoom(package, x) is not null));
        row.RoomNames = string.Join("; ", rooms.Distinct(StringComparer.OrdinalIgnoreCase));
        row.RoomIds = rooms.Select(x => ResolveRoom(package, x)).Where(x => x is not null).Select(x => V(x!, "RoomId")).Distinct(StringComparer.Ordinal).ToList();
        foreach (var name in rooms.Where(x => ResolveRoom(package, x) is null)) AddIssue(draft, row, "REF_ROOM", $"Аудитория «{name}» не сопоставлена со справочником.");

        if (row.SubgroupName.Length > 0)
        {
            var groupId = row.GroupId;
            var matches = package["Subgroups"].Where(x => V(x, "GroupId") == groupId && (Eq(V(x, "Name"), row.SubgroupName) || V(x, "SubgroupId") == row.SubgroupName)).ToArray();
            if (matches.Length == 1) row.SubgroupId = V(matches[0], "SubgroupId");
            else AddIssue(draft, row, "REF_SUBGROUP", $"Подгруппа «{row.SubgroupName}» требует сопоставления.");
        }

        var sid = lines.Select(Label).FirstOrDefault(x => x.Key == "STREAMID").Value ?? "";
        if (sid.Length > 0) row.StreamSessionId = sid;
        else if (row.IsStream == "true" && string.IsNullOrWhiteSpace(row.StreamSessionId) && !string.IsNullOrWhiteSpace(row.SubjectName))
            row.StreamSessionId = $"STR-{row.DayOfWeek}-{row.PairNumber}-{Norm(row.SubjectName)}-{Norm(row.TeacherNames)}";
    }

    private static void ParseInlineCollegeCell(DraftLesson row, string raw, ref string? subjectText, List<string> teachers, List<string> rooms, ref string stream)
    {
        var work = Regex.Replace(raw.Trim(), @"\s+", " ");
        work = Regex.Replace(work, "(\"[^\"]+\")([А-ЯЁA-Za-z])", "$1 $2");
        work = Regex.Replace(work, @"^\s*\d{1,2}[-.:]\d{2}\s+", "");

        if (Regex.IsMatch(work, @"\bпо\s+числителю\b", RegexOptions.IgnoreCase))
        {
            row.WeekType = "NUMERATOR";
            work = Regex.Replace(work, @"\bпо\s+числителю\b", "", RegexOptions.IgnoreCase).Trim();
        }
        else if (Regex.IsMatch(work, @"\bпо\s+знаменателю\b", RegexOptions.IgnoreCase))
        {
            row.WeekType = "DENOMINATOR";
            work = Regex.Replace(work, @"\bпо\s+знаменателю\b", "", RegexOptions.IgnoreCase).Trim();
        }

        var inlinePair = Regex.Match(work, @"^\s*([0-5])\s*пара\b\.?\s*", RegexOptions.IgnoreCase);
        if (inlinePair.Success)
        {
            row.PairNumber = inlinePair.Groups[1].Value;
            work = work[inlinePair.Length..].Trim();
        }

        if (Regex.IsMatch(work, @"\bпо\s+числителю\b", RegexOptions.IgnoreCase))
        {
            row.WeekType = "NUMERATOR";
            work = Regex.Replace(work, @"\bпо\s+числителю\b", "", RegexOptions.IgnoreCase).Trim();
        }
        else if (Regex.IsMatch(work, @"\bпо\s+знаменателю\b", RegexOptions.IgnoreCase))
        {
            row.WeekType = "DENOMINATOR";
            work = Regex.Replace(work, @"\bпо\s+знаменателю\b", "", RegexOptions.IgnoreCase).Trim();
        }

        if (Regex.IsMatch(work, @"\bлекция\s+поток\b", RegexOptions.IgnoreCase))
        {
            stream = "true";
            work = Regex.Replace(work, @"\bлекция\s+поток\b", "", RegexOptions.IgnoreCase).Trim();
        }
        else if (work.Contains("спз", StringComparison.OrdinalIgnoreCase))
        {
            var gymMatch = Regex.Match(work, @"\s+(спз)\s*$", RegexOptions.IgnoreCase);
            if (gymMatch.Success)
            {
                rooms.Add(gymMatch.Groups[1].Value);
                work = work[..gymMatch.Index].Trim();
            }
        }

        if (rooms.Count == 0 && stream != "true")
        {
            var roomTail = Regex.Match(work, @"(?:^|\s)((?:каб\.?\s*)?\d{1,4}[а-яёa-z]?(?:\s*[,;/]\s*(?:каб\.?\s*)?\d{1,4}[а-яёa-z]?)*)\s*$", RegexOptions.IgnoreCase);
            if (roomTail.Success)
            {
                foreach (var part in roomTail.Groups[1].Value.Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var cleaned = CleanRoomLabel(part);
                    if (cleaned.Length > 0) rooms.Add(cleaned);
                }
                work = work[..roomTail.Index].Trim();
            }
        }

        var tokens = work.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var extractedTeachers = new List<string>();
        var cut = tokens.Length;
        while (cut > 1)
        {
            if (cut >= 2 && IsInitialsToken(tokens[cut - 1]) && IsLikelyTeacherToken(tokens[cut - 2]))
            {
                extractedTeachers.Insert(0, $"{tokens[cut - 2].Trim(',', ';')} {tokens[cut - 1].Trim(',', ';')}");
                cut -= 2;
                continue;
            }
            if (IsLikelyTeacherToken(tokens[cut - 1]))
            {
                extractedTeachers.Insert(0, tokens[cut - 1].Trim(',', '.', ';', ':'));
                cut--;
                continue;
            }
            break;
        }
        if (extractedTeachers.Count > 0 && cut >= 1)
        {
            teachers.AddRange(extractedTeachers);
            subjectText = string.Join(' ', tokens.Take(cut)).Trim();
        }
        else
        {
            subjectText = work.Trim();
        }
    }

    private static bool IsInitialsToken(string token) =>
        Regex.IsMatch(token.Trim(',', ';'), @"^[А-ЯЁA-Z]\.(?:\s*[А-ЯЁA-Z]\.)?$");

    private static bool IsLikelyTeacherToken(string token)
    {
        var clean = token.Trim(',', '.', ';', ':');
        if (clean.Length < 3 || clean.Contains('"') || clean.Any(char.IsDigit)) return false;
        if (SubjectAcronyms.Contains(clean.Split('.')[0])) return false;
        if (!char.IsUpper(clean[0])) return false;
        return clean.Skip(1).All(c => char.IsLower(c) || c == '-');
    }

    private static (string Start, string End) ParseTimeRange(string text)
    {
        var m = Regex.Match(text, @"(\d{1,2})[.:](\d{2})\s*[-–]\s*(\d{1,2})[.:](\d{2})");
        if (!m.Success) return ("", "");
        var h1 = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var m1 = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var h2 = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        var m2 = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
        if (h1 > 23 || h2 > 23 || m1 > 59 || m2 > 59) return ("", "");
        return ($"{h1:00}:{m1:00}", $"{h2:00}:{m2:00}");
    }

    private static void AddIssue(ImportDraft draft, DraftLesson row, string code, string message) => draft.Issues.Add(new(row.DraftId, "ERROR", code, message, row.Sheet, row.CellAddress, row.OriginalValue));

    private static string ParseBool(string value)
    {
        value = value.Trim().ToUpperInvariant();
        if (value is "TRUE" or "ДА" or "YES" or "1" or "ПОТОК") return "true";
        if (value is "FALSE" or "НЕТ" or "NO" or "0" or "ОЧНО") return "false";
        return "";
    }

    private static (string Key, string Value) Label(string line)
    {
        var m = Regex.Match(line, @"^\s*([^:：]+)\s*[:：]\s*(.*?)\s*$");
        if (!m.Success) return ("", line.Trim());
        var label = Norm(m.Groups[1].Value);
        var key = label switch
        {
            "ДИСЦИПЛИНА" or "ПРЕДМЕТ" or "SUBJECT" => "SUBJECT",
            "ПРЕПОДАВАТЕЛЬ" or "ПРЕПОДАВАТЕЛИ" or "TEACHER" or "TEACHERS" => "TEACHER",
            "АУДИТОРИЯ" or "АУДИТОРИИ" or "КАБИНЕТ" or "ROOM" or "ROOMS" => "ROOM",
            "ПОДГРУППА" or "SUBGROUP" => "SUBGROUP",
            "НЕДЕЛЯ" or "ЧЁТНОСТЬ" or "ЧЕТНОСТЬ" or "WEEK" => "WEEK",
            "ПОТОК" or "STREAM" => "STREAM",
            "STREAMSESSIONID" or "IDПОТОКА" or "ИДПОТОКА" => "STREAMID",
            _ => ""
        };
        return key.Length == 0 ? ("", line.Trim()) : (key, m.Groups[2].Value.Trim());
    }

    private static string[] SplitList(string value) => value.Split([';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static string ParseDay(string value)
    {
        var n = Norm(value);
        return n switch
        {
            "MONDAY" or "ПОНЕДЕЛЬНИК" or "ПН" => "MONDAY", "TUESDAY" or "ВТОРНИК" or "ВТ" => "TUESDAY",
            "WEDNESDAY" or "СРЕДА" or "СР" => "WEDNESDAY", "THURSDAY" or "ЧЕТВЕРГ" or "ЧТ" => "THURSDAY",
            "FRIDAY" or "ПЯТНИЦА" or "ПТ" => "FRIDAY", "SATURDAY" or "СУББОТА" or "СБ" => "SATURDAY", _ => ""
        };
    }
    private static string ParseWeek(string value)
    {
        var n = Norm(value);
        if (n.Contains("NUMERATOR") || n.Contains("ЧИСЛИТЕЛЬ") || n.Contains("ЧИСЛ")) return "NUMERATOR";
        if (n.Contains("DENOMINATOR") || n.Contains("ЗНАМЕНАТЕЛЬ") || n.Contains("ЗНАМ")) return "DENOMINATOR";
        if (n is "BOTH" or "ОБЕ" or "ОБАНЕДЕЛИ" or "ВСЕ" or "КАЖДУЮНЕДЕЛЮ") return "BOTH";
        return "";
    }
    private static string ParsePair(string value)
    {
        var m = Regex.Match(value, @"(?:ПАРА\s*)?([0-5])\s*(?:ПАРА)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return m.Success ? m.Groups[1].Value : "";
    }
    private static string ParseSubgroupName(string value)
    {
        var m = Regex.Match(value, @"(?:ПОДГРУППА|П/ГРУППА|SUBGROUP)\s*([0-9IVX]+)|([0-9IVX]+)\s*(?:ПОДГРУППА|П/ГРУППА|SUBGROUP)", RegexOptions.IgnoreCase);
        return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : value.Trim();
    }
    private static string Norm(string value) => new(value.Trim().ToUpperInvariant().Replace('Ё', 'Е').Where(char.IsLetterOrDigit).ToArray());
    private static bool Eq(string a, string b) => Norm(a) == Norm(b);
    private static bool LooksLikeGroup(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Contains('.') || trimmed.Contains(':')) return false;
        return Regex.IsMatch(trimmed, @"^[А-ЯЁA-Z0-9]{1,6}\s*[-–]\s*[А-ЯЁA-Z0-9]{1,12}(?:\s*[-–]\s*[А-ЯЁA-Z0-9]{1,4})?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
    private static Dictionary<string, string>? ResolveGroup(Dictionary<string, List<Dictionary<string, string>>> p, string name) => p["Groups"].FirstOrDefault(x => Eq(V(x, "FullName"), name) || Eq(V(x, "ShortName"), name));

    private static bool IsFooterOrSignatureText(string value)
    {
        var text = value.Trim();
        return text.Contains("____") ||
               Regex.IsMatch(text, @"^(?:Зам\.?\s*директора|Директор\b|УТВЕРЖДАЮ\b|Согласовано\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static Dictionary<string, string>? ResolveSubject(Dictionary<string, List<Dictionary<string, string>>> p, string name, string? isStream = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (isStream == "true")
        {
            return p["Subjects"].FirstOrDefault(x =>
                V(x, "IsStream") == "true" &&
                (Eq(V(x, "FullName"), name) || Eq(V(x, "ShortName"), name) ||
                 Eq(V(x, "FullName"), name + " (поток)") || Eq(V(x, "ShortName"), name + " (поток)") ||
                 (V(x, "Code").Length > 0 && Eq(V(x, "Code"), name))));
        }
        if (isStream == "false")
        {
            return p["Subjects"].FirstOrDefault(x =>
                V(x, "IsStream") != "true" &&
                (Eq(V(x, "FullName"), name) || Eq(V(x, "ShortName"), name) || (V(x, "Code").Length > 0 && Eq(V(x, "Code"), name))));
        }
        return p["Subjects"].FirstOrDefault(x => Eq(V(x, "FullName"), name) || Eq(V(x, "ShortName"), name) || (V(x, "Code").Length > 0 && Eq(V(x, "Code"), name)));
    }

    private static string CleanRoomLabel(string raw) =>
        Regex.Replace(raw.Trim(), @"^каб\.?\s*", "", RegexOptions.IgnoreCase).Trim();

    private static Dictionary<string, string>? ResolveTeacher(Dictionary<string, List<Dictionary<string, string>>> p, string name) => p["Teachers"].FirstOrDefault(x => Eq(V(x, "DisplayName"), name) || Eq(V(x, "LastName"), name) || Eq(string.Join(" ", new[] { V(x, "LastName"), V(x, "FirstName"), V(x, "MiddleName") }.Where(y => y.Length > 0)), name));
    private static Dictionary<string, string>? ResolveRoom(Dictionary<string, List<Dictionary<string, string>>> p, string name)
    {
        var cleaned = CleanRoomLabel(name);
        return p["Rooms"].FirstOrDefault(x =>
            Eq(CleanRoomLabel(V(x, "OriginalName")), cleaned) ||
            (V(x, "RoomNumber").Length > 0 && Eq(CleanRoomLabel(V(x, "RoomNumber")), cleaned)));
    }
    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();

    private static int FindLabelColumn(SheetMatrix sheet, int[] rows, string[] labels, int fallback)
    {
        foreach (var row in rows)
            foreach (var cell in sheet.Row(row))
                if (labels.Contains(Norm(cell.Value), StringComparer.Ordinal)) return cell.Col;
        return fallback;
    }
    private static DraftCellReference SourceRef(string field, CellValue cell) => new() { Field = field, CellAddress = cell.Address, MergedRange = cell.Merge, OriginalValue = cell.Value };
    private static (int Row, int Col) Address(string address)
    {
        var letters = new string(address.TakeWhile(char.IsLetter).ToArray());
        var digits = new string(address.SkipWhile(char.IsLetter).TakeWhile(char.IsDigit).ToArray());
        var col = 0;
        foreach (var ch in letters) col = col * 26 + char.ToUpperInvariant(ch) - 'A' + 1;
        return (int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var row) ? row : 0, col - 1);
    }
    private static (int R1, int C1, int R2, int C2) Range(string range)
    {
        var parts = range.Split(':');
        var a = Address(parts[0]); var b = Address(parts.Length == 1 ? parts[0] : parts[1]);
        return (Math.Min(a.Row, b.Row), Math.Min(a.Col, b.Col), Math.Max(a.Row, b.Row), Math.Max(a.Col, b.Col));
    }

    private sealed class SheetMatrix
    {
        private readonly CellValue[] _cells;
        public string Name { get; }
        public SheetMatrix(string name, IEnumerable<CellValue> cells) { _cells = cells.ToArray(); Name = name; }
        public IEnumerable<int> RowNumbers() => _cells.Select(x => x.Row).Distinct().Order();
        public IEnumerable<CellValue> Row(int row) => _cells.Where(x => x.Row == row).OrderBy(x => x.Col);
        public IEnumerable<CellValue[]> Rows() => _cells.GroupBy(x => x.Row).OrderBy(g => g.Key).Select(g => g.OrderBy(x => x.Col).ToArray());
        public CellValue Get(int row, int col)
        {
            var direct = _cells.FirstOrDefault(x => x.Row == row && x.Col == col);
            if (direct is not null) return direct;
            foreach (var anchor in _cells.Where(x => x.Merge.Length > 0))
            {
                var (r1, c1, r2, c2) = Range(anchor.Merge);
                if (row >= r1 && row <= r2 && col >= c1 && col <= c2)
                    return anchor with { Row = row, Col = col, Address = ToAddress(row, col), MergeRow = r1, MergeCol = c1, IsMergedContext = row != r1 || col != c1 };
            }
            return new CellValue(row, col, ToAddress(row, col), "", "");
        }
        private static string ToAddress(int row, int col)
        {
            var s = "";
            for (var n = col + 1; n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s;
            return s + row.ToString(CultureInfo.InvariantCulture);
        }
    }
}
