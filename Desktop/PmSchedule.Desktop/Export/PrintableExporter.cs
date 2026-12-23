using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using PmSchedule.Desktop.Data;

namespace PmSchedule.Desktop.Export;

/// <summary>
/// Экспорт печатных форм (основного расписания и листа замен) в XLSX.
/// </summary>
internal static class PrintableExporter
{
    private static readonly (string Code, string Title)[] Days =
    [
        ("MONDAY", "Понедельник"),
        ("TUESDAY", "Вторник"),
        ("WEDNESDAY", "Среда"),
        ("THURSDAY", "Четверг"),
        ("FRIDAY", "Пятница"),
        ("SATURDAY", "Суббота")
    ];

    public static void ExportWeeklyScheduleXlsx(string path, Dictionary<string, List<Dictionary<string, string>>> package, string? groupIdFilter = null)
    {
        var groups = package["Groups"]
            .Where(g => string.IsNullOrWhiteSpace(groupIdFilter) || V(g, "GroupId") == groupIdFilter)
            .OrderBy(g => V(g, "ShortName"), StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (groups.Count == 0)
        {
            throw new InvalidOperationException("Нет групп для печати расписания.");
        }

        var subjects = package["Subjects"].ToDictionary(x => V(x, "SubjectId"), StringComparer.Ordinal);
        var teachers = package["Teachers"].ToDictionary(x => V(x, "TeacherId"), StringComparer.Ordinal);
        var rooms = package["Rooms"].ToDictionary(x => V(x, "RoomId"), StringComparer.Ordinal);
        var subgroups = package["Subgroups"].ToDictionary(x => V(x, "SubgroupId"), StringComparer.Ordinal);
        var lessonTypes = package["LessonTypes"].ToDictionary(x => V(x, "LessonTypeId"), StringComparer.Ordinal);
        var bells = package["BellSchedule"].ToDictionary(x => (V(x, "DayOfWeek"), V(x, "PairNumber")));
        var stMap = package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var srMap = package["ScheduleRooms"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);

        var rows = new List<string[]>();
        var manifest = package["Manifest"].FirstOrDefault();
        var title = manifest is null || string.IsNullOrWhiteSpace(V(manifest, "AcademicYear"))
            ? "Расписание учебных занятий"
            : $"Расписание учебных занятий ({V(manifest, "AcademicYear")}, семестр {V(manifest, "Semester")})";
        rows.Add([title]);

        var header = new List<string> { "День недели", "Пара", "Время звонков" };
        header.AddRange(groups.Select(g => V(g, "ShortName").Length > 0 ? V(g, "ShortName") : V(g, "FullName")));
        rows.Add([.. header]);

        foreach (var (dayCode, dayTitle) in Days)
        {
            for (var pair = 0; pair <= 5; pair++)
            {
                var pairStr = pair.ToString(CultureInfo.InvariantCulture);
                var hasPairLessons = package["Schedule"].Any(s => V(s, "DayOfWeek") == dayCode && V(s, "PairNumber") == pairStr);
                if (pair is 0 or 5 && !hasPairLessons)
                {
                    continue;
                }

                var bellTime = bells.TryGetValue((dayCode, pairStr), out var b)
                    ? $"{V(b, "StartTime")}-{V(b, "EndTime")}"
                    : "";
                var line = new List<string> { dayTitle, pairStr, bellTime };
                foreach (var g in groups)
                {
                    var gid = V(g, "GroupId");
                    var lessons = package["Schedule"]
                        .Where(s => V(s, "GroupId") == gid && V(s, "DayOfWeek") == dayCode && V(s, "PairNumber") == pairStr)
                        .OrderBy(s => V(s, "WeekType"), StringComparer.Ordinal)
                        .ThenBy(s => V(s, "SubgroupId"), StringComparer.Ordinal)
                        .Select(s => FormatLesson(s, subjects, teachers, rooms, subgroups, lessonTypes, stMap, srMap))
                        .ToArray();
                    line.Add(string.Join("\n", lessons));
                }

                rows.Add([.. line]);
            }
        }

        WriteSingleSheetWorkbook(path, "Расписание", rows);
    }

    public static void ExportDailyReplacementsXlsx(string path, DateOnly date, Dictionary<string, List<Dictionary<string, string>>> package)
    {
        var dateIso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var ruCulture = CultureInfo.GetCultureInfo("ru-RU");
        var dateHeading = $"Изменение в расписании занятий на {date.ToString("dddd dd.MM.yyyy", ruCulture)} г.";

        var groups = package["Groups"].ToDictionary(x => V(x, "GroupId"), StringComparer.Ordinal);
        var subjects = package["Subjects"].ToDictionary(x => V(x, "SubjectId"), StringComparer.Ordinal);
        var teachers = package["Teachers"].ToDictionary(x => V(x, "TeacherId"), StringComparer.Ordinal);
        var rooms = package["Rooms"].ToDictionary(x => V(x, "RoomId"), StringComparer.Ordinal);
        var sched = package["Schedule"].ToDictionary(x => V(x, "ScheduleId"), StringComparer.Ordinal);
        var rtMap = package["ReplacementTeachers"]
            .GroupBy(x => V(x, "ReplacementId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var rrMap = package["ReplacementRooms"]
            .GroupBy(x => V(x, "ReplacementId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);
        var stMap = package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);

        var rows = new List<string[]>
        {
            new[] { dateHeading },
            new[] { "ГРУППА", "ПАРА", "ВМЕСТО", "ЗАМЕНА", "кабинет" }
        };

        var activeChains = package["Replacements"]
            .GroupBy(r => V(r, "RootScheduleId"), StringComparer.Ordinal)
            .Select(g => g.OrderBy(r => Int(V(r, "RevisionNumber"))).Last())
            .Where(r => V(r, "SourceDate") == dateIso || V(r, "TargetDate") == dateIso)
            .OrderBy(r => groups.TryGetValue(V(r, "GroupId"), out var grp) ? V(grp, "ShortName") : V(r, "GroupId"), StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => Int(V(r, "ChangeType") == "MOVE" && V(r, "TargetDate") == dateIso ? V(r, "TargetPairNumber") : V(r, "SourcePairNumber")))
            .ToList();

        var lastGroup = "";
        foreach (var r in activeChains)
        {
            var gid = V(r, "GroupId");
            var groupName = groups.TryGetValue(gid, out var grp)
                ? (V(grp, "ShortName").Length > 0 ? V(grp, "ShortName") : V(grp, "FullName"))
                : gid;
            var displayGroup = groupName == lastGroup ? "" : groupName;
            lastGroup = groupName;

            var kind = V(r, "ChangeType");
            var pair = kind == "MOVE" && V(r, "TargetDate") == dateIso ? V(r, "TargetPairNumber") : V(r, "SourcePairNumber");
            var rootId = V(r, "RootScheduleId");
            var instead = "—";
            if (sched.TryGetValue(rootId, out var baseRow))
            {
                var baseSubj = subjects.TryGetValue(V(baseRow, "SubjectId"), out var bs) ? V(bs, "ShortName") : "";
                var baseTeach = string.Join(" ", stMap.GetValueOrDefault(rootId, []).Select(tid => teachers.TryGetValue(tid, out var t) ? V(t, "DisplayName") : tid));
                instead = $"{baseSubj} {baseTeach}".Trim();
            }

            string replacementText;
            string roomText;
            if (kind == "CANCEL")
            {
                replacementText = "нет";
                roomText = "";
            }
            else if (kind == "MOVE" && V(r, "SourceDate") == dateIso && V(r, "TargetDate") != dateIso)
            {
                replacementText = $"нет (перенесено на {V(r, "TargetDate")}, {V(r, "TargetPairNumber")} пара)";
                roomText = "";
            }
            else
            {
                var repId = V(r, "ReplacementId");
                var tSubj = subjects.TryGetValue(V(r, "TargetSubjectId"), out var ts) ? V(ts, "ShortName") : "";
                var tTeach = string.Join(" ", rtMap.GetValueOrDefault(repId, []).Select(tid => teachers.TryGetValue(tid, out var t) ? V(t, "DisplayName") : tid));
                replacementText = $"{tSubj} ({tTeach})".Trim();
                if (V(r, "TargetIsStream") == "true")
                {
                    replacementText += " лекция";
                    roomText = "поток";
                }
                else
                {
                    roomText = string.Join(", ", rrMap.GetValueOrDefault(repId, []).Select(rid => rooms.TryGetValue(rid, out var rm) ? V(rm, "OriginalName") : rid));
                }
            }

            rows.Add([displayGroup, pair, instead, replacementText, roomText]);
        }

        WriteSingleSheetWorkbook(path, "Замены", rows);
    }

    private static string FormatLesson(
        Dictionary<string, string> s,
        Dictionary<string, Dictionary<string, string>> subjects,
        Dictionary<string, Dictionary<string, string>> teachers,
        Dictionary<string, Dictionary<string, string>> rooms,
        Dictionary<string, Dictionary<string, string>> subgroups,
        Dictionary<string, Dictionary<string, string>> lessonTypes,
        Dictionary<string, List<string>> stMap,
        Dictionary<string, List<string>> srMap)
    {
        var sid = V(s, "ScheduleId");
        var week = V(s, "WeekType") switch
        {
            "NUMERATOR" => "[Ч] ",
            "DENOMINATOR" => "[З] ",
            _ => ""
        };
        var sub = subgroups.TryGetValue(V(s, "SubgroupId"), out var sg) ? $"({V(sg, "Name")}) " : "";
        var subj = subjects.TryGetValue(V(s, "SubjectId"), out var sb)
            ? (V(sb, "ShortName").Length > 0 ? V(sb, "ShortName") : V(sb, "FullName"))
            : "";
        var lType = V(s, "IsStream") == "true"
            ? "лекция поток"
            : (lessonTypes.TryGetValue(V(s, "LessonTypeId"), out var lt) && V(lt, "Name") != "Другое" ? V(lt, "Name") : "");
        var tList = string.Join(" ", stMap.GetValueOrDefault(sid, []).Select(tid => teachers.TryGetValue(tid, out var t) ? V(t, "DisplayName") : tid));
        var rList = string.Join(", ", srMap.GetValueOrDefault(sid, []).Select(rid => rooms.TryGetValue(rid, out var r) ? V(r, "OriginalName") : rid));
        return string.Join(" ", new[] { week + sub + subj, lType, tList, rList }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
    }

    private static void WriteSingleSheetWorkbook(string path, string sheetName, List<string[]> rows)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        OpenXmlHelpers.WriteXml(archive, "[Content_Types].xml", new XDocument(
            new XElement(
                OpenXmlHelpers.ContentTypesNs + "Types",
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Default",
                    new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Default",
                    new XAttribute("Extension", "xml"),
                    new XAttribute("ContentType", "application/xml")),
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/workbook.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/styles.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")),
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/worksheets/sheet1.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")))));

        OpenXmlHelpers.WriteXml(archive, "_rels/.rels", new XDocument(
            new XElement(
                OpenXmlHelpers.PackageRelNs + "Relationships",
                new XElement(
                    OpenXmlHelpers.PackageRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                    new XAttribute("Target", "xl/workbook.xml")))));

        OpenXmlHelpers.WriteXml(archive, "xl/workbook.xml", new XDocument(
            new XElement(
                OpenXmlHelpers.MainNs + "workbook",
                new XAttribute(XNamespace.Xmlns + "r", OpenXmlHelpers.RelNs),
                new XElement(
                    OpenXmlHelpers.MainNs + "sheets",
                    new XElement(
                        OpenXmlHelpers.MainNs + "sheet",
                        new XAttribute("name", sheetName),
                        new XAttribute("sheetId", 1),
                        new XAttribute(OpenXmlHelpers.RelNs + "id", "rId1"))))));

        OpenXmlHelpers.WriteXml(archive, "xl/_rels/workbook.xml.rels", new XDocument(
            new XElement(
                OpenXmlHelpers.PackageRelNs + "Relationships",
                new XElement(
                    OpenXmlHelpers.PackageRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                    new XAttribute("Target", "worksheets/sheet1.xml")),
                new XElement(
                    OpenXmlHelpers.PackageRelNs + "Relationship",
                    new XAttribute("Id", "rId2"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),
                    new XAttribute("Target", "styles.xml")))));

        OpenXmlHelpers.WriteXml(archive, "xl/styles.xml", BuildStylesXml());

        var sheetData = new XElement(OpenXmlHelpers.MainNs + "sheetData");
        for (var r = 0; r < rows.Count; r++)
        {
            var styleIdx = r == 0 ? 1 : r == 1 ? 2 : 3;
            var rowEl = new XElement(OpenXmlHelpers.MainNs + "row", new XAttribute("r", r + 1));
            for (var c = 0; c < rows[r].Length; c++)
            {
                rowEl.Add(new XElement(
                    OpenXmlHelpers.MainNs + "c",
                    new XAttribute("r", OpenXmlHelpers.ColumnName(c) + (r + 1)),
                    new XAttribute("t", "inlineStr"),
                    new XAttribute("s", styleIdx),
                    new XElement(
                        OpenXmlHelpers.MainNs + "is",
                        new XElement(
                            OpenXmlHelpers.MainNs + "t",
                            new XAttribute(XNamespace.Xml + "space", "preserve"),
                            rows[r][c]))));
            }

            sheetData.Add(rowEl);
        }

        OpenXmlHelpers.WriteXml(archive, "xl/worksheets/sheet1.xml", new XDocument(new XElement(OpenXmlHelpers.MainNs + "worksheet", sheetData)));
    }

    private static XDocument BuildStylesXml() => new(
        new XElement(
            OpenXmlHelpers.MainNs + "styleSheet",
            new XElement(
                OpenXmlHelpers.MainNs + "fonts",
                new XElement(OpenXmlHelpers.MainNs + "font", new XElement(OpenXmlHelpers.MainNs + "sz", new XAttribute("val", 10)), new XElement(OpenXmlHelpers.MainNs + "name", new XAttribute("val", "Calibri"))),
                new XElement(OpenXmlHelpers.MainNs + "font", new XElement(OpenXmlHelpers.MainNs + "b"), new XElement(OpenXmlHelpers.MainNs + "sz", new XAttribute("val", 12)), new XElement(OpenXmlHelpers.MainNs + "name", new XAttribute("val", "Calibri"))),
                new XElement(OpenXmlHelpers.MainNs + "font", new XElement(OpenXmlHelpers.MainNs + "b"), new XElement(OpenXmlHelpers.MainNs + "sz", new XAttribute("val", 10)), new XElement(OpenXmlHelpers.MainNs + "name", new XAttribute("val", "Calibri")))),
            new XElement(
                OpenXmlHelpers.MainNs + "fills",
                new XElement(OpenXmlHelpers.MainNs + "fill", new XElement(OpenXmlHelpers.MainNs + "patternFill", new XAttribute("patternType", "none"))),
                new XElement(OpenXmlHelpers.MainNs + "fill", new XElement(OpenXmlHelpers.MainNs + "patternFill", new XAttribute("patternType", "gray125"))),
                new XElement(OpenXmlHelpers.MainNs + "fill", new XElement(OpenXmlHelpers.MainNs + "patternFill", new XAttribute("patternType", "solid"), new XElement(OpenXmlHelpers.MainNs + "fgColor", new XAttribute("rgb", "FFEAEFF5"))))),
            new XElement(
                OpenXmlHelpers.MainNs + "borders",
                new XElement(OpenXmlHelpers.MainNs + "border", new XElement(OpenXmlHelpers.MainNs + "left"), new XElement(OpenXmlHelpers.MainNs + "right"), new XElement(OpenXmlHelpers.MainNs + "top"), new XElement(OpenXmlHelpers.MainNs + "bottom")),
                new XElement(
                    OpenXmlHelpers.MainNs + "border",
                    new XElement(OpenXmlHelpers.MainNs + "left", new XAttribute("style", "thin")),
                    new XElement(OpenXmlHelpers.MainNs + "right", new XAttribute("style", "thin")),
                    new XElement(OpenXmlHelpers.MainNs + "top", new XAttribute("style", "thin")),
                    new XElement(OpenXmlHelpers.MainNs + "bottom", new XAttribute("style", "thin")))),
            new XElement(
                OpenXmlHelpers.MainNs + "cellStyleXfs",
                new XElement(OpenXmlHelpers.MainNs + "xf", new XAttribute("numFmtId", 0), new XAttribute("fontId", 0), new XAttribute("fillId", 0), new XAttribute("borderId", 0))),
            new XElement(
                OpenXmlHelpers.MainNs + "cellXfs",
                new XElement(OpenXmlHelpers.MainNs + "xf", new XAttribute("numFmtId", 0), new XAttribute("fontId", 0), new XAttribute("fillId", 0), new XAttribute("borderId", 0), new XAttribute("xfId", 0)),
                new XElement(OpenXmlHelpers.MainNs + "xf", new XAttribute("numFmtId", 0), new XAttribute("fontId", 1), new XAttribute("fillId", 0), new XAttribute("borderId", 0), new XAttribute("xfId", 0)),
                new XElement(
                    OpenXmlHelpers.MainNs + "xf",
                    new XAttribute("numFmtId", 0),
                    new XAttribute("fontId", 2),
                    new XAttribute("fillId", 2),
                    new XAttribute("borderId", 1),
                    new XAttribute("xfId", 0),
                    new XElement(OpenXmlHelpers.MainNs + "alignment", new XAttribute("wrapText", 1), new XAttribute("vertical", "center"))),
                new XElement(
                    OpenXmlHelpers.MainNs + "xf",
                    new XAttribute("numFmtId", 0),
                    new XAttribute("fontId", 0),
                    new XAttribute("fillId", 0),
                    new XAttribute("borderId", 1),
                    new XAttribute("xfId", 0),
                    new XElement(OpenXmlHelpers.MainNs + "alignment", new XAttribute("wrapText", 1), new XAttribute("vertical", "top"))))));

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();

    private static int Int(string v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
