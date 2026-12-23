package ru.bgtu.schedule;

import java.io.IOException;
import java.time.DayOfWeek;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Objects;
import java.util.Set;

import ru.bgtu.schedule.db.DictionaryRecordEntity;
import ru.bgtu.schedule.db.PackageMetadataEntity;
import ru.bgtu.schedule.db.ReplacementRecordEntity;
import ru.bgtu.schedule.db.ScheduleDao;
import ru.bgtu.schedule.db.ScheduleLessonEntity;

/** Immutable, validated view of a published interchange package (schema 1.1). */
final class SchedulePackage {
    final String datasetId;
    final String publishedAt;
    final LocalDate termStart;
    final LocalDate termEnd;
    final LocalDate weekAnchor;
    final boolean anchorNumerator;
    final Map<String, String> groups = new HashMap<>();
    final Set<String> inactiveGroups = new HashSet<>();
    final Map<String, String> teachers = new HashMap<>();
    final Set<String> inactiveTeachers = new HashSet<>();
    final Map<String, String> subjects = new HashMap<>();
    final Map<String, Boolean> subjectIsStream = new HashMap<>();
    final Map<String, String> subjectLessonTypes = new HashMap<>();
    final Map<String, String> lessonTypes = new HashMap<>();
    final Map<String, String> roomTypes = new HashMap<>();
    final Map<String, String> rooms = new HashMap<>();
    final Map<String, String> roomOriginalNames = new HashMap<>();
    final Map<String, String> subgroups = new HashMap<>();
    final Map<String, String> subgroupNames = new HashMap<>();
    final Set<String> inactiveSubgroups = new HashSet<>();
    final Map<String, String[]> bellSchedule = new HashMap<>();
    final Map<LocalDate, WeekParityCalculator.Rule> weekCalendar = new HashMap<>();
    final Map<String, List<String>> scheduleTeachers = new HashMap<>();
    final Map<String, List<String>> scheduleRooms = new HashMap<>();
    final Map<String, List<String>> replacementTeachers = new HashMap<>();
    final Map<String, List<String>> replacementRooms = new HashMap<>();
    final List<Lesson> lessons = new ArrayList<>();
    final Map<String, Lesson> lessonsById = new HashMap<>();
    final List<Replacement> replacements = new ArrayList<>();
    final Map<String, Replacement> replacementById = new HashMap<>();
    private final Map<String, Replacement> replacementTailByRoot = new HashMap<>();

    private SchedulePackage(String datasetId, String publishedAt, LocalDate termStart, LocalDate termEnd,
                            LocalDate weekAnchor, boolean anchorNumerator) {
        this.datasetId = datasetId;
        this.publishedAt = publishedAt;
        this.termStart = termStart;
        this.termEnd = termEnd;
        this.weekAnchor = weekAnchor;
        this.anchorNumerator = anchorNumerator;
    }

    static SchedulePackage parse(Map<String, List<List<String>>> tables) throws IOException {
        try {
            tables = PackageLocalization.normalizeTables(tables);
            validateContractTables(tables);
            Table manifest = new Table(required(tables, "Manifest"));
            if (manifest.rows.size() != 1) throw new IOException("Manifest должен содержать одну строку.");
            Map<String, String> meta = manifest.rows.get(0);
            String version = val(meta, "SchemaVersion");
            if (!"1.1".equals(version)) throw new IOException("Неподдерживаемая версия схемы: " + version);
            LocalDate anchor = LocalDate.parse(val(meta, "WeekAnchorDate"));
            String publishedAt = val(meta, "PublishedAt");
            java.time.OffsetDateTime.parse(publishedAt);
            if (val(meta, "AcademicYear").trim().isEmpty()) throw new IOException("AcademicYear обязателен.");
            if (Integer.parseInt(val(meta, "Semester")) <= 0) throw new IOException("Semester должен быть положительным числом.");
            String anchorType = val(meta, "AnchorWeekType");
            if (!"NUMERATOR".equals(anchorType) && !"DENOMINATOR".equals(anchorType))
                throw new IOException("AnchorWeekType должен быть NUMERATOR или DENOMINATOR.");
            LocalDate start = parseOptionalDate(meta.get("TermStartDate"));
            LocalDate end = parseOptionalDate(meta.get("TermEndDate"));
            if ((start == null) != (end == null) || (start != null && end.isBefore(start)))
                throw new IOException("Неверно заданы границы семестра в Manifest.");
            SchedulePackage data = new SchedulePackage(val(meta, "DatasetId"), publishedAt, start, end, anchor,
                    "NUMERATOR".equals(anchorType));
            validateId(data.datasetId, "DatasetId");
            data.loadDictionaries(tables);
            data.loadWeekCalendar(tables);
            data.loadBellSchedule(tables);
            data.loadLessons(tables);
            data.loadReplacements(tables);
            if (data.lessons.isEmpty()) throw new IOException("В опубликованном наборе нет записей расписания.");
            data.validateReferences();
            data.validateScheduleConflicts();
            data.validateReplacementTargets();
            return data;
        } catch (IOException e) {
            throw e;
        } catch (Exception e) {
            throw new IOException("Невозможно прочитать опубликованный пакет: " + safeMessage(e), e);
        }
    }

