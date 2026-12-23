using System.Globalization;

namespace PmSchedule.Desktop.Data;

internal sealed record ResourceSlotStatus(
    string ResourceId,
    string DisplayName,
    string ExtraInfo,
    bool IsBusy,
    string BusyDetails);

internal sealed record SlotOccupancySnapshot(
    string DateIso,
    string DayOfWeek,
    string WeekParity,
    IReadOnlyDictionary<string, string> BusyTeachers,
    IReadOnlyDictionary<string, string> BusyRooms,
    IReadOnlyDictionary<string, string> BusyGroups,
    IReadOnlyList<ResourceSlotStatus> Teachers,
    IReadOnlyList<ResourceSlotStatus> Rooms,
    IReadOnlyList<ResourceSlotStatus> Groups);

internal sealed record AdjacentTeacherRecommendation(
    string TeacherId,
    string TeacherName,
    string AdjacentGroupsLabel,
    bool IsBusyAtTargetSlot,
    string BusyDetails);

internal sealed record AdjacentGroupLessonCandidate(
    string RootScheduleId,
    string PreviousReplacementId,
    int NextRevision,
    string GroupId,
    string GroupName,
    string SubgroupId,
    string PairNumber,
    string TeacherLabel,
    bool SameSlotAsPrimary,
    string DisplayLabel)
{
    public override string ToString() => DisplayLabel;
}

internal sealed record AdjacentRecommendationsSnapshot(
    IReadOnlyList<AdjacentTeacherRecommendation> RecommendedTeachers,
    IReadOnlyList<AdjacentGroupLessonCandidate> AdjacentLessons);

