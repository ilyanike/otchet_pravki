using System.Globalization;

namespace PmSchedule.Desktop.Data;

internal enum ValidationSeverity { Warning, Error }
internal sealed record ValidationIssue(ValidationSeverity Severity, string Code, string Message, string? Table = null, int? Row = null);

internal static class PackageValidator
{
    private static readonly string[] Days = ["MONDAY", "TUESDAY", "WEDNESDAY", "THURSDAY", "FRIDAY", "SATURDAY"];

    public static List<ValidationIssue> Validate(Dictionary<string, List<Dictionary<string, string>>> p, bool requirePublishedAt = false)
    {
        var issues = new List<ValidationIssue>();
        string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();
        foreach (var table in PackageSchema.Tables.Keys)
            if (!p.ContainsKey(table)) issues.Add(new(ValidationSeverity.Error, "MISSING_TABLE", $"Не найдена таблица «{PackageLocalization.RussianTableName(table)}».", table));
        if (issues.Count > 0) return issues;

        var manifests = p["Manifest"];
        if (manifests.Count != 1) issues.Add(new(ValidationSeverity.Error, "MANIFEST_COUNT", "Паспорт набора должен содержать ровно одну строку.", "Manifest"));
        var m = manifests.FirstOrDefault() ?? new Dictionary<string, string>();
        if (V(m, "SchemaVersion") != PackageSchema.Version) Error("SCHEMA_VERSION", $"Поддерживается только версия схемы {PackageSchema.Version}.", "Manifest");
        var manifestLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DatasetId"] = "код набора",
            ["AcademicYear"] = "учебный год",
            ["Semester"] = "номер семестра",
            ["WeekAnchorDate"] = "опорная дата недели",
            ["AnchorWeekType"] = "тип опорной недели (числитель/знаменатель)"
        };
        foreach (var key in new[] { "DatasetId", "AcademicYear", "Semester", "WeekAnchorDate", "AnchorWeekType" })
            if (V(m, key).Length == 0) Error("REQUIRED_MANIFEST", $"Не указан параметр семестра: {manifestLabels[key]} (откройте «Параметры семестра и звонков…»).", "Manifest");
        if (V(m, "Semester").Length > 0 && (!int.TryParse(V(m, "Semester"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var semester) || semester <= 0))
            Error("SEMESTER", "Номер семестра должен быть целым числом больше нуля (обычно 1 или 2).", "Manifest");
        if (V(m, "WeekAnchorDate").Length > 0 && !TryDate(V(m, "WeekAnchorDate"), out _))
            Error("ANCHOR_DATE", "Опорная дата недели должна быть в формате ГГГГ-ММ-ДД.", "Manifest");
        if (V(m, "AnchorWeekType").Length > 0 && V(m, "AnchorWeekType") is not ("NUMERATOR" or "DENOMINATOR"))
            Error("ANCHOR_WEEK", "Тип опорной недели должен быть «Числитель» или «Знаменатель».", "Manifest");
        if ((requirePublishedAt && V(m, "PublishedAt").Length == 0) || (V(m, "PublishedAt").Length > 0 && !TryOffsetDateTime(V(m, "PublishedAt"))))
            Error("PUBLISH_TIME", "Дата публикации должна быть указана в формате даты-времени с часовым поясом.", "Manifest");
        var hasMove = p["Replacements"].Any(r => V(r, "ChangeType") == "MOVE");
        var rawTermStart = V(m, "TermStartDate");
        var rawTermEnd = V(m, "TermEndDate");
        var hasTermStart = TryDate(rawTermStart, out var termStart);
        var hasTermEnd = TryDate(rawTermEnd, out var termEnd);
        if (rawTermStart.Length > 0 && !hasTermStart) Error("TERM_START", "Дата начала семестра должна иметь формат ГГГГ-ММ-ДД.", "Manifest");
        if (rawTermEnd.Length > 0 && !hasTermEnd) Error("TERM_END", "Дата окончания семестра должна иметь формат ГГГГ-ММ-ДД.", "Manifest");
        if ((rawTermStart.Length > 0) != (rawTermEnd.Length > 0))
            Error("TERM_BOUNDS", "Укажите обе даты границ семестра (начало и конец) или оставьте оба поля пустыми.", "Manifest");
        else if (hasTermStart && hasTermEnd && termStart > termEnd)
            Error("TERM_BOUNDS", "Дата начала семестра не может быть позже даты окончания.", "Manifest");
        if (hasMove && (!hasTermStart || !hasTermEnd || termStart > termEnd)) Error("TERM_BOUNDS", "Для публикации переносов укажите даты начала и конца семестра («Параметры семестра и звонков…»).", "Manifest");

        var tableLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Groups"] = "Учебные группы", ["Teachers"] = "Преподаватели", ["LessonTypes"] = "Типы занятий",
            ["Subjects"] = "Дисциплины", ["RoomTypes"] = "Типы помещений", ["Rooms"] = "Аудитории",
            ["Subgroups"] = "Подгруппы", ["BellSchedule"] = "Расписание звонков", ["WeekCalendar"] = "Календарь недель",
            ["Schedule"] = "Основное расписание", ["ScheduleTeachers"] = "Преподаватели занятий", ["ScheduleRooms"] = "Аудитории занятий",
            ["Replacements"] = "Листы замен", ["ReplacementTeachers"] = "Преподаватели замен", ["ReplacementRooms"] = "Аудитории замен"
        };
        var fieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FullName"] = "Название", ["ShortName"] = "Краткое название", ["Course"] = "Курс", ["StudyForm"] = "Форма обучения",
            ["IsActive"] = "Активна", ["LastName"] = "Фамилия", ["FirstName"] = "Имя", ["DisplayName"] = "Как показывать в расписании",
            ["Name"] = "Название", ["Sequence"] = "Порядок", ["LessonTypeId"] = "Тип занятия", ["IsStream"] = "Потоковое",
            ["OriginalName"] = "Аудитория", ["GroupId"] = "Учебная группа", ["DayOfWeek"] = "День недели",
            ["PairNumber"] = "Пара", ["StartTime"] = "Начало", ["EndTime"] = "Окончание",
            ["ScheduleId"] = "Занятие", ["ReplacementId"] = "Замена", ["TeacherId"] = "Преподаватель", ["RoomId"] = "Аудитория"
        };
        string TLabel(string t) => tableLabels.GetValueOrDefault(t, t);
        string FLabel(string f) => fieldLabels.GetValueOrDefault(f, f);

        var ids = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            ["Groups"] = Index("Groups", "GroupId"), ["Teachers"] = Index("Teachers", "TeacherId"),
            ["Subjects"] = Index("Subjects", "SubjectId"), ["Rooms"] = Index("Rooms", "RoomId"),
            ["LessonTypes"] = Index("LessonTypes", "LessonTypeId"), ["RoomTypes"] = Index("RoomTypes", "RoomTypeId"),
            ["Subgroups"] = Index("Subgroups", "SubgroupId"), ["Schedule"] = Index("Schedule", "ScheduleId"),
            ["Replacements"] = Index("Replacements", "ReplacementId")
        };
        HashSet<string> Index(string table, string key)
        {
            var values = p[table].Select(r => V(r, key)).Where(x => x.Length > 0).ToArray();
            foreach (var duplicate in values.GroupBy(x => x, StringComparer.Ordinal).Where(g => g.Count() > 1))
                Error("DUPLICATE_ID", $"{TLabel(table)}: повторяется внутренний идентификатор {duplicate.Key}.", table);
            foreach (var (row, index) in p[table].Select((row, i) => (row, i)))
                if (V(row, key).Length == 0) Error("EMPTY_ID", $"{TLabel(table)}, строка {index + 2}: не задан внутренний идентификатор ({key}).", table, index + 2);
            return values.ToHashSet(StringComparer.Ordinal);
        }
        void Required(string table, int line, Dictionary<string, string> row, params string[] fields)
        {
            foreach (var field in fields)
                if (V(row, field).Length == 0) Error("REQUIRED_FIELD", $"{TLabel(table)}, строка {line}: не заполнено обязательное поле «{FLabel(field)}».", table, line);
        }
        foreach (var (r, i) in p["Groups"].Select((row, i) => (row, i)))
        {
            Required("Groups", i + 2, r, "FullName", "ShortName", "Course", "StudyForm", "IsActive");
            if (V(r, "Course").Length > 0 && (!int.TryParse(V(r, "Course"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var course) || course < 1))
                Error("GROUP_COURSE", "Поле «Курс» должно быть целым числом больше нуля.", "Groups", i + 2);
            if (V(r, "StudyForm").Length > 0 && V(r, "StudyForm") != "FULL_TIME")
                Error("STUDY_FORM", "Для текущей версии поддерживается только очная форма обучения.", "Groups", i + 2);
            if (V(r, "IsActive").Length > 0 && !TryBool(V(r, "IsActive"), out _))
                Error("GROUP_ACTIVE", "Поле «Активна» должно иметь значение «Да» или «Нет».", "Groups", i + 2);
        }
        foreach (var (r, i) in p["Teachers"].Select((row, i) => (row, i)))
        {
            Required("Teachers", i + 2, r, "LastName", "FirstName", "DisplayName", "IsActive");
            if (V(r, "IsActive").Length > 0 && !TryBool(V(r, "IsActive"), out _))
                Error("TEACHER_ACTIVE", "Поле «Активна» должно иметь значение «Да» или «Нет».", "Teachers", i + 2);
        }
        foreach (var table in new[] { "LessonTypes", "RoomTypes" })
        {
            if (p[table].Count == 0) Error("REFERENCE_EMPTY", $"Справочник «{TLabel(table)}» должен содержать хотя бы одну запись.", table);
            foreach (var duplicate in p[table].Select((row, i) => (row, i)).Where(x => V(x.row, "Name").Length > 0)
                         .GroupBy(x => V(x.row, "Name"), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                foreach (var item in duplicate) Error("DUPLICATE_NAME", $"В справочнике «{TLabel(table)}» повторяется название «{V(item.row, "Name")}».", table, item.i + 2);
            foreach (var (r, i) in p[table].Select((row, i) => (row, i)))
            {
                Required(table, i + 2, r, "Name", "IsActive", "Sequence");
                if (V(r, "IsActive").Length > 0 && !TryBool(V(r, "IsActive"), out _))
                    Error("REFERENCE_ACTIVE", "Поле «Активна» должно иметь значение «Да» или «Нет».", table, i + 2);
                if (V(r, "Sequence").Length > 0 && (!int.TryParse(V(r, "Sequence"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence) || sequence < 0))
                    Error("REFERENCE_SEQUENCE", "Поле «Порядок» должно быть целым числом не меньше 0.", table, i + 2);
            }
        }
        foreach (var (r, i) in p["Subjects"].Select((row, i) => (row, i)))
        {
            Required("Subjects", i + 2, r, "FullName", "ShortName", "LessonTypeId", "IsStream");
            if (V(r, "IsStream").Length > 0 && !TryBool(V(r, "IsStream"), out _))
                Error("SUBJECT_STREAM", "Поле «Потоковое» должно иметь значение «Да» или «Нет».", "Subjects", i + 2);
        }
        foreach (var (r, i) in p["Rooms"].Select((row, i) => (row, i)))
        {
            Required("Rooms", i + 2, r, "OriginalName", "IsActive");
            if (V(r, "IsActive").Length > 0 && !TryBool(V(r, "IsActive"), out _))
                Error("ROOM_ACTIVE", "Поле «Активна» должно иметь значение «Да» или «Нет».", "Rooms", i + 2);
            if (V(r, "RoomTypeId").Length > 0 && !Ref("RoomTypes", V(r, "RoomTypeId")))
                Error("ROOM_TYPE", "Для аудитории выбран несуществующий тип помещения.", "Rooms", i + 2);
            if (V(r, "Capacity").Length > 0 && (!int.TryParse(V(r, "Capacity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var capacity) || capacity <= 0))
                Error("ROOM_CAPACITY", "Поле «Вместимость» при заполнении должно быть положительным целым числом.", "Rooms", i + 2);
        }
        foreach (var (r, i) in p["Subgroups"].Select((row, i) => (row, i)))
        {
            Required("Subgroups", i + 2, r, "GroupId", "Name", "IsActive");
            if (V(r, "IsActive").Length > 0 && !TryBool(V(r, "IsActive"), out _))
                Error("SUBGROUP_ACTIVE", "Поле «Активна» должно иметь значение «Да» или «Нет».", "Subgroups", i + 2);
        }
        foreach (var (r, i) in p["BellSchedule"].Select((row, i) => (row, i))) Required("BellSchedule", i + 2, r, "DayOfWeek", "PairNumber", "StartTime", "EndTime");
        foreach (var table in new[] { "ScheduleTeachers", "ScheduleRooms", "ReplacementTeachers", "ReplacementRooms" })
        {
            var owner = table.StartsWith("Schedule", StringComparison.Ordinal) ? "ScheduleId" : "ReplacementId";
            var resource = table.EndsWith("Teachers", StringComparison.Ordinal) ? "TeacherId" : "RoomId";
            var seen = new HashSet<(string Owner, string Resource)>();
            var sequences = new HashSet<(string Owner, string Sequence)>();
            var countsByOwner = new Dictionary<string, int>(StringComparer.Ordinal);
            var firstLineByOwner = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (r, i) in p[table].Select((row, i) => (row, i)))
            {
                Required(table, i + 2, r, owner, resource, "Sequence");
                if (V(r, "Sequence").Length > 0 && (!int.TryParse(V(r, "Sequence"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence) || sequence < 0))
                    Error("LINK_SEQUENCE", "Порядок ресурса должен быть целым числом не меньше 0.", table, i + 2);
                if (!seen.Add((V(r, owner), V(r, resource))) || !sequences.Add((V(r, owner), V(r, "Sequence"))))
                    Error("LINK_DUPLICATE", "Преподаватель или аудитория указаны повторно для одного занятия.", table, i + 2);
                var ownerVal = V(r, owner);
                if (ownerVal.Length > 0)
                {
                    countsByOwner[ownerVal] = countsByOwner.GetValueOrDefault(ownerVal) + 1;
                    firstLineByOwner.TryAdd(ownerVal, i + 2);
                }
            }

            var isTeacherTable = table.EndsWith("Teachers", StringComparison.Ordinal);
            foreach (var (ownerVal, cnt) in countsByOwner)
            {
                if (cnt > 2)
                {
                    Error(
                        isTeacherTable ? "MAX_TEACHERS" : "MAX_ROOMS",
                        isTeacherTable
                            ? "На одно занятие/замену можно назначить максимум 2 преподавателей (режим подгрупп)."
                            : "На одно занятие/замену можно назначить максимум 2 аудитории (режим подгрупп).",
                        table,
                        firstLineByOwner.GetValueOrDefault(ownerVal));
                }
            }
        }
        bool Ref(string table, string id) => id.Length > 0 && ids[table].Contains(id);
        foreach (var (row, index) in p["Subjects"].Select((row, i) => (row, i)))
            if (V(row, "LessonTypeId").Length > 0 && !Ref("LessonTypes", V(row, "LessonTypeId")))
                Error("SUBJECT_LESSON_TYPE", "Для дисциплины не выбран существующий тип занятия.", "Subjects", index + 2);
        ValidateWeekCalendar();
        void ValidateWeekCalendar()
        {
            var anchor = TryDate(V(m, "WeekAnchorDate"), out var a) ? a.AddDays(-(((int)a.DayOfWeek + 6) % 7)) : (DateOnly?)null;
            var seen = new HashSet<DateOnly>();
            foreach (var (row, index) in p["WeekCalendar"].Select((row, i) => (row, i)))
            {
                var line = index + 2;
                if (!TryDate(V(row, "WeekStartDate"), out var week)) { Error("CALENDAR_DATE", "Дата начала недели должна иметь формат ГГГГ-ММ-ДД.", "WeekCalendar", line); continue; }
                if (week.DayOfWeek != DayOfWeek.Monday) Error("CALENDAR_MONDAY", "Дата начала недели должна приходиться на понедельник.", "WeekCalendar", line);
                if (!seen.Add(week)) Error("CALENDAR_DUPLICATE", "Эта неделя уже добавлена в календарь.", "WeekCalendar", line);
                var excluded = V(row, "IsExcluded"); var overrideType = V(row, "WeekTypeOverride");
                if (!bool.TryParse(excluded, out var isExcluded)) Error("CALENDAR_EXCLUDED", "Поле «Неделя исключена» должно иметь значение «Да» или «Нет».", "WeekCalendar", line);
                if (isExcluded && overrideType.Length > 0) Error("CALENDAR_EXCLUDED_OVERRIDE", "Для исключённой недели ручной тип недели должен быть пуст.", "WeekCalendar", line);
                if (!isExcluded && overrideType.Length > 0 && overrideType is not ("NUMERATOR" or "DENOMINATOR")) Error("CALENDAR_OVERRIDE", "Ручной тип недели должен быть «Числитель» или «Знаменатель».", "WeekCalendar", line);
                if (anchor == week && isExcluded) Error("CALENDAR_ANCHOR_EXCLUDED", "Опорную неделю нельзя отмечать как исключённую.", "WeekCalendar", line);
            }
        }
        void CheckLinks(string link, string ownerKey, string ownerTable, string entityKey, string entityTable)
        {
            foreach (var (row, index) in p[link].Select((row, i) => (row, i)))
            {
                if (!Ref(ownerTable, V(row, ownerKey))) Error("FK_OWNER", $"{TLabel(link)}, строка {index + 2}: ссылка на отсутствующую запись «{TLabel(ownerTable)}».", link, index + 2);
                if (!Ref(entityTable, V(row, entityKey))) Error("FK_ENTITY", $"{TLabel(link)}, строка {index + 2}: не найдена запись в справочнике «{TLabel(entityTable)}».", link, index + 2);
            }
        }
        CheckLinks("ScheduleTeachers", "ScheduleId", "Schedule", "TeacherId", "Teachers");
        CheckLinks("ScheduleRooms", "ScheduleId", "Schedule", "RoomId", "Rooms");
        CheckLinks("ReplacementTeachers", "ReplacementId", "Replacements", "TeacherId", "Teachers");
        CheckLinks("ReplacementRooms", "ReplacementId", "Replacements", "RoomId", "Rooms");

        var bellSlots = new Dictionary<(string Day, string Pair), (string Start, string End)>();
        foreach (var (bell, index) in p["BellSchedule"].Select((row, i) => (row, i)))
        {
            var day = V(bell, "DayOfWeek"); var pair = V(bell, "PairNumber");
            if (!Days.Contains(day) || !int.TryParse(pair, out var n) || n is < 0 or > 5 ||
                !TryTime(V(bell, "StartTime"), out var start) || !TryTime(V(bell, "EndTime"), out var end) || start >= end)
            { Error("BELL_FORMAT", $"Расписание звонков, строка {index + 2}: неверный день недели, номер пары или интервал времени.", "BellSchedule", index + 2); continue; }
            if (!bellSlots.TryAdd((day, pair), (V(bell, "StartTime"), V(bell, "EndTime"))))
                Error("BELL_DUPLICATE", $"Расписание звонков: пара {pair} в этот день уже задана.", "BellSchedule", index + 2);
        }

        var groups = p["Groups"].Where(r => V(r, "GroupId").Length > 0).GroupBy(r => V(r, "GroupId"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var subjects = p["Subjects"].Where(r => V(r, "SubjectId").Length > 0).GroupBy(r => V(r, "SubjectId"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var teachers = p["Teachers"].Where(r => V(r, "TeacherId").Length > 0).GroupBy(r => V(r, "TeacherId"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var rooms = p["Rooms"].Where(r => V(r, "RoomId").Length > 0).GroupBy(r => V(r, "RoomId"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var subgroups = p["Subgroups"].Where(r => V(r, "SubgroupId").Length > 0).GroupBy(r => V(r, "SubgroupId"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => V(g.First(), "GroupId"), StringComparer.Ordinal);
        var schedule = p["Schedule"];
        var scheduleById = schedule.Where(r => V(r, "ScheduleId").Length > 0).GroupBy(r => V(r, "ScheduleId"), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var teachersBySchedule = p["ScheduleTeachers"].GroupBy(r => V(r, "ScheduleId")).ToDictionary(g => g.Key, g => g.Select(r => V(r, "TeacherId")).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
        var roomsBySchedule = p["ScheduleRooms"].GroupBy(r => V(r, "ScheduleId")).ToDictionary(g => g.Key, g => g.Select(r => V(r, "RoomId")).Order(StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);

        string GroupName(string gid) => groups.TryGetValue(gid, out var gr) ? (V(gr, "ShortName").Length > 0 ? V(gr, "ShortName") : V(gr, "FullName")) : (gid.Length > 0 ? gid : "неизв. группа");
        string SubjectName(string sid) => subjects.TryGetValue(sid, out var sr) ? (V(sr, "ShortName").Length > 0 ? V(sr, "ShortName") : V(sr, "FullName")) : (sid.Length > 0 ? sid : "неизв. дисциплина");
        string TeacherName(string tid) => teachers.TryGetValue(tid, out var tr) ? (V(tr, "DisplayName").Length > 0 ? V(tr, "DisplayName") : V(tr, "LastName")) : tid;
        string RoomName(string rid) => rooms.TryGetValue(rid, out var rr) ? (V(rr, "OriginalName").Length > 0 ? V(rr, "OriginalName") : V(rr, "RoomNumber")) : rid;
        string DayRu(string d) => d switch { "MONDAY" => "Пн", "TUESDAY" => "Вт", "WEDNESDAY" => "Ср", "THURSDAY" => "Чт", "FRIDAY" => "Пт", "SATURDAY" => "Сб", _ => d };
        string WeekRu(string w) => w switch { "NUMERATOR" => "числитель", "DENOMINATOR" => "знаменатель", "BOTH" => "обе недели", _ => w };
        string SlotLabel(Dictionary<string, string> r) => $"{DayRu(V(r, "DayOfWeek"))}, {V(r, "PairNumber")} пара ({WeekRu(V(r, "WeekType"))})";
        string LessonBrief(Dictionary<string, string> r) => $"{GroupName(V(r, "GroupId"))} — «{SubjectName(V(r, "SubjectId"))}» ({SlotLabel(r)})";

        foreach (var (r, index) in schedule.Select((row, i) => (row, i)))
        {
            var line = index + 2;
            var day = V(r, "DayOfWeek"); var pair = V(r, "PairNumber");
            if (!Days.Contains(day)) Error("DAY", $"Недопустимый день недели ({day}).", "Schedule", line);
            if (V(r, "WeekType") is not ("NUMERATOR" or "DENOMINATOR" or "BOTH")) Error("WEEK", "Чётность недели должна быть «Обе недели», «Числитель» или «Знаменатель».", "Schedule", line);
            if (!int.TryParse(pair, out var pairNumber) || pairNumber is < 0 or > 5) Error("PAIR", "Номер пары должен быть от 0 до 5.", "Schedule", line);
            if (!TryTime(V(r, "StartTime"), out var start) || !TryTime(V(r, "EndTime"), out var end) || start >= end) Error("TIME", "Неверный интервал времени занятия (начало должно быть раньше окончания).", "Schedule", line);
            else if (!bellSlots.TryGetValue((day, pair), out var slot) || slot.Start != V(r, "StartTime") || slot.End != V(r, "EndTime")) Error("BELL_MISMATCH", $"Время занятия ({V(r, "StartTime")}–{V(r, "EndTime")}) не совпадает со справочником звонков для {DayRu(day)}, {pair} пара.", "Schedule", line);
            if (!Ref("Groups", V(r, "GroupId"))) Error("GROUP", "Не найдена учебная группа занятия.", "Schedule", line);
            if (!Ref("Subjects", V(r, "SubjectId"))) Error("SUBJECT", "Не найдена дисциплина занятия.", "Schedule", line);
            if (!Ref("LessonTypes", V(r, "LessonTypeId"))) Error("LESSON_TYPE", "Не найден тип занятия.", "Schedule", line);
            if (V(r, "SubgroupId").Length > 0 && (!subgroups.TryGetValue(V(r, "SubgroupId"), out var owner) || owner != V(r, "GroupId"))) Error("SUBGROUP", "Выбранная подгруппа не принадлежит группе занятия.", "Schedule", line);
            if (!TryBool(V(r, "IsStream"), out var isStream)) Error("STREAM_BOOL", "Признак потока должен быть «Да» или «Нет».", "Schedule", line);
            var stream = Bool(V(r, "IsStream"));
            if (subjects.TryGetValue(V(r, "SubjectId"), out var subjectRow) && TryBool(V(subjectRow, "IsStream"), out var subjectStream) && stream != subjectStream) Error("STREAM_SUBJECT", "Признак потока у занятия не совпадает с карточкой дисциплины.", "Schedule", line);
            if (stream && V(r, "StreamSessionId").Length == 0) Error("STREAM_ID", "Для потокового занятия необходимо указать ID потоковой сессии.", "Schedule", line);
            if (!stream && V(r, "StreamSessionId").Length > 0) Error("STREAM_ID", "У обычного (не потокового) занятия поле потоковой сессии должно быть пустым.", "Schedule", line);
            var ts = teachersBySchedule.GetValueOrDefault(V(r, "ScheduleId"), []);
            var rs = roomsBySchedule.GetValueOrDefault(V(r, "ScheduleId"), []);
            if (ts.Length == 0) Error("TEACHER_REQUIRED", "Для занятия должен быть назначен хотя бы один преподаватель.", "Schedule", line);
            if (ts.Length > 2) Error("MAX_TEACHERS", "На одно занятие можно назначить максимум 2 преподавателей (режим подгрупп).", "Schedule", line);
            if (stream && rs.Length > 0) Error("STREAM_ROOM", "Потоковому занятию нельзя назначать физическую аудиторию.", "Schedule", line);
            if (!stream && rs.Length == 0) Error("ROOM_REQUIRED", "Для обычного занятия нужна хотя бы одна аудитория.", "Schedule", line);
            if (!stream && rs.Length > 2) Error("MAX_ROOMS", "На одно занятие можно назначить максимум 2 аудитории (режим подгрупп).", "Schedule", line);
        }

        if (requirePublishedAt && schedule.Count == 0)
            Error("EMPTY_SCHEDULE", "Для публикации в основном расписании должно быть хотя бы одно занятие.", "Schedule");

        ValidateScheduleConflicts();
        ValidateReplacementHistory();
        return issues;

        void Error(string code, string message, string? table = null, int? row = null) => issues.Add(new(ValidationSeverity.Error, code, message, table, row));

        void ValidateScheduleConflicts()
        {
            for (var i = 0; i < schedule.Count; i++)
                for (var j = i + 1; j < schedule.Count; j++)
                {
                    var a = schedule[i]; var b = schedule[j];
                    if (V(a, "DayOfWeek") != V(b, "DayOfWeek") || V(a, "PairNumber") != V(b, "PairNumber") || !WeeksOverlap(V(a, "WeekType"), V(b, "WeekType"))) continue;
                    var aGroup = GroupName(V(a, "GroupId"));
                    var bGroup = GroupName(V(b, "GroupId"));
                    var aSubj = SubjectName(V(a, "SubjectId"));
                    var bSubj = SubjectName(V(b, "SubjectId"));
                    var sameGroup = V(a, "GroupId") == V(b, "GroupId") && (V(a, "SubgroupId").Length == 0 || V(b, "SubgroupId").Length == 0 || V(a, "SubgroupId") == V(b, "SubgroupId"));
                    if (sameGroup)
                    {
                        Error("GROUP_CONFLICT", $"Группа {aGroup} ({SlotLabel(a)}): накладка с «{bSubj}» ({WeekRu(V(b, "WeekType"))}, строка таблицы {j + 1}).", "Schedule", i + 2);
                        Error("GROUP_CONFLICT", $"Группа {bGroup} ({SlotLabel(b)}): накладка с «{aSubj}» ({WeekRu(V(a, "WeekType"))}, строка таблицы {i + 1}).", "Schedule", j + 2);
                    }
                    var aStream = Bool(V(a, "IsStream")); var bStream = Bool(V(b, "IsStream"));
                    var aTeachers = teachersBySchedule.GetValueOrDefault(V(a, "ScheduleId"), []);
                    var bTeachers = teachersBySchedule.GetValueOrDefault(V(b, "ScheduleId"), []);
                    var sameStream = aStream && bStream && V(a, "StreamSessionId") == V(b, "StreamSessionId") && V(a, "SubjectId") == V(b, "SubjectId") && aTeachers.SequenceEqual(bTeachers, StringComparer.Ordinal) && V(a, "StartTime") == V(b, "StartTime") && V(a, "EndTime") == V(b, "EndTime");
                    var sharedTeachers = !sameStream ? aTeachers.Intersect(bTeachers, StringComparer.Ordinal).Select(TeacherName).ToArray() : [];
                    if (sharedTeachers.Length > 0)
                    {
                        var tNames = string.Join(", ", sharedTeachers);
                        Error("TEACHER_CONFLICT", $"Преподаватель {tNames} занят одновременно ({SlotLabel(a)}): у {aGroup} («{aSubj}») и {bGroup} («{bSubj}», стр. {j + 1}).", "Schedule", i + 2);
                        Error("TEACHER_CONFLICT", $"Преподаватель {tNames} занят одновременно ({SlotLabel(b)}): у {bGroup} («{bSubj}») и {aGroup} («{aSubj}», стр. {i + 1}).", "Schedule", j + 2);
                    }
                    var sharedRooms = !aStream && !bStream ? roomsBySchedule.GetValueOrDefault(V(a, "ScheduleId"), []).Intersect(roomsBySchedule.GetValueOrDefault(V(b, "ScheduleId"), []), StringComparer.Ordinal).Select(RoomName).ToArray() : [];
                    if (sharedRooms.Length > 0)
                    {
                        var rNames = string.Join(", ", sharedRooms);
                        Error("ROOM_CONFLICT", $"Аудитория {rNames} занята одновременно ({SlotLabel(a)}): у {aGroup} («{aSubj}») и {bGroup} («{bSubj}», стр. {j + 1}).", "Schedule", i + 2);
                        Error("ROOM_CONFLICT", $"Аудитория {rNames} занята одновременно ({SlotLabel(b)}): у {bGroup} («{bSubj}») и {aGroup} («{aSubj}», стр. {i + 1}).", "Schedule", j + 2);
                    }
                }
        }

        void ValidateReplacementHistory()
        {
            var replacements = p["Replacements"];
            var replacementIds = replacements.Select(r => V(r, "ReplacementId")).Where(x => x.Length > 0).ToHashSet(StringComparer.Ordinal);
            var activeByRoot = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            var initialByRoot = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            var chains = replacements.GroupBy(r => V(r, "RootScheduleId"), StringComparer.Ordinal).ToArray();

            foreach (var rootGroup in chains)
            {
                var rootId = rootGroup.Key;
                if (!scheduleById.TryGetValue(rootId, out var root))
                {
                    var sample = rootGroup.First();
                    Error("ROOT_MISSING", $"Замена для группы {GroupName(V(sample, "GroupId"))} ({V(sample, "SourceDate")}, {V(sample, "SourcePairNumber")} пара) ссылается на отсутствующее основное занятие.", "Replacements", replacements.IndexOf(sample) + 2);
                    continue;
                }
                var chain = rootGroup.OrderBy(r => Number(V(r, "RevisionNumber"))).ToArray();
                var children = chain.Where(r => V(r, "PreviousReplacementId").Length > 0).GroupBy(r => V(r, "PreviousReplacementId"), StringComparer.Ordinal);
                foreach (var branch in children.Where(g => g.Count() > 1)) Error("CHAIN_BRANCH", $"История замен для «{LessonBrief(root)}» разветвляется после одной из редакций.", "Replacements");
                for (var i = 0; i < chain.Length; i++)
                {
                    var r = chain[i];
                    var expectedPrevious = i == 0 ? "" : V(chain[i - 1], "ReplacementId");
                    if (Number(V(r, "RevisionNumber")) != i + 1 || V(r, "PreviousReplacementId") != expectedPrevious) Error("CHAIN_ORDER", $"Нарушена последовательность редакций замены для «{LessonBrief(root)}».", "Replacements", replacements.IndexOf(r) + 2);
                    if (i > 0 && V(chain[i - 1], "ReplacementId").Length > 0 && !replacementIds.Contains(V(r, "PreviousReplacementId"))) Error("CHAIN_PREVIOUS", "Предыдущая версия замены не найдена.", "Replacements", replacements.IndexOf(r) + 2);
                    if (i > 0)
                    {
                        var previous = chain[i - 1];
                        var expectedDate = V(previous, "ChangeType") == "MOVE" ? V(previous, "TargetDate") : V(previous, "SourceDate");
                        var expectedPair = V(previous, "ChangeType") == "MOVE" ? V(previous, "TargetPairNumber") : V(previous, "SourcePairNumber");
                        if (V(r, "SourceDate") != expectedDate || V(r, "SourcePairNumber") != expectedPair)
                            Error("REVISION_SOURCE", $"Источник новой редакции для «{LessonBrief(root)}» должен совпадать с позицией предыдущей версии ({expectedDate}, {expectedPair} пара).", "Replacements", replacements.IndexOf(r) + 2);
                    }
                    if (!TryOffsetDateTime(V(r, "RecordedAt"))) Error("RECORDED_AT", "Поле «Дата записи» должно содержать дату и время с часовым поясом.", "Replacements", replacements.IndexOf(r) + 2);
                    ValidateReplacement(r, replacements.IndexOf(r) + 2, root, i == 0 ? null : chain[i - 1]);
                }
                if (chain.Length > 0)
                {
                    initialByRoot[rootId] = chain[0];
                    activeByRoot[rootId] = chain[^1];
                }
            }

            foreach (var (rootId, active) in activeByRoot)
            {
                var kind = V(active, "ChangeType");
                if (kind is not ("MOVE" or "CHANGE")) continue;
                if (!TryDate(V(active, "TargetDate"), out var date) || !TryDate(V(active, "SourceDate"), out _)) continue;
                var targetPair = V(active, "TargetPairNumber");
                if (string.IsNullOrWhiteSpace(targetPair) || !int.TryParse(targetPair, out var pair) || pair is < 0 or > 5) continue;
                if (!Days.Contains(Day(date))) { Error("TARGET_DAY", "Целевая дата должна приходиться на понедельник–субботу.", "Replacements"); continue; }
                if (!bellSlots.TryGetValue((Day(date), targetPair.ToString(CultureInfo.InvariantCulture)), out var targetBell)) { Error("TARGET_BELL", $"Для целевого слота ({DayRu(Day(date))}, {targetPair} пара) нет времени в расписании звонков.", "Replacements"); continue; }
                CheckEffectiveConflict(rootId, active, targetBell, blockPublication: true, V(active, "ChangeType"));
            }

            void ValidateReplacement(Dictionary<string, string> r, int line, Dictionary<string, string> root, Dictionary<string, string>? previous)
            {
                var first = previous is null;
                var kind = V(r, "ChangeType");
                if (kind is not ("CANCEL" or "CHANGE" or "MOVE")) Error("CHANGE_TYPE", "Операция замены должна быть «Замена», «Отмена» или «Перенос».", "Replacements", line);
                var hasSourceDate = TryDate(V(r, "SourceDate"), out var sourceDate);
                if (!hasSourceDate) Error("SOURCE_DATE", "Исходная дата имеет неверный формат (ожидается ГГГГ-ММ-ДД).", "Replacements", line);
                var sourcePairText = V(r, "SourcePairNumber");
                var sourcePairValid = string.IsNullOrWhiteSpace(sourcePairText)
                    || (int.TryParse(sourcePairText, out var sourcePairValue) && sourcePairValue is >= 0 and <= 5);
                if (!sourcePairValid) Error("SOURCE_PAIR", "Исходная пара должна быть пустой либо иметь значение от 0 до 5.", "Replacements", line);
                if (V(r, "GroupId") != V(root, "GroupId") || V(r, "SubgroupId") != V(root, "SubgroupId")) Error("REPLACEMENT_GROUP", "Группа и подгруппа замены должны совпадать с исходным занятием.", "Replacements", line);
                if (first)
                {
                    var parity = hasSourceDate ? WeekParity(sourceDate, m, p["WeekCalendar"]) : "";
                    if (hasSourceDate
                        && sourcePairValid
                        && Days.Contains(Day(sourceDate))
                        && V(root, "DayOfWeek") == Day(sourceDate)
                        && V(root, "PairNumber") == sourcePairText
                        && WeekApplies(V(root, "WeekType"), parity))
                    {
                    }
                    else
                    {
                        var reason = parity.Length == 0
                            ? "не задана опорная неделя (вкладка «5. Проверка и публикация» → «Параметры семестра…») или неделя исключена"
                            : $"для даты {V(r, "SourceDate")} ({WeekRu(parity)}) в основном расписании указана чётность «{WeekRu(V(root, "WeekType"))}»";
                        Error(
                            "SOURCE_NOT_FOUND",
                            $"Исходное занятие не найдено ({GroupName(V(r, "GroupId"))}, {V(r, "SourceDate")}, {sourcePairText} пара): {reason}.",
                            "Replacements",
                            line);
                    }
                }
                if (kind == "CANCEL")
                {
                    if (new[] { "TargetDate", "TargetPairNumber", "TargetSubjectId", "TargetLessonTypeId", "TargetIsStream", "TargetStreamSessionId" }.Any(key => V(r, key).Length > 0)) Error("CANCEL_TARGET", "Отмена не может содержать целевое состояние занятия.", "Replacements", line);
                    if (p["ReplacementTeachers"].Any(x => V(x, "ReplacementId") == V(r, "ReplacementId")) || p["ReplacementRooms"].Any(x => V(x, "ReplacementId") == V(r, "ReplacementId"))) Error("CANCEL_RESOURCES", "Отмена не может содержать целевых преподавателей или аудиторий.", "Replacements", line);
                    return;
                }
                if (kind is not ("CHANGE" or "MOVE")) return;
                var hasTargetDate = TryDate(V(r, "TargetDate"), out var targetDate);
                if (!hasTargetDate) Error("TARGET_DATE", "Для замены и переноса требуется корректная целевая дата.", "Replacements", line);
                var targetPairText = V(r, "TargetPairNumber");
                var targetPairValid = string.IsNullOrWhiteSpace(targetPairText)
                    || (int.TryParse(targetPairText, out var targetPairValue) && targetPairValue is >= 0 and <= 5);
                if (!targetPairValid) Error("TARGET_PAIR", "Целевая пара должна быть пустой либо иметь значение от 0 до 5.", "Replacements", line);
                if (hasTargetDate && !Days.Contains(Day(targetDate))) Error("TARGET_DAY", "Целевая дата должна приходиться на понедельник–субботу.", "Replacements", line);
                if (kind == "CHANGE" && (V(r, "TargetDate") != V(r, "SourceDate") || targetPairText != sourcePairText)) Error("CHANGE_SLOT", "Замена без переноса должна оставаться в исходных дате и паре.", "Replacements", line);
                if (kind == "MOVE")
                {
                    if (!hasTermStart || !hasTermEnd || !hasTargetDate || !hasSourceDate || targetDate < termStart || targetDate > termEnd || sourceDate < termStart || sourceDate > termEnd) Error("MOVE_TERM", "Перенос должен оставаться внутри границ текущего семестра.", "Replacements", line);
                    if (hasTargetDate && hasSourceDate && targetDate == sourceDate && targetPairText == sourcePairText) Error("MOVE_NOOP", "Перенос должен менять дату или пару; используйте операцию «Замена» для замены в том же слоте.", "Replacements", line);
                }
                if (!Ref("Subjects", V(r, "TargetSubjectId"))) Error("TARGET_SUBJECT", "Для итогового занятия требуется выбрать дисциплину.", "Replacements", line);
                if (!Ref("LessonTypes", V(r, "TargetLessonTypeId"))) Error("TARGET_LESSON_TYPE", "Для итогового занятия требуется выбрать тип занятия.", "Replacements", line);
                if (!TryBool(V(r, "TargetIsStream"), out var targetStreamValue)) Error("TARGET_STREAM_BOOL", "Поле «Итоговое потоковое» должно иметь значение «Да» или «Нет».", "Replacements", line);
                var targetIsStream = Bool(V(r, "TargetIsStream"));
                if (subjects.TryGetValue(V(r, "TargetSubjectId"), out var targetSubject) && TryBool(V(targetSubject, "IsStream"), out var subjectIsStream) && targetIsStream != subjectIsStream) Error("TARGET_STREAM_SUBJECT", "Признак потока в замене не совпадает с признаком итоговой дисциплины.", "Replacements", line);
                var repTeachers = p["ReplacementTeachers"].Where(x => V(x, "ReplacementId") == V(r, "ReplacementId")).Select(x => V(x, "TeacherId")).Order(StringComparer.Ordinal).ToArray();
                var repRooms = p["ReplacementRooms"].Where(x => V(x, "ReplacementId") == V(r, "ReplacementId")).Select(x => V(x, "RoomId")).Order(StringComparer.Ordinal).ToArray();
                if (repTeachers.Length == 0) Error("TARGET_TEACHER", "Для итогового занятия нужен хотя бы один преподаватель.", "Replacements", line);
                if (repTeachers.Length > 2) Error("MAX_TEACHERS", "На одну замену можно назначить максимум 2 преподавателей (режим подгрупп).", "Replacements", line);
                if (targetIsStream && (repRooms.Length > 0 || V(r, "TargetStreamSessionId").Length == 0)) Error("TARGET_STREAM", "Потоковая замена требует код потока и не может иметь аудиторию.", "Replacements", line);
                if (!targetIsStream && (repRooms.Length == 0 || V(r, "TargetStreamSessionId").Length > 0)) Error("TARGET_ROOM", "Очной замене требуется аудитория и пустой код итогового потока.", "Replacements", line);
                if (!targetIsStream && repRooms.Length > 2) Error("MAX_ROOMS", "На одну замену можно назначить максимум 2 аудитории (режим подгрупп).", "Replacements", line);
                if (hasTargetDate && !string.IsNullOrWhiteSpace(targetPairText) && int.TryParse(targetPairText, out var parsedTargetPair) && parsedTargetPair >= 0 && !bellSlots.ContainsKey((Day(targetDate), targetPairText)) ) Error("TARGET_BELL", "Для целевой даты/пары отсутствует слот в расписании звонков.", "Replacements", line);

                if (kind == "CHANGE" && repTeachers.Length > 0)
                {
                    var prevSubject = previous is null ? V(root, "SubjectId") : V(previous, "TargetSubjectId");
                    var prevLessonType = previous is null ? V(root, "LessonTypeId") : V(previous, "TargetLessonTypeId");
                    var prevStream = previous is null ? Bool(V(root, "IsStream")) : Bool(V(previous, "TargetIsStream"));
                    var prevStreamId = previous is null ? V(root, "StreamSessionId") : V(previous, "TargetStreamSessionId");
                    var prevTeachers = previous is null
                        ? teachersBySchedule.GetValueOrDefault(V(root, "ScheduleId"), [])
                        : p["ReplacementTeachers"].Where(x => V(x, "ReplacementId") == V(previous, "ReplacementId")).Select(x => V(x, "TeacherId")).Order(StringComparer.Ordinal).ToArray();
                    var prevRooms = previous is null
                        ? roomsBySchedule.GetValueOrDefault(V(root, "ScheduleId"), [])
                        : p["ReplacementRooms"].Where(x => V(x, "ReplacementId") == V(previous, "ReplacementId")).Select(x => V(x, "RoomId")).Order(StringComparer.Ordinal).ToArray();

                    if (V(r, "TargetSubjectId") == prevSubject
                        && V(r, "TargetLessonTypeId") == prevLessonType
                        && targetIsStream == prevStream
                        && (!targetIsStream || V(r, "TargetStreamSessionId") == prevStreamId)
                        && repTeachers.SequenceEqual(prevTeachers, StringComparer.Ordinal)
                        && (targetIsStream || repRooms.SequenceEqual(prevRooms, StringComparer.Ordinal)))
                    {
                        Error("CHANGE_NOOP", $"Замена для {GroupName(V(r, "GroupId"))} ({sourcePairText} пара) полностью повторяет текущее занятие — выберите другого преподавателя, аудиторию или дисциплину.", "Replacements", line);
                    }
                }
            }

            void CheckEffectiveConflict(string rootId, Dictionary<string, string> moving, (string Start, string End) targetBell, bool blockPublication, string changeType)
            {
                var date = DateOnly.ParseExact(V(moving, "TargetDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var pairText = V(moving, "TargetPairNumber");
                var group = V(moving, "GroupId"); var subgroup = V(moving, "SubgroupId");
                var teachers = p["ReplacementTeachers"].Where(x => V(x, "ReplacementId") == V(moving, "ReplacementId")).Select(x => V(x, "TeacherId")).Order(StringComparer.Ordinal).ToArray();
                var rooms = p["ReplacementRooms"].Where(x => V(x, "ReplacementId") == V(moving, "ReplacementId")).Select(x => V(x, "RoomId")).Order(StringComparer.Ordinal).ToArray();
                var isStream = Bool(V(moving, "TargetIsStream"));
                var movingMerge = ExtractMergeTag(V(moving, "Comment"));
                var candidates = new List<(string Root, string Group, string Subgroup, string Pair, string Subject, string[] Teachers, string[] Rooms, bool Stream, string StreamId, string MergeTag, string Start, string End)>();

                foreach (var baseRow in schedule)
                {
                    if (V(baseRow, "DayOfWeek") != Day(date) || V(baseRow, "PairNumber") != pairText || !WeekApplies(V(baseRow, "WeekType"), WeekParity(date, m, p["WeekCalendar"]))) continue;
                    var id = V(baseRow, "ScheduleId");
                    if (activeByRoot.TryGetValue(id, out _) && initialByRoot.TryGetValue(id, out var initial) && V(initial, "SourceDate") == date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) && V(initial, "SourcePairNumber") == pairText) continue;
                    if (!bellSlots.TryGetValue((Day(date), pairText), out var time)) continue;
                    candidates.Add((id, V(baseRow, "GroupId"), V(baseRow, "SubgroupId"), pairText, V(baseRow, "SubjectId"), teachersBySchedule.GetValueOrDefault(id, []), roomsBySchedule.GetValueOrDefault(id, []), Bool(V(baseRow, "IsStream")), V(baseRow, "StreamSessionId"), "", time.Start, time.End));
                }
                foreach (var (otherRoot, other) in activeByRoot)
                {
                    if (otherRoot == rootId || V(other, "ChangeType") == "CANCEL" || V(other, "TargetDate") != date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) || V(other, "TargetPairNumber") != pairText) continue;
                    var otherTeachers = p["ReplacementTeachers"].Where(x => V(x, "ReplacementId") == V(other, "ReplacementId")).Select(x => V(x, "TeacherId")).Order(StringComparer.Ordinal).ToArray();
                    var otherRooms = p["ReplacementRooms"].Where(x => V(x, "ReplacementId") == V(other, "ReplacementId")).Select(x => V(x, "RoomId")).Order(StringComparer.Ordinal).ToArray();
                    candidates.Add((otherRoot, V(other, "GroupId"), V(other, "SubgroupId"), pairText, V(other, "TargetSubjectId"), otherTeachers, otherRooms, Bool(V(other, "TargetIsStream")), V(other, "TargetStreamSessionId"), ExtractMergeTag(V(other, "Comment")), targetBell.Start, targetBell.End));
                }

                var jointPeers = 0;
                foreach (var candidate in candidates)
                {
                    var groupConflict = candidate.Group == group && (candidate.Subgroup.Length == 0 || subgroup.Length == 0 || candidate.Subgroup == subgroup);
                    var commonStream = isStream && candidate.Stream && V(moving, "TargetStreamSessionId") == candidate.StreamId && V(moving, "TargetSubjectId") == candidate.Subject && candidate.Start == targetBell.Start && candidate.End == targetBell.End && candidate.Teachers.SequenceEqual(teachers, StringComparer.Ordinal);
                    var commonJoint = !groupConflict && !isStream && !candidate.Stream
                        && movingMerge.Length > 0 && movingMerge == candidate.MergeTag
                        && V(moving, "TargetSubjectId") == candidate.Subject
                        && candidate.Teachers.SequenceEqual(teachers, StringComparer.Ordinal)
                        && candidate.Rooms.SequenceEqual(rooms, StringComparer.Ordinal)
                        && ++jointPeers <= 1;
                    if (commonJoint)
                    {
                        if (string.Compare(rootId, candidate.Root, StringComparison.Ordinal) < 0)
                        {
                            issues.Add(new(
                                ValidationSeverity.Warning,
                                "JOINT_2_GROUPS",
                                $"Совмещённая замена для 2 групп ({GroupName(group)} и {GroupName(candidate.Group)}, {date:dd.MM.yyyy}, {pairText} пара): до 2 преподавателей / 2 аудиторий.",
                                "Replacements",
                                p["Replacements"].IndexOf(moving) + 2));
                        }

                        continue;
                    }

                    var teacherConflict = !commonStream && candidate.Teachers.Intersect(teachers, StringComparer.Ordinal).Any();
                    var roomConflict = !isStream && candidate.Rooms.Intersect(rooms, StringComparer.Ordinal).Any();
                    if (groupConflict || teacherConflict || roomConflict)
                    {
                        var severity = blockPublication ? ValidationSeverity.Error : ValidationSeverity.Warning;
                        var eventName = blockPublication ? "Целевой слот переноса" : "Изменённый слот";
                        var reason = groupConflict
                            ? $"группа {GroupName(group)}"
                            : teacherConflict
                                ? $"преподаватель {string.Join(", ", candidate.Teachers.Intersect(teachers, StringComparer.Ordinal).Select(TeacherName))}"
                                : $"аудитория {string.Join(", ", candidate.Rooms.Intersect(rooms, StringComparer.Ordinal).Select(RoomName))}";
                        var message = $"{eventName} ({date:dd.MM.yyyy}, {pairText} пара) конфликтует ({reason}) с занятием «{GroupName(candidate.Group)} — {SubjectName(candidate.Subject)}». Публикация заблокирована.";
                        issues.Add(new(severity, changeType + "_TARGET_CONFLICT", message, "Replacements", p["Replacements"].IndexOf(moving) + 2));
                    }
                }
            }
        }
    }

    public static string GetWeekParity(DateOnly date, Dictionary<string, string> manifest, IReadOnlyList<Dictionary<string, string>>? calendar) => WeekParity(date, manifest, calendar);
    public static string DayName(DateOnly date) => Day(date);

    private static bool WeeksOverlap(string a, string b) => a == "BOTH" || b == "BOTH" || a == b;
    private static bool WeekApplies(string value, string parity) => parity.Length > 0 && (value == "BOTH" || value == parity);
    private static string WeekParity(DateOnly date, Dictionary<string, string> manifest, IReadOnlyList<Dictionary<string, string>>? calendar)
    {
        if (!TryDate(manifest.GetValueOrDefault("WeekAnchorDate", ""), out var anchor)) return "";
        var anchorMonday = anchor.AddDays(-(((int)anchor.DayOfWeek + 6) % 7));
        var dateMonday = date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
        var overrides = (calendar ?? []).Where(x => TryDate(x.GetValueOrDefault("WeekStartDate", ""), out _))
            .GroupBy(x => DateOnly.ParseExact(x["WeekStartDate"], "yyyy-MM-dd", CultureInfo.InvariantCulture))
            .ToDictionary(g => g.Key, g => g.First(), EqualityComparer<DateOnly>.Default);
        var current = manifest.GetValueOrDefault("AnchorWeekType", "");
        if (overrides.TryGetValue(anchorMonday, out var anchorRow) && anchorRow.GetValueOrDefault("WeekTypeOverride", "").Length > 0)
            current = anchorRow["WeekTypeOverride"];
        if (dateMonday == anchorMonday) return overrides.TryGetValue(dateMonday, out var same) && Bool(same.GetValueOrDefault("IsExcluded", "false")) ? "" : current;
        var direction = dateMonday > anchorMonday ? 1 : -1;
        for (var week = anchorMonday.AddDays(direction * 7); direction > 0 ? week <= dateMonday : week >= dateMonday; week = week.AddDays(direction * 7))
        {
            overrides.TryGetValue(week, out var row);
            if (row is not null && Bool(row.GetValueOrDefault("IsExcluded", "false")))
            {
                if (week == dateMonday) return "";
                continue;
            }
            var value = row?.GetValueOrDefault("WeekTypeOverride", "") ?? "";
            if (value.Length > 0) current = value;
            else current = current == "NUMERATOR" ? "DENOMINATOR" : "NUMERATOR";
        }
        return current;
    }
    private static string Day(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday ? "SUNDAY" : ((int)date.DayOfWeek - 1) switch { 0 => "MONDAY", 1 => "TUESDAY", 2 => "WEDNESDAY", 3 => "THURSDAY", 4 => "FRIDAY", 5 => "SATURDAY", _ => "SUNDAY" };
    private static bool TryDate(string value, out DateOnly date) => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    private static bool TryTime(string value, out TimeOnly time) => TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    private static bool TryOffsetDateTime(string value) => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _) && System.Text.RegularExpressions.Regex.IsMatch(value, "(Z|[+-][0-9]{2}:[0-9]{2})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static bool TryBool(string value, out bool result) => bool.TryParse(value, out result);
    private static bool Bool(string value) => bool.TryParse(value, out var result) && result;
    private static string ExtractMergeTag(string comment)
    {
        if (string.IsNullOrWhiteSpace(comment)) return "";
        var match = System.Text.RegularExpressions.Regex.Match(comment, @"\[Совм\.2гр:[^\]]+\]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? match.Value : "";
    }
    private static int Number(string value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : -1;
}