    private void loadDictionaries(Map<String, List<List<String>>> tables) throws IOException {
        for (Map<String, String> r : new Table(required(tables, "Groups")).rows) {
            String id = val(r, "GroupId"); String full = val(r, "FullName"), shortName = val(r, "ShortName");
            if (Integer.parseInt(val(r, "Course")) < 1) throw new IOException("Course должен быть положительным числом.");
            if (!"FULL_TIME".equals(val(r, "StudyForm"))) throw new IOException("В первой версии поддерживается StudyForm=FULL_TIME.");
            requireText(full, "Groups.FullName"); requireText(shortName, "Groups.ShortName");
            add(groups, id, full);
            if (!parseBoolean(val(r, "IsActive"), "Groups.IsActive")) inactiveGroups.add(id);
        }
        for (Map<String, String> r : new Table(required(tables, "Teachers")).rows) {
            String id = val(r, "TeacherId"); requireText(val(r, "LastName"), "Teachers.LastName"); requireText(val(r, "FirstName"), "Teachers.FirstName");
            add(teachers, id, val(r, "DisplayName"));
            if (!parseBoolean(val(r, "IsActive"), "Teachers.IsActive")) inactiveTeachers.add(id);
        }
        for (Map<String, String> r : new Table(required(tables, "LessonTypes")).rows) {
            String id = val(r, "LessonTypeId"), name = val(r, "Name");
            ensureUniqueName(lessonTypes, name, "LessonTypes"); add(lessonTypes, id, name);
            parseBoolean(val(r, "IsActive"), "LessonTypes.IsActive"); if (Integer.parseInt(val(r, "Sequence")) < 0) throw new IOException("LessonTypes.Sequence не может быть отрицательным.");
        }
        for (Map<String, String> r : new Table(required(tables, "RoomTypes")).rows) {
            String id = val(r, "RoomTypeId"), name = val(r, "Name");
            ensureUniqueName(roomTypes, name, "RoomTypes"); add(roomTypes, id, name);
            parseBoolean(val(r, "IsActive"), "RoomTypes.IsActive"); if (Integer.parseInt(val(r, "Sequence")) < 0) throw new IOException("RoomTypes.Sequence не может быть отрицательным.");
        }
        if (lessonTypes.isEmpty()) throw new IOException("LessonTypes должен содержать минимум одну запись.");
        if (roomTypes.isEmpty()) throw new IOException("RoomTypes должен содержать минимум одну запись.");
        for (Map<String, String> r : new Table(required(tables, "Subjects")).rows) {
            String id = val(r, "SubjectId");
            String full = val(r, "FullName"), shortName = val(r, "ShortName");
            requireText(full, "Subjects.FullName"); requireText(shortName, "Subjects.ShortName");
            add(subjects, id, full);
            subjectIsStream.put(id, parseBoolean(val(r, "IsStream"), "Subjects.IsStream"));
            String lessonType = val(r, "LessonTypeId"); requireReference(lessonTypes, lessonType, "тип занятия");
            subjectLessonTypes.put(id, lessonType);
        }
        for (Map<String, String> r : new Table(required(tables, "Rooms")).rows) {
            String id = val(r, "RoomId"), original = val(r, "OriginalName");
            add(rooms, id, original); roomOriginalNames.put(id, original);
            String type = emptyToNull(r.get("RoomTypeId")); if (type != null) requireReference(roomTypes, type, "тип аудитории");
            String capacity = emptyToNull(r.get("Capacity")); if (capacity != null && Integer.parseInt(capacity) < 1) throw new IOException("Capacity должен быть положительным числом.");
            parseBoolean(val(r, "IsActive"), "Rooms.IsActive");
        }
        for (Map<String, String> r : new Table(required(tables, "Subgroups")).rows) {
            String id = val(r, "SubgroupId"), group = val(r, "GroupId");
            requireReference(groups, group, "подгруппа"); add(subgroups, id, group);
            String name = val(r, "Name"); requireText(name, "Subgroups.Name"); subgroupNames.put(id, name);
            if (!parseBoolean(val(r, "IsActive"), "Subgroups.IsActive")) inactiveSubgroups.add(id);
        }
    }

    private void loadWeekCalendar(Map<String, List<List<String>>> tables) throws IOException {
        LocalDate anchorMonday = weekAnchor.with(DayOfWeek.MONDAY);
        for (Map<String, String> r : new Table(required(tables, "WeekCalendar")).rows) {
            LocalDate start = LocalDate.parse(val(r, "WeekStartDate"));
            if (start.getDayOfWeek() != DayOfWeek.MONDAY) throw new IOException("WeekStartDate должен быть понедельником.");
            boolean excluded = parseBoolean(val(r, "IsExcluded"), "WeekCalendar.IsExcluded");
            String override = emptyToNull(r.get("WeekTypeOverride"));
            if (override != null && !"NUMERATOR".equals(override) && !"DENOMINATOR".equals(override))
                throw new IOException("WeekTypeOverride должен быть NUMERATOR, DENOMINATOR или пустым.");
            if (excluded && override != null) throw new IOException("Исключённая неделя не может иметь WeekTypeOverride.");
            if (weekCalendar.put(start, new WeekParityCalculator.Rule(excluded, override)) != null) throw new IOException("Повторная неделя WeekCalendar: " + start);
        }
        WeekParityCalculator.Rule anchorRule = weekCalendar.get(anchorMonday);
        if (anchorRule != null && anchorRule.excluded) throw new IOException("Опорную неделю нельзя исключить.");
    }

    private void loadBellSchedule(Map<String, List<List<String>>> tables) throws IOException {
        for (Map<String, String> r : new Table(required(tables, "BellSchedule")).rows) {
            DayOfWeek day = parseDay(val(r, "DayOfWeek"));
            if (day == DayOfWeek.SUNDAY) throw new IOException("BellSchedule не может содержать воскресенье.");
            int pair = parsePair(val(r, "PairNumber"));
            String start = val(r, "StartTime"), end = val(r, "EndTime");
            validateTimes(start, end);
            String key = bellKey(day, pair);
            if (bellSchedule.put(key, new String[]{start, end}) != null) throw new IOException("Повторный слот BellSchedule: " + key);
        }
    }

    private void loadLessons(Map<String, List<List<String>>> tables) throws IOException {
        for (Map<String, String> r : new Table(required(tables, "Schedule")).rows) {
            Lesson l = new Lesson();
            l.id = val(r, "ScheduleId"); l.day = parseDay(val(r, "DayOfWeek"));
            if (l.day == DayOfWeek.SUNDAY) throw new IOException("Schedule не может содержать воскресенье.");
            l.weekType = val(r, "WeekType");
            if (!isWeekType(l.weekType)) throw new IOException("Некорректный WeekType у занятия " + l.id);
            l.pair = parsePair(val(r, "PairNumber"));
            l.start = val(r, "StartTime"); l.end = val(r, "EndTime");
            l.groupId = val(r, "GroupId"); l.subgroupId = emptyToNull(r.get("SubgroupId"));
            l.subjectId = val(r, "SubjectId"); l.lessonType = val(r, "LessonTypeId");
            requireReference(lessonTypes, l.lessonType, "тип занятия");
            l.stream = parseBoolean(val(r, "IsStream"), "IsStream");
            l.streamId = emptyToNull(r.get("StreamSessionId")); l.comment = emptyToNull(r.get("Comment"));
            validateId(l.id, "ScheduleId");
            if (lessonsById.containsKey(l.id)) throw new IOException("Повторный ScheduleId: " + l.id);
            requireReference(groups, l.groupId, "группа занятия");
            requireReference(subjects, l.subjectId, "дисциплина занятия");
            if (l.subgroupId != null && !l.groupId.equals(subgroups.get(l.subgroupId))) throw new IOException("Подгруппа " + l.subgroupId + " не относится к группе " + l.groupId);
            String[] bell = bellSchedule.get(bellKey(l.day, l.pair));
            if (bell == null) throw new IOException("В BellSchedule нет времени для " + l.day + ", пара " + l.pair);
            if (!bell[0].equals(l.start) || !bell[1].equals(l.end)) throw new IOException("Время Schedule не совпадает с BellSchedule у " + l.id);
            lessons.add(l); lessonsById.put(l.id, l);
        }
        loadLinks(required(tables, "ScheduleTeachers"), "ScheduleId", "TeacherId", scheduleTeachers, lessonsById, teachers);
        loadLinks(required(tables, "ScheduleRooms"), "ScheduleId", "RoomId", scheduleRooms, lessonsById, rooms);
        for (Lesson l : lessons) {
            l.teacherIds = values(scheduleTeachers, l.id); l.roomIds = values(scheduleRooms, l.id);
            if (l.teacherIds.isEmpty()) throw new IOException("У занятия " + l.id + " нет преподавателя.");
            if (l.stream) {
                if (!Boolean.TRUE.equals(subjectIsStream.get(l.subjectId)) || l.streamId == null || !l.roomIds.isEmpty()) throw new IOException("Потоковое занятие " + l.id + " требует потоковый предмет, StreamSessionId и не должно иметь аудиторию.");
            } else if (l.roomIds.isEmpty() || l.streamId != null) throw new IOException("У очного занятия " + l.id + " должна быть аудитория и не должно быть StreamSessionId.");
            if (!l.stream && Boolean.TRUE.equals(subjectIsStream.get(l.subjectId))) throw new IOException("Потоковый предмет " + l.id + " отмечен как очное занятие.");
        }
    }

