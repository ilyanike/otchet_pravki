namespace PmSchedule.Desktop.Data;

/// <summary>
/// Сопоставление внутренних ключей схемы с полностью русифицированными именами файлов, листов, колонок и значений.
/// Поддерживает чтение как русифицированных, так и прежних англоязычных пакетов.
/// </summary>
internal static class PackageLocalization
{
    public const string WorkbookFileName = "Пакет_расписания.xlsx";
    public const string LegacyWorkbookFileName = "SchedulePackage.xlsx";

    private static readonly IReadOnlyDictionary<string, string> RussianTableNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Manifest"] = "Паспорт_набора",
        ["WeekCalendar"] = "Календарь_недель",
        ["BellSchedule"] = "Расписание_звонков",
        ["Groups"] = "Учебные_группы",
        ["Teachers"] = "Преподаватели",
        ["LessonTypes"] = "Типы_занятий",
        ["Subjects"] = "Дисциплины",
        ["RoomTypes"] = "Типы_помещений",
        ["Rooms"] = "Аудитории",
        ["Subgroups"] = "Подгруппы",
        ["Schedule"] = "Основное_расписание",
        ["ScheduleTeachers"] = "Преподаватели_занятий",
        ["ScheduleRooms"] = "Аудитории_занятий",
        ["Replacements"] = "Листы_замен",
        ["ReplacementTeachers"] = "Преподаватели_замен",
        ["ReplacementRooms"] = "Аудитории_замен"
    };

    private static readonly IReadOnlyDictionary<string, string> TableLookup = BuildTableLookup();

    private static readonly IReadOnlyDictionary<string, string[]> RussianTableColumns = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Manifest"] = ["Версия_схемы", "Код_набора", "Учебный_год", "Семестр", "Начало_периода", "Конец_периода", "Дата_публикации", "Опорная_дата_недели", "Тип_опорной_недели"],
        ["WeekCalendar"] = ["Понедельник_недели", "Неделя_исключена", "Ручной_тип_недели"],
        ["BellSchedule"] = ["День_недели", "Пара", "Начало", "Окончание"],
        ["Groups"] = ["Код_группы", "Название", "Краткое_название", "Курс", "Специальность", "Форма_обучения", "Активна"],
        ["Teachers"] = ["Код_преподавателя", "Фамилия", "Имя", "Отчество", "Отображаемое_ФИО", "Активен", "Примечания"],
        ["LessonTypes"] = ["Код_типа_занятия", "Название", "Активен", "Порядок", "Примечания"],
        ["Subjects"] = ["Код_дисциплины", "Название", "Краткое_название", "Шифр", "Тип_занятия", "Потоковое", "Примечания"],
        ["RoomTypes"] = ["Код_типа_помещения", "Название", "Активен", "Порядок", "Примечания"],
        ["Rooms"] = ["Код_аудитории", "Обозначение", "Номер", "Корпус", "Тип_помещения", "Описание", "Вместимость", "Активна"],
        ["Subgroups"] = ["Код_подгруппы", "Учебная_группа", "Название", "Активна"],
        ["Schedule"] = ["Код_занятия", "День_недели", "Чётность_недели", "Пара", "Начало", "Окончание", "Учебная_группа", "Подгруппа", "Дисциплина", "Тип_занятия", "Потоковое", "Код_потока", "Примечание"],
        ["ScheduleTeachers"] = ["Код_занятия", "Код_преподавателя", "Порядок"],
        ["ScheduleRooms"] = ["Код_занятия", "Код_аудитории", "Порядок"],
        ["Replacements"] = ["Код_замены", "Исходное_занятие", "Предыдущая_версия", "Редакция", "Операция", "Исходная_дата", "Исходная_пара", "Учебная_группа", "Подгруппа", "Целевая_дата", "Целевая_пара", "Итоговая_дисциплина", "Итоговый_тип_занятия", "Итоговое_потоковое", "Код_итогового_потока", "Примечание", "Дата_записи"],
        ["ReplacementTeachers"] = ["Код_замены", "Код_преподавателя", "Порядок"],
        ["ReplacementRooms"] = ["Код_замены", "Код_аудитории", "Порядок"]
    };

    private static readonly HashSet<string> DayColumns = new(StringComparer.Ordinal) { "DayOfWeek" };
    private static readonly HashSet<string> WeekColumns = new(StringComparer.Ordinal) { "WeekType", "AnchorWeekType", "WeekTypeOverride" };
    private static readonly HashSet<string> StudyFormColumns = new(StringComparer.Ordinal) { "StudyForm" };
    private static readonly HashSet<string> BooleanColumns = new(StringComparer.Ordinal) { "IsActive", "IsStream", "TargetIsStream", "IsExcluded" };
    private static readonly HashSet<string> ChangeTypeColumns = new(StringComparer.Ordinal) { "ChangeType" };

    public static string RussianTableName(string canonicalTable) =>
        RussianTableNames.GetValueOrDefault(canonicalTable, canonicalTable);

    public static string RussianCsvFileName(string canonicalTable) =>
        RussianTableName(canonicalTable) + ".csv";

    public static string[] ExportHeaders(string canonicalTable) =>
        RussianTableColumns.TryGetValue(canonicalTable, out var headers)
            ? headers
            : PackageSchema.Tables[canonicalTable];

    public static string? ResolveCanonicalTable(string rawName)
    {
        var key = rawName.Trim();
        return TableLookup.TryGetValue(key, out var canonical) ? canonical : null;
    }

    public static string[] ResolveHeaderMapping(string canonicalTable, IReadOnlyList<string> actualHeaders)
    {
        var canonicalHeaders = PackageSchema.Tables[canonicalTable];
        var russianHeaders = ExportHeaders(canonicalTable);

        if (actualHeaders.SequenceEqual(russianHeaders, StringComparer.Ordinal) ||
            actualHeaders.SequenceEqual(canonicalHeaders, StringComparer.Ordinal))
        {
            return canonicalHeaders;
        }

        throw new InvalidDataException(
            $"Заголовок таблицы «{RussianTableName(canonicalTable)}» не совпадает со схемой {PackageSchema.Version}. Ожидались колонки: {string.Join(';', russianHeaders)}");
    }

    public static Dictionary<string, string> ExportRecord(string canonicalTable, IReadOnlyDictionary<string, string> row)
    {
        var canonicalHeaders = PackageSchema.Tables[canonicalTable];
        var russianHeaders = ExportHeaders(canonicalTable);
        var exported = new Dictionary<string, string>(canonicalHeaders.Length, StringComparer.Ordinal);
        for (var i = 0; i < canonicalHeaders.Length; i++)
        {
            var canonicalKey = canonicalHeaders[i];
            var rawValue = row.TryGetValue(canonicalKey, out var value) ? value : "";
            exported[russianHeaders[i]] = ExportValue(canonicalKey, rawValue);
        }

        return exported;
    }

    public static string ExportValue(string canonicalColumn, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        if (DayColumns.Contains(canonicalColumn))
        {
            return ExportDay(value);
        }

        if (WeekColumns.Contains(canonicalColumn))
        {
            return ExportWeekType(value);
        }

        if (StudyFormColumns.Contains(canonicalColumn))
        {
            return string.Equals(value, "FULL_TIME", StringComparison.OrdinalIgnoreCase) ? "Очная" : value;
        }

        if (BooleanColumns.Contains(canonicalColumn))
        {
            return ExportBool(value);
        }

        if (ChangeTypeColumns.Contains(canonicalColumn))
        {
            return ExportChangeType(value);
        }

        return value;
    }

    public static string ImportValue(string canonicalColumn, string rawValue)
    {
        if (string.IsNullOrEmpty(rawValue))
        {
            return rawValue;
        }

        var trimmed = rawValue.Trim();
        if (DayColumns.Contains(canonicalColumn))
        {
            return ImportDay(trimmed, rawValue);
        }

        if (WeekColumns.Contains(canonicalColumn))
        {
            return ImportWeekType(trimmed, rawValue);
        }

        if (StudyFormColumns.Contains(canonicalColumn))
        {
            return trimmed.Equals("Очная", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Equals("FULL_TIME", StringComparison.OrdinalIgnoreCase)
                ? "FULL_TIME"
                : rawValue;
        }

        if (BooleanColumns.Contains(canonicalColumn))
        {
            return ImportBool(trimmed, rawValue);
        }

        if (ChangeTypeColumns.Contains(canonicalColumn))
        {
            return ImportChangeType(trimmed, rawValue);
        }

        return rawValue;
    }

    public static string ExportDay(string value) => value.Trim().ToUpperInvariant() switch
    {
        "MONDAY" => "Понедельник",
        "TUESDAY" => "Вторник",
        "WEDNESDAY" => "Среда",
        "THURSDAY" => "Четверг",
        "FRIDAY" => "Пятница",
        "SATURDAY" => "Суббота",
        _ => value
    };

    public static string ImportDay(string trimmed, string fallback) => trimmed.ToUpperInvariant() switch
    {
        "MONDAY" or "ПОНЕДЕЛЬНИК" or "ПН" => "MONDAY",
        "TUESDAY" or "ВТОРНИК" or "ВТ" => "TUESDAY",
        "WEDNESDAY" or "СРЕДА" or "СР" => "WEDNESDAY",
        "THURSDAY" or "ЧЕТВЕРГ" or "ЧТ" => "THURSDAY",
        "FRIDAY" or "ПЯТНИЦА" or "ПТ" => "FRIDAY",
        "SATURDAY" or "СУББОТА" or "СБ" => "SATURDAY",
        _ => fallback
    };

    public static string ExportWeekType(string value) => value.Trim().ToUpperInvariant() switch
    {
        "BOTH" => "Обе недели",
        "NUMERATOR" => "Числитель",
        "DENOMINATOR" => "Знаменатель",
        _ => value
    };

    public static string ImportWeekType(string trimmed, string fallback) => trimmed.ToUpperInvariant() switch
    {
        "BOTH" or "ОБЕ НЕДЕЛИ" or "ОБЕ" => "BOTH",
        "NUMERATOR" or "ЧИСЛИТЕЛЬ" => "NUMERATOR",
        "DENOMINATOR" or "ЗНАМЕНАТЕЛЬ" => "DENOMINATOR",
        _ => fallback
    };

    public static string ExportBool(string value)
    {
        if (string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value.Trim(), "Да", StringComparison.OrdinalIgnoreCase))
        {
            return "Да";
        }

        if (string.Equals(value.Trim(), "false", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value.Trim(), "Нет", StringComparison.OrdinalIgnoreCase))
        {
            return "Нет";
        }

        return value;
    }

    public static string ImportBool(string trimmed, string fallback)
    {
        if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Да", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Истина", StringComparison.OrdinalIgnoreCase))
        {
            return "true";
        }

        if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Нет", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Ложь", StringComparison.OrdinalIgnoreCase))
        {
            return "false";
        }

        return fallback;
    }

    public static string ExportChangeType(string value) => value.Trim().ToUpperInvariant() switch
    {
        "CHANGE" => "Замена",
        "CANCEL" => "Отмена",
        "MOVE" => "Перенос",
        _ => value
    };

    public static string ImportChangeType(string trimmed, string fallback) => trimmed.ToUpperInvariant() switch
    {
        "CHANGE" or "ЗАМЕНА" => "CHANGE",
        "CANCEL" or "ОТМЕНА" => "CANCEL",
        "MOVE" or "ПЕРЕНОС" => "MOVE",
        _ => fallback
    };

    private static Dictionary<string, string> BuildTableLookup()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (canonical, russian) in RussianTableNames)
        {
            map[canonical] = canonical;
            map[russian] = canonical;
        }

        return map;
    }
}