/// <summary>
/// Расчёт фактической занятости преподавателей, аудиторий и групп
/// на конкретную дату и пару с учётом основного расписания и листа замен.
/// </summary>
internal static class AvailabilityService
{
    public static SlotOccupancySnapshot GetDatePairOccupancy(
        Dictionary<string, List<Dictionary<string, string>>> package,
        DateOnly date,
        string pairNumber,
        string? excludeRootScheduleId = null)
    {
        var dateIso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var day = PackageValidator.DayName(date);
        var manifest = package["Manifest"].FirstOrDefault() ?? new Dictionary<string, string>();
        var parity = PackageValidator.GetWeekParity(date, manifest, package["WeekCalendar"]);

        var groups = package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subjects = package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var teachersById = package["Teachers"].ToDictionary(x => V(x, "TeacherId"), x => V(x, "DisplayName"), StringComparer.Ordinal);
        var roomsById = package["Rooms"].ToDictionary(x => V(x, "RoomId"), x => V(x, "OriginalName"), StringComparer.Ordinal);

        var stMap = package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var srMap = package["ScheduleRooms"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);
        var rtMap = package["ReplacementTeachers"]
            .GroupBy(x => V(x, "ReplacementId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var rrMap = package["ReplacementRooms"]
            .GroupBy(x => V(x, "ReplacementId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);

        var chains = package["Replacements"]
            .GroupBy(x => V(x, "RootScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(r => Int(V(r, "RevisionNumber"))).ToList(), StringComparer.Ordinal);

        var busyTeachers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var busyRooms = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var busyGroups = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        void AddBusy(Dictionary<string, List<string>> map, string key, string info)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            if (!map.TryGetValue(key, out var list))
            {
                list = [];
                map[key] = list;
            }

            if (!list.Contains(info, StringComparer.Ordinal))
            {
                list.Add(info);
            }
        }

        if (!string.IsNullOrEmpty(parity))
        {
            foreach (var s in package["Schedule"])
            {
                var sid = V(s, "ScheduleId");
                if (!string.IsNullOrEmpty(excludeRootScheduleId) && sid == excludeRootScheduleId)
                {
                    continue;
                }

                if (V(s, "DayOfWeek") != day || V(s, "PairNumber") != pairNumber)
                {
                    continue;
                }

                var wk = V(s, "WeekType");
                if (wk != "BOTH" && wk != parity)
                {
                    continue;
                }

                if (chains.TryGetValue(sid, out var chain) && chain.Count > 0)
                {
                    var initial = chain[0];
                    if (V(initial, "SourceDate") == dateIso && V(initial, "SourcePairNumber") == pairNumber)
                    {
                        continue;
                    }
                }

                var gid = V(s, "GroupId");
                var gName = groups.GetValueOrDefault(gid, gid);
                var sName = subjects.GetValueOrDefault(V(s, "SubjectId"), "");
                var isStream = V(s, "IsStream") == "true";
                var tIds = stMap.GetValueOrDefault(sid, []);
                var rIds = srMap.GetValueOrDefault(sid, []);

                var roomLabel = isStream
                    ? "поток"
                    : string.Join(", ", rIds.Select(rid => roomsById.GetValueOrDefault(rid, rid)));
                var teacherLabel = string.Join(", ", tIds.Select(tid => teachersById.GetValueOrDefault(tid, tid)));
                var groupLabel = string.IsNullOrWhiteSpace(roomLabel)
                    ? $"{sName} ({teacherLabel})"
                    : $"{sName} ({teacherLabel}, {roomLabel})";
                var resourceLabel = $"{gName} — {sName}";

                AddBusy(busyGroups, gid, groupLabel);
                foreach (var tid in tIds)
                {
                    AddBusy(busyTeachers, tid, isStream ? $"{resourceLabel} (поток)" : resourceLabel);
                }

                if (!isStream)
                {
                    foreach (var rid in rIds)
                    {
                        AddBusy(busyRooms, rid, resourceLabel);
                    }
                }
            }
        }

        foreach (var (rootId, chain) in chains)
        {
            if (!string.IsNullOrEmpty(excludeRootScheduleId) && rootId == excludeRootScheduleId)
            {
                continue;
            }

            if (chain.Count == 0)
            {
                continue;
            }

            var tail = chain[^1];
            var kind = V(tail, "ChangeType");
            if (kind == "CANCEL" || V(tail, "TargetDate") != dateIso || V(tail, "TargetPairNumber") != pairNumber)
            {
                continue;
            }

            var repId = V(tail, "ReplacementId");
            var gid = V(tail, "GroupId");
            var gName = groups.GetValueOrDefault(gid, gid);
            var sName = subjects.GetValueOrDefault(V(tail, "TargetSubjectId"), "");
            var isStream = V(tail, "TargetIsStream") == "true";
            var tIds = rtMap.GetValueOrDefault(repId, []);
            var rIds = rrMap.GetValueOrDefault(repId, []);
            var tag = kind == "MOVE" ? "перенос" : "замена";

            var roomLabel = isStream
                ? "поток"
                : string.Join(", ", rIds.Select(rid => roomsById.GetValueOrDefault(rid, rid)));
            var teacherLabel = string.Join(", ", tIds.Select(tid => teachersById.GetValueOrDefault(tid, tid)));
            var groupLabel = string.IsNullOrWhiteSpace(roomLabel)
                ? $"{sName} ({teacherLabel}, {tag})"
                : $"{sName} ({teacherLabel}, {roomLabel}, {tag})";
            var resourceLabel = $"{gName} — {sName} ({tag})";

            AddBusy(busyGroups, gid, groupLabel);
            foreach (var tid in tIds)
            {
                AddBusy(busyTeachers, tid, isStream ? $"{resourceLabel} (поток)" : resourceLabel);
            }

            if (!isStream)
            {
                foreach (var rid in rIds)
                {
                    AddBusy(busyRooms, rid, resourceLabel);
                }
            }
        }

        var busyTeachersFlat = busyTeachers.ToDictionary(kv => kv.Key, kv => string.Join("; ", kv.Value), StringComparer.Ordinal);
        var busyRoomsFlat = busyRooms.ToDictionary(kv => kv.Key, kv => string.Join("; ", kv.Value), StringComparer.Ordinal);
        var busyGroupsFlat = busyGroups.ToDictionary(kv => kv.Key, kv => string.Join("; ", kv.Value), StringComparer.Ordinal);

        var teacherRows = package["Teachers"]
            .Where(t => V(t, "IsActive") != "false")
            .OrderBy(t => V(t, "DisplayName"), StringComparer.CurrentCultureIgnoreCase)
            .Select(t =>
            {
                var id = V(t, "TeacherId");
                var busy = busyTeachersFlat.TryGetValue(id, out var details);
                return new ResourceSlotStatus(id, V(t, "DisplayName"), V(t, "Notes"), busy, details ?? "");
            })
            .ToList();

        var roomTypes = package["RoomTypes"].ToDictionary(x => V(x, "RoomTypeId"), x => V(x, "Name"), StringComparer.Ordinal);
        var roomRows = package["Rooms"]
            .Where(r => V(r, "IsActive") != "false")
            .OrderBy(r => V(r, "OriginalName"), StringComparer.CurrentCultureIgnoreCase)
            .Select(r =>
            {
                var id = V(r, "RoomId");
                var busy = busyRoomsFlat.TryGetValue(id, out var details);
                var building = V(r, "Building");
                var rType = roomTypes.GetValueOrDefault(V(r, "RoomTypeId"), "");
                var extra = string.Join(" · ", new[] { building, rType }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return new ResourceSlotStatus(id, V(r, "OriginalName"), extra, busy, details ?? "");
            })
            .ToList();

        var groupRows = package["Groups"]
            .Where(g => V(g, "IsActive") != "false")
            .OrderBy(g => V(g, "ShortName"), StringComparer.CurrentCultureIgnoreCase)
            .Select(g =>
            {
                var id = V(g, "GroupId");
                var busy = busyGroupsFlat.TryGetValue(id, out var details);
                var course = V(g, "Course");
                var extra = string.IsNullOrWhiteSpace(course) ? "" : $"{course} курс";
                return new ResourceSlotStatus(id, V(g, "ShortName"), extra, busy, details ?? "");
            })
            .ToList();

        return new SlotOccupancySnapshot(
            dateIso,
            day,
            parity,
            busyTeachersFlat,
            busyRoomsFlat,
            busyGroupsFlat,
            teacherRows,
            roomRows,
            groupRows);
    }

    public static SlotOccupancySnapshot GetBaseSlotOccupancy(
        Dictionary<string, List<Dictionary<string, string>>> package,
        string dayOfWeek,
        string weekType,
        string pairNumber,
        string? excludeScheduleId = null)
    {
        var groups = package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var subjects = package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);

        var stMap = package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var srMap = package["ScheduleRooms"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => V(x, "RoomId")).ToList(), StringComparer.Ordinal);

        var busyTeachers = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var busyRooms = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var busyGroups = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        void AddBusy(Dictionary<string, List<string>> map, string key, string info)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            if (!map.TryGetValue(key, out var list))
            {
                list = [];
                map[key] = list;
            }

            if (!list.Contains(info, StringComparer.Ordinal))
            {
                list.Add(info);
            }
        }

        foreach (var s in package["Schedule"])
        {
            var sid = V(s, "ScheduleId");
            if (!string.IsNullOrEmpty(excludeScheduleId) && sid == excludeScheduleId)
            {
                continue;
            }

            if (V(s, "DayOfWeek") != dayOfWeek || V(s, "PairNumber") != pairNumber)
            {
                continue;
            }

            var wk = V(s, "WeekType");
            if (weekType != "BOTH" && wk != "BOTH" && wk != weekType)
            {
                continue;
            }

            var gid = V(s, "GroupId");
            var gName = groups.GetValueOrDefault(gid, gid);
            var sName = subjects.GetValueOrDefault(V(s, "SubjectId"), "");
            var isStream = V(s, "IsStream") == "true";
            var label = isStream ? $"{gName} — {sName} (поток)" : $"{gName} — {sName}";

            AddBusy(busyGroups, gid, label);
            foreach (var tid in stMap.GetValueOrDefault(sid, []))
            {
                AddBusy(busyTeachers, tid, label);
            }

            if (!isStream)
            {
                foreach (var rid in srMap.GetValueOrDefault(sid, []))
                {
                    AddBusy(busyRooms, rid, label);
                }
            }
        }

        return new SlotOccupancySnapshot(
            "",
            dayOfWeek,
            weekType,
            busyTeachers.ToDictionary(kv => kv.Key, kv => string.Join("; ", kv.Value), StringComparer.Ordinal),
            busyRooms.ToDictionary(kv => kv.Key, kv => string.Join("; ", kv.Value), StringComparer.Ordinal),
            busyGroups.ToDictionary(kv => kv.Key, kv => string.Join("; ", kv.Value), StringComparer.Ordinal),
            [],
            [],
            []);
    }

    public static AdjacentRecommendationsSnapshot GetAdjacentGroupRecommendations(
        Dictionary<string, List<Dictionary<string, string>>> package,
        DateOnly date,
        string targetPairNumber,
        string targetSubjectId,
        string? primaryRootScheduleId,
        string? primaryGroupId,
        string? primaryPairNumber,
        SlotOccupancySnapshot targetOccupancy)
    {
        if (string.IsNullOrWhiteSpace(targetSubjectId))
        {
            return new AdjacentRecommendationsSnapshot([], []);
        }

        var dateIso = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var day = PackageValidator.DayName(date);
        var manifest = package["Manifest"].FirstOrDefault() ?? new Dictionary<string, string>();
        var parity = PackageValidator.GetWeekParity(date, manifest, package["WeekCalendar"]);

        var groups = package["Groups"].ToDictionary(x => V(x, "GroupId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var teachersById = package["Teachers"].ToDictionary(x => V(x, "TeacherId"), x => V(x, "DisplayName"), StringComparer.Ordinal);
        var subjects = package["Subjects"].ToDictionary(x => V(x, "SubjectId"), x => V(x, "ShortName"), StringComparer.Ordinal);
        var stMap = package["ScheduleTeachers"]
            .GroupBy(x => V(x, "ScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var rtMap = package["ReplacementTeachers"]
            .GroupBy(x => V(x, "ReplacementId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Int(V(x, "Sequence"))).Select(x => V(x, "TeacherId")).ToList(), StringComparer.Ordinal);
        var chains = package["Replacements"]
            .GroupBy(x => V(x, "RootScheduleId"), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(r => Int(V(r, "RevisionNumber"))).ToList(), StringComparer.Ordinal);

        var teacherGroups = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var s in package["Schedule"])
        {
            if (V(s, "SubjectId") != targetSubjectId)
            {
                continue;
            }

            var gid = V(s, "GroupId");
            if (gid == primaryGroupId)
            {
                continue;
            }

            var gName = groups.GetValueOrDefault(gid, gid);
            foreach (var tid in stMap.GetValueOrDefault(V(s, "ScheduleId"), []))
            {
                if (!teacherGroups.TryGetValue(tid, out var gset))
                {
                    gset = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
                    teacherGroups[tid] = gset;
                }

                gset.Add(gName);
            }
        }

        var recTeachers = teacherGroups
            .Where(kv => teachersById.ContainsKey(kv.Key))
            .Select(kv =>
            {
                var busy = targetOccupancy.BusyTeachers.TryGetValue(kv.Key, out var busyInfo);
                var tName = teachersById.GetValueOrDefault(kv.Key, kv.Key);
                var gLabel = string.Join(", ", kv.Value.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase));
                return new AdjacentTeacherRecommendation(kv.Key, tName, gLabel, busy, busyInfo ?? "");
            })
            .OrderBy(x => x.IsBusyAtTargetSlot ? 1 : 0)
            .ThenBy(x => x.TeacherName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var adjLessons = new List<AdjacentGroupLessonCandidate>();
        foreach (var s in package["Schedule"])
        {
            var sid = V(s, "ScheduleId");
            if (sid == primaryRootScheduleId)
            {
                continue;
            }

            var gid = V(s, "GroupId");
            if (gid == primaryGroupId)
            {
                continue;
            }

            var gName = groups.GetValueOrDefault(gid, gid);
            if (chains.TryGetValue(sid, out var chain) && chain.Count > 0)
            {
                var tail = chain[^1];
                if (V(tail, "ChangeType") == "CANCEL")
                {
                    continue;
                }

                if (V(tail, "TargetDate") != dateIso || V(tail, "TargetSubjectId") != targetSubjectId)
                {
                    continue;
                }

                var pair = V(tail, "TargetPairNumber");
                var repId = V(tail, "ReplacementId");
                var tIds = rtMap.GetValueOrDefault(repId, []);
                var tLabel = string.Join(", ", tIds.Select(tid => teachersById.GetValueOrDefault(tid, tid)));
                var sameSlot = pair == primaryPairNumber || pair == targetPairNumber;
                var slotNote = sameSlot ? "та же пара" : $"{pair} пара";
                adjLessons.Add(new AdjacentGroupLessonCandidate(
                    sid,
                    repId,
                    chain.Count + 1,
                    gid,
                    gName,
                    V(tail, "SubgroupId"),
                    pair,
                    tLabel,
                    sameSlot,
                    $"{gName} | {pair} пара | {subjects.GetValueOrDefault(targetSubjectId, "")} ({tLabel}) [{slotNote}]"));
            }
            else if (!string.IsNullOrEmpty(parity)
                     && V(s, "DayOfWeek") == day
                     && V(s, "SubjectId") == targetSubjectId
                     && (V(s, "WeekType") == "BOTH" || V(s, "WeekType") == parity))
            {
                var pair = V(s, "PairNumber");
                var tIds = stMap.GetValueOrDefault(sid, []);
                var tLabel = string.Join(", ", tIds.Select(tid => teachersById.GetValueOrDefault(tid, tid)));
                var sameSlot = pair == primaryPairNumber || pair == targetPairNumber;
                var slotNote = sameSlot ? "та же пара" : $"{pair} пара";
                adjLessons.Add(new AdjacentGroupLessonCandidate(
                    sid,
                    "",
                    1,
                    gid,
                    gName,
                    V(s, "SubgroupId"),
                    pair,
                    tLabel,
                    sameSlot,
                    $"{gName} | {pair} пара | {subjects.GetValueOrDefault(targetSubjectId, "")} ({tLabel}) [{slotNote}]"));
            }
        }

        var orderedLessons = adjLessons
            .OrderByDescending(x => x.SameSlotAsPrimary)
            .ThenBy(x => Int(x.PairNumber))
            .ThenBy(x => x.GroupName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new AdjacentRecommendationsSnapshot(recTeachers, orderedLessons);
    }

    private static string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k, "").Trim();

    private static int Int(string v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
}
