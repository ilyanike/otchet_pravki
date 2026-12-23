package ru.bgtu.schedule;

import org.junit.Test;

import java.io.IOException;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

public class SchedulePackageValidationTest {
    @Test public void rejectsBellTimeMismatch() throws Exception {
        Map<String, List<List<String>>> tables = fixture(false, false);
        tables.get("Schedule").set(1, schedule("s1", "g1", "sub1", "subject1", "08:05", "09:00", false, ""));
        expectInvalid(tables, "BellSchedule");
    }

    @Test public void rejectsOrdinaryGroupTeacherAndRoomConflicts() throws Exception {
        Map<String, List<List<String>>> group = fixture(false, false);
        addLesson(group, schedule("s2", "g1", "sub1", "subject1", "08:00", "09:00", false, ""), "t2", "r2");
        expectInvalid(group, "группа/подгруппа");

        Map<String, List<List<String>>> teacher = fixture(false, false);
        addLesson(teacher, schedule("s2", "g2", "sub3", "subject1", "08:00", "09:00", false, ""), "t1", "r2");
        expectInvalid(teacher, "преподаватель");

        Map<String, List<List<String>>> room = fixture(false, false);
        addLesson(room, schedule("s2", "g2", "sub3", "subject1", "08:00", "09:00", false, ""), "t2", "r1");
        expectInvalid(room, "аудитория");
    }

    @Test public void allowsDistinctSubgroupsInSameGroupSlot() throws Exception {
        Map<String, List<List<String>>> tables = fixture(false, false);
        addLesson(tables, schedule("s2", "g1", "sub2", "subject1", "08:00", "09:00", false, ""), "t2", "r2");
        assertEquals(2, SchedulePackage.parse(tables).lessons.size());
    }

    @Test public void allowsSharedTeacherOnlyForSameCompleteStreamSession() throws Exception {
        Map<String, List<List<String>>> tables = fixture(true, false);
        addLesson(tables, schedule("s2", "g2", "sub3", "subjectStream", "08:00", "09:00", true, "stream1"), "t1", null);
        assertEquals(2, SchedulePackage.parse(tables).lessons.size());

        Map<String, List<List<String>>> mismatch = fixture(true, false);
        addLesson(mismatch, schedule("s2", "g2", "sub3", "subjectStream", "08:00", "09:00", true, "stream2"), "t1", null);
        expectInvalid(mismatch, "преподаватель");
    }

    @Test public void explicitChangeCancelAndMoveRemainVisibleOnExcludedWeek() throws Exception {
        Map<String, List<List<String>>> change = fixture(false, false);
        change.get("WeekCalendar").add(Arrays.asList("2026-12-14", "true", ""));
        addReplacement(change, "rep1", "CHANGE", "2026-12-14", "1", "2026-12-14", "1", "subject1", "t1", "r1");
        SchedulePackage changed = SchedulePackage.parse(change);
        assertEquals(1, changed.forGroupOn("g1", LocalDate.parse("2026-12-14")).size());
        assertEquals("rep1", changed.forGroupOn("g1", LocalDate.parse("2026-12-14")).get(0).replacementId);

        Map<String, List<List<String>>> cancel = fixture(false, false);
        cancel.get("WeekCalendar").add(Arrays.asList("2026-12-14", "true", ""));
        addReplacement(cancel, "rep1", "CANCEL", "2026-12-14", "1", "", "", "", null, null);
        SchedulePackage cancelled = SchedulePackage.parse(cancel);
        assertTrue(cancelled.forGroupOn("g1", LocalDate.parse("2026-12-14")).get(0).cancelled);

        Map<String, List<List<String>>> move = fixture(false, false);
        move.get("WeekCalendar").add(Arrays.asList("2026-12-14", "true", ""));
        addReplacement(move, "rep1", "MOVE", "2026-12-07", "1", "2026-12-14", "2", "subject1", "t1", "r1");
        SchedulePackage moved = SchedulePackage.parse(move);
        List<SchedulePackage.RenderedLesson> target = moved.forGroupOn("g1", LocalDate.parse("2026-12-14"));
        assertEquals(1, target.size());
        assertEquals("rep1", target.get(0).replacementId);
        assertEquals(2, target.get(0).pair);
    }