    private void loadReplacements(Map<String, List<List<String>>> tables) throws IOException {
        for (Map<String, String> r : new Table(required(tables, "Replacements")).rows) {
            Replacement x = new Replacement();
            x.id = val(r, "ReplacementId"); x.rootId = val(r, "RootScheduleId");
            x.previousId = emptyToNull(r.get("PreviousReplacementId"));
            x.revision = Integer.parseInt(val(r, "RevisionNumber")); x.type = val(r, "ChangeType");
            x.sourceDate = LocalDate.parse(val(r, "SourceDate")); x.sourcePair = parsePair(val(r, "SourcePairNumber"));
            java.time.OffsetDateTime.parse(val(r, "RecordedAt"));
            x.groupId = val(r, "GroupId"); x.subgroupId = emptyToNull(r.get("SubgroupId"));
            x.targetDate = parseOptionalDate(r.get("TargetDate"));
            x.targetPair = parseOptionalPair(r.get("TargetPairNumber"));
            x.targetSubjectId = emptyToNull(r.get("TargetSubjectId"));
            x.targetLessonType = emptyToNull(r.get("TargetLessonTypeId"));
            String targetStreamValue = emptyToNull(r.get("TargetIsStream"));
            x.targetStreamRaw = targetStreamValue;
            x.targetStream = "CANCEL".equals(x.type) && targetStreamValue == null
                    ? false : parseBoolean(targetStreamValue == null ? "" : targetStreamValue, "TargetIsStream");
            x.targetStreamId = emptyToNull(r.get("TargetStreamSessionId"));
            x.comment = emptyToNull(r.get("Comment"));
            validateId(x.id, "ReplacementId");
            if (replacementById.containsKey(x.id)) throw new IOException("Повторный ReplacementId: " + x.id);
            if (!("CANCEL".equals(x.type) || "CHANGE".equals(x.type) || "MOVE".equals(x.type))) throw new IOException("Неизвестный тип замены " + x.type);
            if (x.revision < 1) throw new IOException("RevisionNumber должен быть не меньше 1.");
            replacements.add(x); replacementById.put(x.id, x);
        }
        loadLinks(required(tables, "ReplacementTeachers"), "ReplacementId", "TeacherId", replacementTeachers, replacementById, teachers);
        loadLinks(required(tables, "ReplacementRooms"), "ReplacementId", "RoomId", replacementRooms, replacementById, rooms);
        for (Replacement x : replacements) {
            x.teacherIds = values(replacementTeachers, x.id); x.roomIds = values(replacementRooms, x.id);
            Lesson root = lessonsById.get(x.rootId);
            if (root == null) throw new IOException("Исходное занятие " + x.rootId + " отсутствует; пакет не опубликован.");
            if (!root.groupId.equals(x.groupId) || !same(root.subgroupId, x.subgroupId)) throw new IOException("Замена " + x.id + " не соответствует исходной группе/подгруппе.");
            if (x.subgroupId != null && !x.groupId.equals(subgroups.get(x.subgroupId))) throw new IOException("Подгруппа в замене не относится к выбранной группе.");
            if ("CANCEL".equals(x.type)) {
                if (x.targetDate != null || x.targetPair != null || x.targetSubjectId != null || x.targetLessonType != null || x.targetStreamRaw != null || x.targetStreamId != null || !x.teacherIds.isEmpty() || !x.roomIds.isEmpty())
                    throw new IOException("CANCEL не может содержать целевое занятие.");
            } else {
                if (x.targetDate == null || x.targetPair == null || x.targetSubjectId == null || x.teacherIds.isEmpty())
                    throw new IOException("В замене " + x.id + " не заполнено полное целевое состояние.");
                if (x.targetLessonType == null) throw new IOException("В замене " + x.id + " не задан TargetLessonTypeId.");
                if (bellAt(x.targetDate, x.targetPair) == null) throw new IOException("В BellSchedule нет времени для целевой даты/пары замены " + x.id);
                requireReference(subjects, x.targetSubjectId, "целевой предмет");
                requireReference(lessonTypes, x.targetLessonType, "целевой тип занятия");
                if (x.targetStream) {
                    if (!Boolean.TRUE.equals(subjectIsStream.get(x.targetSubjectId)) || x.targetStreamId == null || !x.roomIds.isEmpty()) throw new IOException("Целевой поток требует потоковый предмет, StreamSessionId и не может иметь аудиторию.");
                } else if (x.roomIds.isEmpty() || x.targetStreamId != null) throw new IOException("В очной замене " + x.id + " требуется аудитория и пустой TargetStreamSessionId.");
                if (!x.targetStream && Boolean.TRUE.equals(subjectIsStream.get(x.targetSubjectId))) throw new IOException("Потоковый предмет в замене должен быть отмечен как потоковое занятие.");
                if ("CHANGE".equals(x.type) && (!x.targetDate.equals(x.sourceDate) || x.targetPair != x.sourcePair))
                    throw new IOException("CHANGE должен оставаться в исходных дате и паре.");
            }
            if (x.type.equals("MOVE") && x.targetDate != null && (termStart == null || termEnd == null || x.targetDate.isBefore(termStart) || x.targetDate.isAfter(termEnd)))
                throw new IOException("Целевая дата замены выходит за границы семестра.");
            if (x.type.equals("MOVE") && (termStart == null || termEnd == null || x.sourceDate.isBefore(termStart) || x.sourceDate.isAfter(termEnd)))
                throw new IOException("Исходная дата переноса выходит за границы семестра.");
        }
        validateReplacementChains();
    }

