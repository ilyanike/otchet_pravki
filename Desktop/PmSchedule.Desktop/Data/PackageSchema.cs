namespace PmSchedule.Desktop.Data;

internal static class PackageSchema
{
    public const string Version = "1.1";

    public static readonly IReadOnlyDictionary<string, string[]> Tables = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Manifest"] = ["SchemaVersion", "DatasetId", "AcademicYear", "Semester", "TermStartDate", "TermEndDate", "PublishedAt", "WeekAnchorDate", "AnchorWeekType"],
        ["WeekCalendar"] = ["WeekStartDate", "IsExcluded", "WeekTypeOverride"],
        ["BellSchedule"] = ["DayOfWeek", "PairNumber", "StartTime", "EndTime"],
        ["Groups"] = ["GroupId", "FullName", "ShortName", "Course", "Specialty", "StudyForm", "IsActive"],
        ["Teachers"] = ["TeacherId", "LastName", "FirstName", "MiddleName", "DisplayName", "IsActive", "Notes"],
        ["LessonTypes"] = ["LessonTypeId", "Name", "IsActive", "Sequence", "Notes"],
        ["Subjects"] = ["SubjectId", "FullName", "ShortName", "Code", "LessonTypeId", "IsStream", "Notes"],
        ["RoomTypes"] = ["RoomTypeId", "Name", "IsActive", "Sequence", "Notes"],
        ["Rooms"] = ["RoomId", "OriginalName", "RoomNumber", "Building", "RoomTypeId", "Description", "Capacity", "IsActive"],
        ["Subgroups"] = ["SubgroupId", "GroupId", "Name", "IsActive"],
        ["Schedule"] = ["ScheduleId", "DayOfWeek", "WeekType", "PairNumber", "StartTime", "EndTime", "GroupId", "SubgroupId", "SubjectId", "LessonTypeId", "IsStream", "StreamSessionId", "Comment"],
        ["ScheduleTeachers"] = ["ScheduleId", "TeacherId", "Sequence"],
        ["ScheduleRooms"] = ["ScheduleId", "RoomId", "Sequence"],
        ["Replacements"] = ["ReplacementId", "RootScheduleId", "PreviousReplacementId", "RevisionNumber", "ChangeType", "SourceDate", "SourcePairNumber", "GroupId", "SubgroupId", "TargetDate", "TargetPairNumber", "TargetSubjectId", "TargetLessonTypeId", "TargetIsStream", "TargetStreamSessionId", "Comment", "RecordedAt"],
        ["ReplacementTeachers"] = ["ReplacementId", "TeacherId", "Sequence"],
        ["ReplacementRooms"] = ["ReplacementId", "RoomId", "Sequence"]
    };

    public static Dictionary<string, List<Dictionary<string, string>>> EmptyPackage()
    {
        var result = Tables.ToDictionary(x => x.Key, _ => new List<Dictionary<string, string>>(), StringComparer.Ordinal);
        var manifest = Tables["Manifest"].ToDictionary(x => x, _ => "", StringComparer.Ordinal);
        manifest["SchemaVersion"] = Version;
        manifest["DatasetId"] = Guid.NewGuid().ToString("D");
        result["Manifest"].Add(manifest);
        var lessonTypes = new[] { "Лекция", "Практическое занятие", "Лабораторная работа", "Семинар", "Консультация", "Другое" };
        result["LessonTypes"] = lessonTypes.Select((name, i) => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LessonTypeId"] = Guid.NewGuid().ToString("D"), ["Name"] = name, ["IsActive"] = "true", ["Sequence"] = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), ["Notes"] = ""
        }).ToList();
        var roomTypes = new[] { "Обычная учебная аудитория", "Специализированное помещение", "Спортивный зал", "Компьютерный класс", "Другое" };
        result["RoomTypes"] = roomTypes.Select((name, i) => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RoomTypeId"] = Guid.NewGuid().ToString("D"), ["Name"] = name, ["IsActive"] = "true", ["Sequence"] = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), ["Notes"] = ""
        }).ToList();
        return result;
    }
}