    @Test public void rejectsChangeTargetConflictAndRepeatedMoveOutsideTerm() throws Exception {
        Map<String, List<List<String>>> changeConflict = fixture(false, false);
        addLesson(changeConflict, schedule("s2", "g2", "sub3", "subject1", "08:00", "09:00", false, ""), "t2", "r2");
        addReplacement(changeConflict, "rep1", "CHANGE", "2026-12-07", "1", "2026-12-07", "1", "subject1", "t2", "r2");
        expectInvalid(changeConflict, "конфликтует");

        Map<String, List<List<String>>> repeatedMove = fixture(false, false);
        addReplacement(repeatedMove, "rep1", "MOVE", "2026-12-07", "1", "2026-12-14", "2", "subject1", "t1", "r1");
        row(repeatedMove, "Replacements", "rep2", "s1", "rep1", "2", "MOVE", "2026-12-14", "2", "g1", "sub1",
                "2026-12-21", "2", "subject1", "lt1", "false", "", "", "2026-12-07T09:00:00+03:00");
        row(repeatedMove, "ReplacementTeachers", "rep2", "t1", "0");
        row(repeatedMove, "ReplacementRooms", "rep2", "r1", "0");
        SchedulePackage parsed = SchedulePackage.parse(repeatedMove);
        assertEquals(0, parsed.forGroupOn("g1", LocalDate.parse("2026-12-07")).size());
        assertEquals(1, parsed.forGroupOn("g1", LocalDate.parse("2026-12-14")).size());
        List<SchedulePackage.RenderedLesson> movedTwice = parsed.forGroupOn("g1", LocalDate.parse("2026-12-21"));
        assertEquals(2, movedTwice.size());
        assertEquals("rep2", movedTwice.get(1).replacementId);

        Map<String, List<List<String>>> outOfTerm = fixture(false, false);
        addReplacement(outOfTerm, "rep1", "MOVE", "2026-12-07", "1", "2027-01-11", "1", "subject1", "t1", "r1");
        expectInvalid(outOfTerm, "границы семестра");
    }

    @Test public void parsesRussianizedPackageTablesAndValues() throws Exception {
        Map<String, List<List<String>>> tables = new HashMap<>();
        table(tables, "Паспорт_набора", "Версия_схемы", "Код_набора", "Учебный_год", "Семестр", "Начало_периода", "Конец_периода", "Дата_публикации", "Опорная_дата_недели", "Тип_опорной_недели");
        row(tables, "Паспорт_набора", "1.1", "набор-2026", "2026-2027", "1", "2026-12-01", "2026-12-31", "2026-12-07T08:00:00+03:00", "2026-12-07", "Числитель");
        table(tables, "Календарь_недель", "Понедельник_недели", "Неделя_исключена", "Ручной_тип_недели");
        table(tables, "Расписание_звонков", "День_недели", "Пара", "Начало", "Окончание");
        row(tables, "Расписание_звонков", "Понедельник", "1", "09:00", "10:35");
        row(tables, "Расписание_звонков", "Понедельник", "2", "10:50", "12:25");
        table(tables, "Учебные_группы", "Код_группы", "Название", "Краткое_название", "Курс", "Специальность", "Форма_обучения", "Активна");
        row(tables, "Учебные_группы", "g1", "26-РУПО-1", "26-РУПО-1", "1", "09.02.11", "Очная", "Да");
        table(tables, "Преподаватели", "Код_преподавателя", "Фамилия", "Имя", "Отчество", "Отображаемое_ФИО", "Активен", "Примечания");
        row(tables, "Преподаватели", "t1", "Иванов", "Иван", "", "Иванов И.И.", "Да", "");
        table(tables, "Типы_занятий", "Код_типа_занятия", "Название", "Активен", "Порядок", "Примечания");
        row(tables, "Типы_занятий", "lt1", "Практическое занятие", "Да", "1", "");
        table(tables, "Дисциплины", "Код_дисциплины", "Название", "Краткое_название", "Шифр", "Тип_занятия", "Потоковое", "Примечания");
        row(tables, "Дисциплины", "sub1", "Математика", "Мат.", "", "lt1", "Нет", "");
        table(tables, "Типы_помещений", "Код_типа_помещения", "Название", "Активен", "Порядок", "Примечания");
        row(tables, "Типы_помещений", "rt1", "Обычная учебная аудитория", "Да", "1", "");
        table(tables, "Аудитории", "Код_аудитории", "Обозначение", "Номер", "Корпус", "Тип_помещения", "Описание", "Вместимость", "Активна");
        row(tables, "Аудитории", "r1", "309", "309", "Старый корпус", "rt1", "", "", "Да");
        table(tables, "Подгруппы", "Код_подгруппы", "Учебная_группа", "Название", "Активна");
        table(tables, "Основное_расписание", "Код_занятия", "День_недели", "Чётность_недели", "Пара", "Начало", "Окончание", "Учебная_группа", "Подгруппа", "Дисциплина", "Тип_занятия", "Потоковое", "Код_потока", "Примечание");
        row(tables, "Основное_расписание", "s1", "Понедельник", "Обе недели", "1", "09:00", "10:35", "g1", "", "sub1", "lt1", "Нет", "", "");
        table(tables, "Преподаватели_занятий", "Код_занятия", "Код_преподавателя", "Порядок");
        row(tables, "Преподаватели_занятий", "s1", "t1", "0");
        table(tables, "Аудитории_занятий", "Код_занятия", "Код_аудитории", "Порядок");
        row(tables, "Аудитории_занятий", "s1", "r1", "0");
        table(tables, "Листы_замен", "Код_замены", "Исходное_занятие", "Предыдущая_версия", "Редакция", "Операция", "Исходная_дата", "Исходная_пара", "Учебная_группа", "Подгруппа", "Целевая_дата", "Целевая_пара", "Итоговая_дисциплина", "Итоговый_тип_занятия", "Итоговое_потоковое", "Код_итогового_потока", "Примечание", "Дата_записи");
        row(tables, "Листы_замен", "rep1", "s1", "", "1", "Перенос", "2026-12-07", "1", "g1", "", "2026-12-14", "2", "sub1", "lt1", "Нет", "", "Перенос на 2 пару", "2026-12-07T08:00:00+03:00");
        table(tables, "Преподаватели_замен", "Код_замены", "Код_преподавателя", "Порядок");
        row(tables, "Преподаватели_замен", "rep1", "t1", "0");
        table(tables, "Аудитории_замен", "Код_замены", "Код_аудитории", "Порядок");
        row(tables, "Аудитории_замен", "rep1", "r1", "0");

        SchedulePackage parsed = SchedulePackage.parse(tables);
        assertEquals(1, parsed.lessons.size());
        assertEquals(0, parsed.forGroupOn("g1", LocalDate.parse("2026-12-07")).size());
        List<SchedulePackage.RenderedLesson> moved = parsed.forGroupOn("g1", LocalDate.parse("2026-12-14"));
        assertEquals(2, moved.size());
        assertEquals(2, moved.get(1).pair);
        assertEquals("rep1", moved.get(1).replacementId);
    }