    private void validateReplacementChains() throws IOException {
        Map<String, Replacement> childById = new HashMap<>();
        Map<String, Replacement> firstByRoot = new HashMap<>();
        for (Replacement r : replacements) {
            if (r.previousId == null) {
                if (r.revision != 1 || firstByRoot.put(r.rootId, r) != null)
                    throw new IOException("Неверное начало цепочки замен для " + r.rootId);
            } else {
                Replacement prev = replacementById.get(r.previousId);
                if (prev == null || !prev.rootId.equals(r.rootId) || r.revision != prev.revision + 1)
                    throw new IOException("Нарушена ссылка/версия истории замены " + r.id);
                if (childById.put(prev.id, r) != null) throw new IOException("Ветвление истории переносов запрещено.");
                LocalDate prevDate = "CANCEL".equals(prev.type) ? prev.sourceDate : prev.targetDate;
                int prevPair = "CANCEL".equals(prev.type) ? prev.sourcePair : prev.targetPair;
                if (!r.sourceDate.equals(prevDate) || r.sourcePair != prevPair)
                    throw new IOException("Исходная позиция замены " + r.id + " не совпадает с предыдущим состоянием.");
            }
        }
        for (Replacement r : replacements) {
            Lesson root = lessonsById.get(r.rootId);
            if (r.previousId == null) {
                if (r.sourcePair != root.pair || !r.groupId.equals(root.groupId) || r.sourceDate.getDayOfWeek() != root.day ||
                        (weekTypeOn(r.sourceDate) != null && !"BOTH".equals(root.weekType) && !root.weekType.equals(weekTypeOn(r.sourceDate))))
                    throw new IOException("Исходный слот замены " + r.id + " не совпадает с базовым занятием.");
            }
            if (!childById.containsKey(r.id)) replacementTailByRoot.put(r.rootId, r);
        }
        if (replacementTailByRoot.size() != firstByRoot.size()) throw new IOException("Некорректная линейность истории замен.");
    }

    private void validateReferences() throws IOException {
        for (Lesson l : lessons) {
            validateTimes(l.start, l.end);
            if (!"BOTH".equals(l.weekType) && !"NUMERATOR".equals(l.weekType) && !"DENOMINATOR".equals(l.weekType))
                throw new IOException("Недопустимый тип недели.");
        }
    }

    /** Mirrors Desktop's weekly pattern conflict rules (day, pair and intersecting week type). */
    private void validateScheduleConflicts() throws IOException {
        for (int i = 0; i < lessons.size(); i++) {
            Lesson a = lessons.get(i);
            for (int j = i + 1; j < lessons.size(); j++) {
                Lesson b = lessons.get(j);
                if (a.day != b.day || a.pair != b.pair || !weeksOverlap(a.weekType, b.weekType)) continue;
                boolean groupConflict = a.groupId.equals(b.groupId) &&
                        (a.subgroupId == null || b.subgroupId == null || a.subgroupId.equals(b.subgroupId));
                boolean sameStream = a.stream && b.stream && same(a.streamId, b.streamId) &&
                        a.subjectId.equals(b.subjectId) && new HashSet<>(a.teacherIds).equals(new HashSet<>(b.teacherIds)) &&
                        a.start.equals(b.start) && a.end.equals(b.end);
                boolean teacherConflict = !sameStream && shares(a.teacherIds, b.teacherIds);
                boolean roomConflict = !a.stream && !b.stream && shares(a.roomIds, b.roomIds);
                if (groupConflict || teacherConflict || roomConflict) {
                    String resource = groupConflict ? "группа/подгруппа" : teacherConflict ? "преподаватель" : "аудитория";
                    throw new IOException("Расписание конфликтует по ресурсу «" + resource + "» между занятиями " + a.id + " и " + b.id + ".");
                }
            }
        }
    }

    private static boolean weeksOverlap(String a, String b) {
        return "BOTH".equals(a) || "BOTH".equals(b) || a.equals(b);
    }

    private void validateReplacementTargets() throws IOException {
        for (Replacement leaf : replacementTailByRoot.values()) {
            if ("CANCEL".equals(leaf.type)) continue;
            if (!withinTerm(leaf.targetDate))
                throw new IOException("Целевая дата замены " + leaf.id + " выходит за границы семестра.");
            List<RenderedLesson> atTarget = new ArrayList<>();
            for (String groupId : groups.keySet()) atTarget.addAll(forGroupOn(groupId, leaf.targetDate));
            RenderedLesson candidate = null;
            for (RenderedLesson item : atTarget) if (leaf.id.equals(item.replacementId)) { candidate = item; break; }
            if (candidate == null) throw new IOException("Не удалось построить итоговое состояние замены " + leaf.id);
            for (RenderedLesson other : atTarget) {
                if (other == candidate || other.pair != candidate.pair) continue;
                boolean groupConflict = sameGroupSlot(candidate, other);
                boolean teacherConflict = shares(candidate.teacherIds, other.teacherIds) && !sameStreamSession(candidate, other);
                boolean roomConflict = !candidate.stream && !other.stream && shares(candidate.roomIds, other.roomIds);
                if (groupConflict || teacherConflict || roomConflict)
                    throw new IOException(("MOVE".equals(leaf.type) ? "Перенос " : "Замена ") + leaf.id + " конфликтует в целевом слоте; публикация запрещена.");
            }
        }
    }

    private static boolean sameGroupSlot(RenderedLesson a, RenderedLesson b) {
        if (!a.groupId.equals(b.groupId)) return false;
        return a.subgroupId == null || b.subgroupId == null || a.subgroupId.equals(b.subgroupId);
    }
    private static boolean shares(List<String> a, List<String> b) {
        for (String value : a) if (b.contains(value)) return true;
        return false;
    }
    private static boolean sameStreamSession(RenderedLesson a, RenderedLesson b) {
        return a.stream && b.stream && a.streamId != null && a.streamId.equals(b.streamId) &&
                a.date.equals(b.date) && a.pair == b.pair && a.start.equals(b.start) && a.end.equals(b.end) &&
                a.subjectId.equals(b.subjectId) && a.teacherIds.size() == b.teacherIds.size() &&
                a.teacherIds.containsAll(b.teacherIds) && b.teacherIds.containsAll(a.teacherIds);
    }