    @Test public void normalizesXlsxRelativePaths() {
        assertEquals("xl/worksheets/sheet1.xml", XlsxPackageReader.normalizeWorksheetPath("/xl/worksheets/sheet1.xml"));
        assertEquals("xl/worksheets/sheet2.xml", XlsxPackageReader.normalizeWorksheetPath("worksheets/../worksheets/sheet2.xml"));
    }

    private static Map<String, List<List<String>>> fixture(boolean stream, boolean ignored) {
        Map<String, List<List<String>>> tables = new HashMap<>();
        table(tables, "Manifest", "SchemaVersion","DatasetId","AcademicYear","Semester","TermStartDate","TermEndDate","PublishedAt","WeekAnchorDate","AnchorWeekType");
        row(tables, "Manifest", "1.1","ds1","2026/27","1","2026-12-01","2026-12-31","2026-12-07T08:00:00+03:00","2026-12-09","NUMERATOR");
        table(tables, "WeekCalendar", "WeekStartDate","IsExcluded","WeekTypeOverride");
        table(tables, "BellSchedule", "DayOfWeek","PairNumber","StartTime","EndTime");
        row(tables, "BellSchedule", "MONDAY","1","08:00","09:00");
        row(tables, "BellSchedule", "MONDAY","2","09:15","10:15");
        table(tables, "Groups", "GroupId","FullName","ShortName","Course","Specialty","StudyForm","IsActive");
        row(tables, "Groups", "g1","Группа 1","Г1","1","","FULL_TIME","true");
        row(tables, "Groups", "g2","Группа 2","Г2","1","","FULL_TIME","true");
        table(tables, "Teachers", "TeacherId","LastName","FirstName","MiddleName","DisplayName","IsActive","Notes");
        row(tables, "Teachers", "t1","Иванов","Иван","","Иванов И.И.","true","");
        row(tables, "Teachers", "t2","Петров","Пётр","","Петров П.П.","true","");
        table(tables, "LessonTypes", "LessonTypeId","Name","IsActive","Sequence","Notes");
        row(tables, "LessonTypes", "lt1","Лекция","true","0","");
        table(tables, "Subjects", "SubjectId","FullName","ShortName","Code","LessonTypeId","IsStream","Notes");
        row(tables, "Subjects", "subject1","Математика","Мат.","","lt1","false","");
        row(tables, "Subjects", "subjectStream","Физика","Физ.","","lt1","true","");
        table(tables, "RoomTypes", "RoomTypeId","Name","IsActive","Sequence","Notes");
        row(tables, "RoomTypes", "rt1","Аудитория","true","0","");
        table(tables, "Rooms", "RoomId","OriginalName","RoomNumber","Building","RoomTypeId","Description","Capacity","IsActive");
        row(tables, "Rooms", "r1"," 309н ","","","rt1","","","true");
        row(tables, "Rooms", "r2","310","","","rt1","","","true");
        table(tables, "Subgroups", "SubgroupId","GroupId","Name","IsActive");
        row(tables, "Subgroups", "sub1","g1","1 подгруппа","true");
        row(tables, "Subgroups", "sub2","g1","2 подгруппа","true");
        row(tables, "Subgroups", "sub3","g2","1 подгруппа","true");
        table(tables, "Schedule", "ScheduleId","DayOfWeek","WeekType","PairNumber","StartTime","EndTime","GroupId","SubgroupId","SubjectId","LessonTypeId","IsStream","StreamSessionId","Comment");
        tables.get("Schedule").add(schedule("s1", "g1", "sub1", stream ? "subjectStream" : "subject1", "08:00", "09:00", stream, stream ? "stream1" : ""));
        table(tables, "ScheduleTeachers", "ScheduleId","TeacherId","Sequence");
        row(tables, "ScheduleTeachers", "s1","t1","0");
        table(tables, "ScheduleRooms", "ScheduleId","RoomId","Sequence");
        if (!stream) row(tables, "ScheduleRooms", "s1","r1","0");
        table(tables, "Replacements", "ReplacementId","RootScheduleId","PreviousReplacementId","RevisionNumber","ChangeType","SourceDate","SourcePairNumber","GroupId","SubgroupId","TargetDate","TargetPairNumber","TargetSubjectId","TargetLessonTypeId","TargetIsStream","TargetStreamSessionId","Comment","RecordedAt");
        table(tables, "ReplacementTeachers", "ReplacementId","TeacherId","Sequence");
        table(tables, "ReplacementRooms", "ReplacementId","RoomId","Sequence");
        return tables;
    }

    private static List<String> schedule(String id, String group, String subgroup, String subject, String start, String end, boolean stream, String streamId) {
        return Arrays.asList(id,"MONDAY","BOTH","1",start,end,group,subgroup,subject,"lt1",Boolean.toString(stream),streamId,"");
    }

    private static void addLesson(Map<String, List<List<String>>> tables, List<String> lesson, String teacher, String room) {
        String id = lesson.get(0);
        tables.get("Schedule").add(lesson);
        row(tables, "ScheduleTeachers", id, teacher, "0");
        if (room != null) row(tables, "ScheduleRooms", id, room, "0");
    }

    private static void addReplacement(Map<String, List<List<String>>> tables, String id, String type,
                                       String sourceDate, String sourcePair, String targetDate, String targetPair,
                                       String subject, String teacher, String room) {
        boolean cancel = "CANCEL".equals(type);
        row(tables, "Replacements", id,"s1","","1",type,sourceDate,sourcePair,"g1","sub1",
                targetDate,targetPair,subject,cancel ? "" : "lt1",cancel ? "" : "false","","","2026-12-07T08:00:00+03:00");
        if (teacher != null) row(tables, "ReplacementTeachers", id,teacher,"0");
        if (room != null) row(tables, "ReplacementRooms", id,room,"0");
    }

    private static void table(Map<String, List<List<String>>> tables, String name, String... columns) {
        tables.put(name, new ArrayList<List<String>>());
        tables.get(name).add(Arrays.asList(columns));
    }
    private static void row(Map<String, List<List<String>>> tables, String table, String... values) {
        tables.get(table).add(Arrays.asList(values));
    }
    private static void expectInvalid(Map<String, List<List<String>>> tables, String expected) throws Exception {
        try {
            SchedulePackage.parse(tables);
            throw new AssertionError("Expected invalid package containing: " + expected);
        } catch (IOException e) {
            assertTrue("Unexpected diagnostic: " + e.getMessage(), e.getMessage().contains(expected));
        }
    }
}