    static boolean parseBoolean(String s, String field) throws IOException {
        if ("true".equalsIgnoreCase(s) || "Да".equalsIgnoreCase(s)) return true;
        if ("false".equalsIgnoreCase(s) || "Нет".equalsIgnoreCase(s)) return false;
        throw new IOException("Поле " + field + " должно иметь значение «Да» или «Нет» (либо true/false).");
    }
    private static void validateTimes(String start, String end) throws IOException {
        if (start == null || end == null || !start.matches("[0-9]{2}:[0-9]{2}") || !end.matches("[0-9]{2}:[0-9]{2}"))
            throw new IOException("Время должно иметь точный формат HH:mm.");
        try {
            java.time.LocalTime a = java.time.LocalTime.parse(start), b = java.time.LocalTime.parse(end);
            if (!b.isAfter(a)) throw new IOException("Конец занятия должен быть позже начала.");
        } catch (java.time.format.DateTimeParseException e) { throw new IOException("Время должно иметь формат HH:mm."); }
    }

    private static String bellKey(DayOfWeek day, int pair) { return day.name() + ":" + pair; }
    String[] bellAt(LocalDate date, int pair) { return bellSchedule.get(bellKey(date.getDayOfWeek(), pair)); }

    boolean numeratorOn(LocalDate date) {
        return "NUMERATOR".equals(weekTypeOn(date));
    }
    String weekTypeOn(LocalDate date) {
        return WeekParityCalculator.weekTypeOn(weekAnchor, anchorNumerator ? "NUMERATOR" : "DENOMINATOR", weekCalendar, date);
    }
    boolean withinTerm(LocalDate date) { return (termStart == null || !date.isBefore(termStart)) && (termEnd == null || !date.isAfter(termEnd)); }

    List<RenderedLesson> forGroupOn(String groupId, LocalDate date) {
        if (!withinTerm(date)) return new ArrayList<>();
        String parity = weekTypeOn(date);
        List<RenderedLesson> result = new ArrayList<>();
        if (parity != null) {
            for (Lesson l : lessons) {
                if (!groupId.equals(l.groupId) || l.day != date.getDayOfWeek()) continue;
                if (!"BOTH".equals(l.weekType) && !l.weekType.equals(parity)) continue;
                boolean suppressed = false;
                for (Replacement r : replacements) {
                    if (r.rootId.equals(l.id) && r.sourceDate.equals(date) && r.sourcePair == l.pair) { suppressed = true; break; }
                }
                if (!suppressed) result.add(render(l, date, l.pair, l.subjectId, l.lessonType, l.teacherIds, l.roomIds, l.stream, l.streamId, null));
            }
        }
        for (Replacement r : replacementTailByRoot.values()) {
            if (!groupId.equals(r.groupId)) continue;
            if ("CANCEL".equals(r.type) && date.equals(r.sourceDate)) {
                Replacement prev = r.previousId == null ? null : replacementById.get(r.previousId);
                RenderedLesson cancelled;
                if (prev != null && !"CANCEL".equals(prev.type)) {
                    cancelled = render(lessonsById.get(r.rootId), date, r.sourcePair, prev.targetSubjectId, prev.targetLessonType,
                            prev.teacherIds, prev.roomIds, prev.targetStream, prev.targetStreamId, r.id);
                } else {
                    Lesson root = lessonsById.get(r.rootId);
                    cancelled = render(root, date, r.sourcePair, root.subjectId, root.lessonType, root.teacherIds, root.roomIds,
                            root.stream, root.streamId, r.id);
                }
                cancelled.cancelled = true; result.add(cancelled);
            } else if (!"CANCEL".equals(r.type) && date.equals(r.targetDate)) {
                result.add(render(lessonsById.get(r.rootId), date, r.targetPair, r.targetSubjectId, r.targetLessonType, r.teacherIds, r.roomIds, r.targetStream, r.targetStreamId, r.id));
            }
        }
        Collections.sort(result, Comparator.comparingInt(a -> a.pair));
        return result;
    }

    List<String> profileIds(boolean teacherProfile) {
        List<String> result = new ArrayList<>((teacherProfile ? teachers : groups).keySet());
        Map<String, String> display = teacherProfile ? teachers : groups;
        result.removeAll(teacherProfile ? inactiveTeachers : inactiveGroups);
        Collections.sort(result, (a, b) -> display.get(a).compareToIgnoreCase(display.get(b)));
        return result;
    }
    String profileName(boolean teacherProfile, String id) { return (teacherProfile ? teachers : groups).get(id); }
    List<String> subgroupIdsForGroup(String groupId) {
        List<String> result = new ArrayList<>();
        for (Map.Entry<String, String> entry : subgroups.entrySet())
            if (groupId.equals(entry.getValue()) && !inactiveSubgroups.contains(entry.getKey())) result.add(entry.getKey());
        Collections.sort(result, (a, b) -> subgroupNames.get(a).compareToIgnoreCase(subgroupNames.get(b)));
        return result;
    }

    List<RenderedLesson> forTeacherOn(String teacherId, LocalDate date) {
        List<RenderedLesson> result = new ArrayList<>();
        for (String groupId : groups.keySet()) {
            for (RenderedLesson l : forGroupOn(groupId, date)) if (l.teacherIds.contains(teacherId)) result.add(l);
        }
        Collections.sort(result, Comparator.comparingInt(a -> a.pair));
        return result;
    }

    private RenderedLesson render(Lesson root, LocalDate date, int pair, String subjectId, String lessonTypeId,
                                  List<String> teacherIds, List<String> roomIds, boolean stream,
                                  String streamId, String replacementId) {
        RenderedLesson r = new RenderedLesson();
        r.date = date; r.pair = pair; r.groupId = root.groupId; r.group = groups.get(root.groupId);
        r.rootScheduleId = root.id; r.subjectId = subjectId;
        r.subgroupId = root.subgroupId; r.subgroupName = root.subgroupId == null ? null : subgroupNames.get(root.subgroupId); r.subject = subjects.get(subjectId);
        r.lessonType = lessonTypes.get(lessonTypeId);
        String[] times = bellAt(date, pair);
        r.start = times == null ? root.start : times[0]; r.end = times == null ? root.end : times[1];
        r.teacherIds = new ArrayList<>(teacherIds); r.teacherNames = names(teachers, teacherIds);
        r.roomIds = new ArrayList<>(roomIds);
        r.roomNames = names(rooms, roomIds); r.stream = stream; r.streamId = streamId; r.replacementId = replacementId;
        return r;
    }

    private static <T> void loadLinks(List<List<String>> raw, String ownerKey, String valueKey,
                                      Map<String, List<String>> result, Map<String, T> owners,
                                      Map<String, String> values) throws IOException {
        Map<String, List<IndexedLink>> indexed = new HashMap<>();
        for (Map<String, String> row : new Table(raw).rows) {
            String owner = val(row, ownerKey), value = val(row, valueKey);
            if (!owners.containsKey(owner)) throw new IOException("Не найдена запись " + owner + " для связи.");
            requireReference(values, value, "связь " + valueKey);
            int sequence = Integer.parseInt(val(row, "Sequence"));
            if (sequence < 0) throw new IOException("Sequence не может быть отрицательным.");
            List<IndexedLink> list = indexed.get(owner);
            if (list == null) { list = new ArrayList<>(); indexed.put(owner, list); }
            for (IndexedLink link : list) {
                if (link.value.equals(value)) throw new IOException("Повторная связь " + value + " с " + owner);
                if (link.sequence == sequence) throw new IOException("Повторный Sequence " + sequence + " для " + owner);
            }
            list.add(new IndexedLink(sequence, value));
        }
        for (Map.Entry<String, List<IndexedLink>> entry : indexed.entrySet()) {
            Collections.sort(entry.getValue(), Comparator.comparingInt(a -> a.sequence));
            List<String> ordered = new ArrayList<>();
            for (IndexedLink link : entry.getValue()) ordered.add(link.value);
            result.put(entry.getKey(), ordered);
        }
    }

    private static List<String> values(Map<String, List<String>> map, String key) {
        List<String> value = map.get(key); return value == null ? new ArrayList<String>() : value;
    }
    private static List<String> names(Map<String, String> dictionary, List<String> ids) {
        List<String> result = new ArrayList<>(); for (String id : ids) result.add(dictionary.get(id)); return result;
    }
    private static void add(Map<String, String> map, String id, String name) throws IOException {
        validateId(id, "ID справочника");
        requireText(name, "название справочника");
        if (map.put(id, name) != null) throw new IOException("Повторный ID справочника: " + id);
    }
    private static void validateId(String id, String label) throws IOException {
        if (id == null || id.trim().isEmpty() || !id.equals(id.trim())) throw new IOException(label + " пуст или содержит внешние пробелы.");
    }
    private static void requireText(String value, String label) throws IOException {
        if (value == null || value.trim().isEmpty()) throw new IOException(label + " обязателен.");
    }
    private static void ensureUniqueName(Map<String, String> values, String name, String table) throws IOException {
        requireText(name, table + ".Name");
        for (String existing : values.values()) if (existing.equalsIgnoreCase(name)) throw new IOException("В " + table + " повторяется название «" + name + "».");
    }
    private static void requireReference(Map<String, String> map, String id, String label) throws IOException {
        if (id == null || !map.containsKey(id)) throw new IOException("Не найдено значение справочника (" + label + "): " + id);
    }
    private static List<List<String>> required(Map<String, List<List<String>>> tables, String name) throws IOException {
        List<List<String>> rows = tables.get(name);
        if (rows == null || rows.isEmpty()) throw new IOException("Отсутствует таблица " + name + ".");
        return rows;
    }
    private static String val(Map<String, String> row, String name) throws IOException {
        String s = row.get(name); if (s == null) throw new IOException("Нет обязательного поля " + name + "."); return s;
    }
    private static String emptyToNull(String s) { return s == null || s.isEmpty() ? null : s; }
    private static boolean same(String a, String b) { return a == null ? b == null : a.equals(b); }
    private static boolean isWeekType(String s) { return "NUMERATOR".equals(s) || "DENOMINATOR".equals(s) || "BOTH".equals(s); }
    private static void validateContractTables(Map<String, List<List<String>>> tables) throws IOException {
        String[][] schema = {
                {"Manifest","SchemaVersion","DatasetId","AcademicYear","Semester","TermStartDate","TermEndDate","PublishedAt","WeekAnchorDate","AnchorWeekType"},
                {"WeekCalendar","WeekStartDate","IsExcluded","WeekTypeOverride"},
                {"BellSchedule","DayOfWeek","PairNumber","StartTime","EndTime"},
                {"Groups","GroupId","FullName","ShortName","Course","Specialty","StudyForm","IsActive"},
                {"Teachers","TeacherId","LastName","FirstName","MiddleName","DisplayName","IsActive","Notes"},
                {"LessonTypes","LessonTypeId","Name","IsActive","Sequence","Notes"},
                {"Subjects","SubjectId","FullName","ShortName","Code","LessonTypeId","IsStream","Notes"},
                {"RoomTypes","RoomTypeId","Name","IsActive","Sequence","Notes"},
                {"Rooms","RoomId","OriginalName","RoomNumber","Building","RoomTypeId","Description","Capacity","IsActive"},
                {"Subgroups","SubgroupId","GroupId","Name","IsActive"},
                {"Schedule","ScheduleId","DayOfWeek","WeekType","PairNumber","StartTime","EndTime","GroupId","SubgroupId","SubjectId","LessonTypeId","IsStream","StreamSessionId","Comment"},
                {"ScheduleTeachers","ScheduleId","TeacherId","Sequence"},{"ScheduleRooms","ScheduleId","RoomId","Sequence"},
                {"Replacements","ReplacementId","RootScheduleId","PreviousReplacementId","RevisionNumber","ChangeType","SourceDate","SourcePairNumber","GroupId","SubgroupId","TargetDate","TargetPairNumber","TargetSubjectId","TargetLessonTypeId","TargetIsStream","TargetStreamSessionId","Comment","RecordedAt"},
                {"ReplacementTeachers","ReplacementId","TeacherId","Sequence"},{"ReplacementRooms","ReplacementId","RoomId","Sequence"}
        };
        if (tables.size() != schema.length) throw new IOException("Набор таблиц не соответствует схеме 1.1.");
        for (String[] definition : schema) {
            List<List<String>> rows = tables.get(definition[0]);
            if (rows == null || rows.isEmpty()) throw new IOException("Отсутствует заголовок таблицы " + definition[0] + ".");
            if (rows.get(0).size() != definition.length - 1) throw new IOException("Неверное число колонок в " + definition[0] + ".");
            for (int i = 1; i < definition.length; i++) if (!definition[i].equals(rows.get(0).get(i - 1)))
                throw new IOException("Неверный заголовок или порядок колонок в " + definition[0] + ". Ожидалась колонка " + definition[i] + ".");
        }
    }
    private static int parsePair(String s) throws IOException { int n = Integer.parseInt(s); if (n < 0 || n > 5) throw new IOException("Номер пары должен быть от 0 до 5."); return n; }
    private static Integer parseOptionalPair(String s) throws IOException { return s == null || s.isEmpty() ? null : parsePair(s); }
    private static LocalDate parseOptionalDate(String s) { return s == null || s.isEmpty() ? null : LocalDate.parse(s); }
    private static DayOfWeek parseDay(String s) throws IOException {
        try { return DayOfWeek.valueOf(s); } catch (Exception e) { throw new IOException("Неизвестный DayOfWeek: " + s); }
    }
    private static String safeMessage(Exception e) { return e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage(); }

    static final class Table {
        final List<Map<String, String>> rows = new ArrayList<>();
        Table(List<List<String>> source) throws IOException {
            if (source.isEmpty()) throw new IOException("Таблица не содержит заголовка.");
            List<String> header = source.get(0);
            Set<String> seen = new HashSet<>();
            for (int i = 0; i < header.size(); i++) {
                if (header.get(i) == null || header.get(i).isEmpty()) throw new IOException("Пустое имя колонки.");
                if (!seen.add(header.get(i))) throw new IOException("Повторное имя колонки " + header.get(i));
            }
            for (int r = 1; r < source.size(); r++) {
                List<String> cells = source.get(r); Map<String, String> row = new HashMap<>();
                if (cells.size() > header.size()) throw new IOException("Строка содержит больше ячеек, чем колонок.");
                for (int c = 0; c < header.size(); c++) row.put(header.get(c), c < cells.size() ? cells.get(c) : "");
                rows.add(row);
            }
        }
    }

    private static final class IndexedLink {
        final int sequence; final String value;
        IndexedLink(int sequence, String value) { this.sequence = sequence; this.value = value; }
    }

    static final class Lesson {
        String id, weekType, start, end, groupId, subgroupId, subjectId, lessonType, streamId, comment;
        DayOfWeek day; int pair; boolean stream; List<String> teacherIds = new ArrayList<>(), roomIds = new ArrayList<>();
    }
    static final class Replacement {
        String id, rootId, previousId, type, groupId, subgroupId, targetSubjectId, targetLessonType, targetStreamRaw, targetStreamId, comment;
        LocalDate sourceDate, targetDate; int sourcePair, revision; Integer targetPair; boolean targetStream;
        List<String> teacherIds = new ArrayList<>(), roomIds = new ArrayList<>();
    }
    static final class RenderedLesson {
        LocalDate date; int pair; String rootScheduleId, groupId, group, subgroupId, subgroupName, subjectId, subject, lessonType, start, end, streamId, replacementId;
        List<String> teacherIds, teacherNames, roomIds, roomNames; boolean stream, cancelled;

        @Override
        public boolean equals(Object o) {
            if (o == null || getClass() != o.getClass()) return false;
            RenderedLesson that = (RenderedLesson) o;
            return pair == that.pair && stream == that.stream && cancelled == that.cancelled && Objects.equals(date, that.date) && Objects.equals(rootScheduleId, that.rootScheduleId) && Objects.equals(groupId, that.groupId) && Objects.equals(group, that.group) && Objects.equals(subgroupId, that.subgroupId) && Objects.equals(subgroupName, that.subgroupName) && Objects.equals(subjectId, that.subjectId) && Objects.equals(subject, that.subject) && Objects.equals(lessonType, that.lessonType) && Objects.equals(start, that.start) && Objects.equals(end, that.end) && Objects.equals(streamId, that.streamId) && Objects.equals(replacementId, that.replacementId) && Objects.equals(teacherIds, that.teacherIds) && Objects.equals(teacherNames, that.teacherNames) && Objects.equals(roomIds, that.roomIds) && Objects.equals(roomNames, that.roomNames);
        }

        @Override
        public int hashCode() {
            return Objects.hash(date, pair, rootScheduleId, groupId, group, subgroupId, subgroupName, subjectId, subject, lessonType, start, end, streamId, replacementId, teacherIds, teacherNames, roomIds, roomNames, stream, cancelled);
        }
    }

    private static final String ID_SEP = "\u001F";

    void saveToRoom(ScheduleDao dao, long cachedAtMillis) {
        PackageMetadataEntity meta = new PackageMetadataEntity();
        meta.id = 1;
        meta.datasetId = datasetId;
        meta.publishedAt = publishedAt;
        meta.termStart = termStart == null ? null : termStart.toString();
        meta.termEnd = termEnd == null ? null : termEnd.toString();
        meta.weekAnchor = weekAnchor.toString();
        meta.anchorNumerator = anchorNumerator;
        meta.cachedAtMillis = cachedAtMillis;

        List<DictionaryRecordEntity> dicts = new ArrayList<>();
        for (Map.Entry<String, String> e : groups.entrySet())
            dicts.add(dict("GROUP", e.getKey(), e.getValue(), null, false, !inactiveGroups.contains(e.getKey())));
        for (Map.Entry<String, String> e : teachers.entrySet())
            dicts.add(dict("TEACHER", e.getKey(), e.getValue(), null, false, !inactiveTeachers.contains(e.getKey())));
        for (Map.Entry<String, String> e : lessonTypes.entrySet())
            dicts.add(dict("LESSON_TYPE", e.getKey(), e.getValue(), null, false, true));
        for (Map.Entry<String, String> e : roomTypes.entrySet())
            dicts.add(dict("ROOM_TYPE", e.getKey(), e.getValue(), null, false, true));
        for (Map.Entry<String, String> e : subjects.entrySet())
            dicts.add(dict("SUBJECT", e.getKey(), e.getValue(), subjectLessonTypes.get(e.getKey()),
                    Boolean.TRUE.equals(subjectIsStream.get(e.getKey())), true));
        for (Map.Entry<String, String> e : rooms.entrySet())
            dicts.add(dict("ROOM", e.getKey(), e.getValue(), roomOriginalNames.get(e.getKey()), false, true));
        for (Map.Entry<String, String> e : subgroups.entrySet())
            dicts.add(dict("SUBGROUP", e.getKey(), subgroupNames.get(e.getKey()), e.getValue(), false,
                    !inactiveSubgroups.contains(e.getKey())));
        for (Map.Entry<String, String[]> e : bellSchedule.entrySet())
            dicts.add(dict("BELL", e.getKey(), e.getValue()[0], e.getValue()[1], false, true));
        for (Map.Entry<LocalDate, WeekParityCalculator.Rule> e : weekCalendar.entrySet())
            dicts.add(dict("WEEK_CALENDAR", e.getKey().toString(), e.getValue().override, null, e.getValue().excluded, true));

        List<ScheduleLessonEntity> lessonRows = new ArrayList<>();
        for (Lesson l : lessons) {
            ScheduleLessonEntity row = new ScheduleLessonEntity();
            row.scheduleId = l.id;
            row.dayOfWeek = l.day.name();
            row.weekType = l.weekType;
            row.pairNumber = l.pair;
            row.startTime = l.start;
            row.endTime = l.end;
            row.groupId = l.groupId;
            row.subgroupId = l.subgroupId;
            row.subjectId = l.subjectId;
            row.lessonTypeId = l.lessonType;
            row.isStream = l.stream;
            row.streamId = l.streamId;
            row.teacherIdsPacked = packIds(l.teacherIds);
            row.roomIdsPacked = packIds(l.roomIds);
            row.comment = l.comment;
            lessonRows.add(row);
        }

        List<ReplacementRecordEntity> replacementRows = new ArrayList<>();
        for (Replacement r : replacements) {
            ReplacementRecordEntity row = new ReplacementRecordEntity();
            row.replacementId = r.id;
            row.rootScheduleId = r.rootId;
            row.previousId = r.previousId;
            row.revisionNumber = r.revision;
            row.changeType = r.type;
            row.sourceDate = r.sourceDate.toString();
            row.sourcePair = r.sourcePair;
            row.groupId = r.groupId;
            row.subgroupId = r.subgroupId;
            row.targetDate = r.targetDate == null ? null : r.targetDate.toString();
            row.targetPair = r.targetPair;
            row.targetSubjectId = r.targetSubjectId;
            row.targetLessonTypeId = r.targetLessonType;
            row.targetIsStream = r.targetStream;
            row.targetStreamId = r.targetStreamId;
            row.teacherIdsPacked = packIds(r.teacherIds);
            row.roomIdsPacked = packIds(r.roomIds);
            row.comment = r.comment;
            replacementRows.add(row);
        }

        dao.replacePackage(meta, dicts, lessonRows, replacementRows);
    }

    static SchedulePackage loadFromRoom(ScheduleDao dao) throws IOException {
        PackageMetadataEntity meta = dao.getMetadata();
        if (meta == null) return null;
        SchedulePackage data = new SchedulePackage(
                meta.datasetId,
                meta.publishedAt,
                parseOptionalDate(meta.termStart),
                parseOptionalDate(meta.termEnd),
                LocalDate.parse(meta.weekAnchor),
                meta.anchorNumerator
        );
        for (DictionaryRecordEntity d : dao.getAllDictionaries()) {
            switch (d.kind) {
                case "GROUP":
                    data.groups.put(d.itemId, d.primaryText);
                    if (!d.active) data.inactiveGroups.add(d.itemId);
                    break;
                case "TEACHER":
                    data.teachers.put(d.itemId, d.primaryText);
                    if (!d.active) data.inactiveTeachers.add(d.itemId);
                    break;
                case "LESSON_TYPE":
                    data.lessonTypes.put(d.itemId, d.primaryText);
                    break;
                case "ROOM_TYPE":
                    data.roomTypes.put(d.itemId, d.primaryText);
                    break;
                case "SUBJECT":
                    data.subjects.put(d.itemId, d.primaryText);
                    data.subjectLessonTypes.put(d.itemId, d.secondaryText);
                    data.subjectIsStream.put(d.itemId, d.flagValue);
                    break;
                case "ROOM":
                    data.rooms.put(d.itemId, d.primaryText);
                    data.roomOriginalNames.put(d.itemId, d.secondaryText);
                    break;
                case "SUBGROUP":
                    data.subgroups.put(d.itemId, d.secondaryText);
                    data.subgroupNames.put(d.itemId, d.primaryText);
                    if (!d.active) data.inactiveSubgroups.add(d.itemId);
                    break;
                case "BELL":
                    data.bellSchedule.put(d.itemId, new String[]{d.primaryText, d.secondaryText});
                    break;
                case "WEEK_CALENDAR":
                    data.weekCalendar.put(LocalDate.parse(d.itemId),
                            new WeekParityCalculator.Rule(d.flagValue, d.primaryText));
                    break;
                default:
                    break;
            }
        }
        for (ScheduleLessonEntity row : dao.getAllLessons()) {
            Lesson l = new Lesson();
            l.id = row.scheduleId;
            l.day = DayOfWeek.valueOf(row.dayOfWeek);
            l.weekType = row.weekType;
            l.pair = row.pairNumber;
            l.start = row.startTime;
            l.end = row.endTime;
            l.groupId = row.groupId;
            l.subgroupId = row.subgroupId;
            l.subjectId = row.subjectId;
            l.lessonType = row.lessonTypeId;
            l.stream = row.isStream;
            l.streamId = row.streamId;
            l.teacherIds = unpackIds(row.teacherIdsPacked);
            l.roomIds = unpackIds(row.roomIdsPacked);
            l.comment = row.comment;
            data.lessons.add(l);
            data.lessonsById.put(l.id, l);
            data.scheduleTeachers.put(l.id, l.teacherIds);
            data.scheduleRooms.put(l.id, l.roomIds);
        }
        for (ReplacementRecordEntity row : dao.getAllReplacements()) {
            Replacement r = new Replacement();
            r.id = row.replacementId;
            r.rootId = row.rootScheduleId;
            r.previousId = row.previousId;
            r.revision = row.revisionNumber;
            r.type = row.changeType;
            r.sourceDate = LocalDate.parse(row.sourceDate);
            r.sourcePair = row.sourcePair;
            r.groupId = row.groupId;
            r.subgroupId = row.subgroupId;
            r.targetDate = parseOptionalDate(row.targetDate);
            r.targetPair = row.targetPair;
            r.targetSubjectId = row.targetSubjectId;
            r.targetLessonType = row.targetLessonTypeId;
            r.targetStream = row.targetIsStream;
            r.targetStreamId = row.targetStreamId;
            r.teacherIds = unpackIds(row.teacherIdsPacked);
            r.roomIds = unpackIds(row.roomIdsPacked);
            r.comment = row.comment;
            data.replacements.add(r);
            data.replacementById.put(r.id, r);
            data.replacementTeachers.put(r.id, r.teacherIds);
            data.replacementRooms.put(r.id, r.roomIds);
        }
        if (data.lessons.isEmpty()) return null;
        data.validateReplacementChains();
        return data;
    }

    private static DictionaryRecordEntity dict(String kind, String itemId, String primary, String secondary, boolean flag, boolean active) {
        DictionaryRecordEntity entity = new DictionaryRecordEntity();
        entity.pk = kind + ":" + itemId;
        entity.kind = kind;
        entity.itemId = itemId;
        entity.primaryText = primary;
        entity.secondaryText = secondary;
        entity.flagValue = flag;
        entity.active = active;
        return entity;
    }

    private static String packIds(List<String> ids) {
        if (ids == null || ids.isEmpty()) return "";
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < ids.size(); i++) {
            if (i > 0) sb.append(ID_SEP);
            sb.append(ids.get(i));
        }
        return sb.toString();
    }

    private static List<String> unpackIds(String packed) {
        List<String> list = new ArrayList<>();
        if (packed == null || packed.isEmpty()) return list;
        for (String part : packed.split(ID_SEP, -1)) {
            if (!part.isEmpty()) list.add(part);
        }
        return list;
    }
}
