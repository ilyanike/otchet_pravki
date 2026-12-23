package ru.bgtu.schedule;

import java.io.IOException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

/**
 * Bidirectional mapping between internal canonical schema keys and Russianized export names/values.
 * Supports reading both Russianized packages (Desktop 1.1+) and canonical English packages.
 */
final class PackageLocalization {
    private static final String[][] CANONICAL_SCHEMA = {
            {"Manifest", "SchemaVersion", "DatasetId", "AcademicYear", "Semester", "TermStartDate", "TermEndDate", "PublishedAt", "WeekAnchorDate", "AnchorWeekType"},
            {"WeekCalendar", "WeekStartDate", "IsExcluded", "WeekTypeOverride"},
            {"BellSchedule", "DayOfWeek", "PairNumber", "StartTime", "EndTime"},
            {"Groups", "GroupId", "FullName", "ShortName", "Course", "Specialty", "StudyForm", "IsActive"},
            {"Teachers", "TeacherId", "LastName", "FirstName", "MiddleName", "DisplayName", "IsActive", "Notes"},
            {"LessonTypes", "LessonTypeId", "Name", "IsActive", "Sequence", "Notes"},
            {"Subjects", "SubjectId", "FullName", "ShortName", "Code", "LessonTypeId", "IsStream", "Notes"},
            {"RoomTypes", "RoomTypeId", "Name", "IsActive", "Sequence", "Notes"},
            {"Rooms", "RoomId", "OriginalName", "RoomNumber", "Building", "RoomTypeId", "Description", "Capacity", "IsActive"},
            {"Subgroups", "SubgroupId", "GroupId", "Name", "IsActive"},
            {"Schedule", "ScheduleId", "DayOfWeek", "WeekType", "PairNumber", "StartTime", "EndTime", "GroupId", "SubgroupId", "SubjectId", "LessonTypeId", "IsStream", "StreamSessionId", "Comment"},
            {"ScheduleTeachers", "ScheduleId", "TeacherId", "Sequence"},
            {"ScheduleRooms", "ScheduleId", "RoomId", "Sequence"},
            {"Replacements", "ReplacementId", "RootScheduleId", "PreviousReplacementId", "RevisionNumber", "ChangeType", "SourceDate", "SourcePairNumber", "GroupId", "SubgroupId", "TargetDate", "TargetPairNumber", "TargetSubjectId", "TargetLessonTypeId", "TargetIsStream", "TargetStreamSessionId", "Comment", "RecordedAt"},
            {"ReplacementTeachers", "ReplacementId", "TeacherId", "Sequence"},
            {"ReplacementRooms", "ReplacementId", "RoomId", "Sequence"}
    };

    private static final String[][] RUSSIAN_SCHEMA = {
            {"Паспорт_набора", "Версия_схемы", "Код_набора", "Учебный_год", "Семестр", "Начало_периода", "Конец_периода", "Дата_публикации", "Опорная_дата_недели", "Тип_опорной_недели"},
            {"Календарь_недель", "Понедельник_недели", "Неделя_исключена", "Ручной_тип_недели"},
            {"Расписание_звонков", "День_недели", "Пара", "Начало", "Окончание"},
            {"Учебные_группы", "Код_группы", "Название", "Краткое_название", "Курс", "Специальность", "Форма_обучения", "Активна"},
            {"Преподаватели", "Код_преподавателя", "Фамилия", "Имя", "Отчество", "Отображаемое_ФИО", "Активен", "Примечания"},
            {"Типы_занятий", "Код_типа_занятия", "Название", "Активен", "Порядок", "Примечания"},
            {"Дисциплины", "Код_дисциплины", "Название", "Краткое_название", "Шифр", "Тип_занятия", "Потоковое", "Примечания"},
            {"Типы_помещений", "Код_типа_помещения", "Название", "Активен", "Порядок", "Примечания"},
            {"Аудитории", "Код_аудитории", "Обозначение", "Номер", "Корпус", "Тип_помещения", "Описание", "Вместимость", "Активна"},
            {"Подгруппы", "Код_подгруппы", "Учебная_группа", "Название", "Активна"},
            {"Основное_расписание", "Код_занятия", "День_недели", "Чётность_недели", "Пара", "Начало", "Окончание", "Учебная_группа", "Подгруппа", "Дисциплина", "Тип_занятия", "Потоковое", "Код_потока", "Примечание"},
            {"Преподаватели_занятий", "Код_занятия", "Код_преподавателя", "Порядок"},
            {"Аудитории_занятий", "Код_занятия", "Код_аудитории", "Порядок"},
            {"Листы_замен", "Код_замены", "Исходное_занятие", "Предыдущая_версия", "Редакция", "Операция", "Исходная_дата", "Исходная_пара", "Учебная_группа", "Подгруппа", "Целевая_дата", "Целевая_пара", "Итоговая_дисциплина", "Итоговый_тип_занятия", "Итоговое_потоковое", "Код_итогового_потока", "Примечание", "Дата_записи"},
            {"Преподаватели_замен", "Код_замены", "Код_преподавателя", "Порядок"},
            {"Аудитории_замен", "Код_замены", "Код_аудитории", "Порядок"}
    };

    private static final Locale RU = new Locale("ru");

    private PackageLocalization() { }

    static String resolveTableName(String rawName) {
        if (rawName == null) return null;
        String trimmed = rawName.trim();
        for (int i = 0; i < CANONICAL_SCHEMA.length; i++) {
            if (CANONICAL_SCHEMA[i][0].equalsIgnoreCase(trimmed) || RUSSIAN_SCHEMA[i][0].equalsIgnoreCase(trimmed)) {
                return CANONICAL_SCHEMA[i][0];
            }
        }
        return null;
    }

    static String russianTableName(String canonicalTable) {
        for (int i = 0; i < CANONICAL_SCHEMA.length; i++) {
            if (CANONICAL_SCHEMA[i][0].equals(canonicalTable)) {
                return RUSSIAN_SCHEMA[i][0];
            }
        }
        return canonicalTable;
    }

    static String russianCsvFileName(String canonicalTable) {
        return russianTableName(canonicalTable) + ".csv";
    }

    static String englishCsvFileName(String canonicalTable) {
        return canonicalTable + ".csv";
    }

    static Map<String, List<List<String>>> normalizeTables(Map<String, List<List<String>>> rawTables) throws IOException {
        Map<String, List<List<String>>> normalized = new HashMap<>();
        for (Map.Entry<String, List<List<String>>> entry : rawTables.entrySet()) {
            String canonical = resolveTableName(entry.getKey());
            if (canonical == null) continue;
            if (normalized.containsKey(canonical)) {
                throw new IOException("Повторяется таблица «" + russianTableName(canonical) + "».");
            }
            normalized.put(canonical, entry.getValue());
        }

        if (normalized.size() != CANONICAL_SCHEMA.length) {
            throw new IOException("Набор таблиц не соответствует схеме 1.1.");
        }

        Map<String, List<List<String>>> result = new HashMap<>();
        for (int t = 0; t < CANONICAL_SCHEMA.length; t++) {
            String[] canonicalDef = CANONICAL_SCHEMA[t];
            String[] russianDef = RUSSIAN_SCHEMA[t];
            String tableName = canonicalDef[0];
            List<List<String>> rows = normalized.get(tableName);
            if (rows == null || rows.isEmpty()) {
                throw new IOException("Отсутствует заголовок таблицы «" + russianDef[0] + "».");
            }

            List<String> actualHeader = rows.get(0);
            int expectedCols = canonicalDef.length - 1;
            if (actualHeader.size() != expectedCols) {
                throw new IOException("Неверное число колонок в «" + russianDef[0] + "».");
            }

            boolean matchesCanonical = true;
            boolean matchesRussian = true;
            for (int c = 0; c < expectedCols; c++) {
                String actual = actualHeader.get(c);
                if (!canonicalDef[c + 1].equals(actual)) matchesCanonical = false;
                if (!russianDef[c + 1].equals(actual)) matchesRussian = false;
            }

            if (!matchesCanonical && !matchesRussian) {
                for (int c = 0; c < expectedCols; c++) {
                    String actual = actualHeader.get(c);
                    if (!russianDef[c + 1].equals(actual) && !canonicalDef[c + 1].equals(actual)) {
                        throw new IOException("Неверный заголовок или порядок колонок в «" + russianDef[0] + "». Ожидалась колонка «" + russianDef[c + 1] + "».");
                    }
                }
                throw new IOException("Неверный заголовок или порядок колонок в «" + russianDef[0] + "».");
            }

            List<List<String>> outRows = new ArrayList<>(rows.size());
            outRows.add(Arrays.asList(Arrays.copyOfRange(canonicalDef, 1, canonicalDef.length)));
            for (int r = 1; r < rows.size(); r++) {
                List<String> sourceRow = rows.get(r);
                if (sourceRow.size() > expectedCols) {
                    throw new IOException("Строка содержит больше ячеек, чем колонок.");
                }
                List<String> outRow = new ArrayList<>(expectedCols);
                for (int c = 0; c < expectedCols; c++) {
                    String value = c < sourceRow.size() ? sourceRow.get(c) : "";
                    outRow.add(normalizeValue(canonicalDef[c + 1], value));
                }
                outRows.add(outRow);
            }
            result.put(tableName, outRows);
        }

        return result;
    }

    static String normalizeValue(String column, String value) {
        if (value == null || value.isEmpty()) return value;
        String trimmed = value.trim();
        if ("DayOfWeek".equals(column)) {
            return normalizeDay(trimmed, value);
        }
        if ("WeekType".equals(column) || "AnchorWeekType".equals(column) || "WeekTypeOverride".equals(column)) {
            return normalizeWeekType(trimmed, value);
        }
        if ("StudyForm".equals(column)) {
            if ("Очная".equalsIgnoreCase(trimmed) || "FULL_TIME".equalsIgnoreCase(trimmed)) {
                return "FULL_TIME";
            }
            return value;
        }
        if ("IsActive".equals(column) || "IsStream".equals(column) || "TargetIsStream".equals(column) || "IsExcluded".equals(column)) {
            return normalizeBoolean(trimmed, value);
        }
        if ("ChangeType".equals(column)) {
            return normalizeChangeType(trimmed, value);
        }
        return value;
    }

    private static String normalizeDay(String trimmed, String fallback) {
        String upper = trimmed.toUpperCase(RU);
        if ("MONDAY".equals(upper) || "ПОНЕДЕЛЬНИК".equals(upper) || "ПН".equals(upper)) return "MONDAY";
        if ("TUESDAY".equals(upper) || "ВТОРНИК".equals(upper) || "ВТ".equals(upper)) return "TUESDAY";
        if ("WEDNESDAY".equals(upper) || "СРЕДА".equals(upper) || "СР".equals(upper)) return "WEDNESDAY";
        if ("THURSDAY".equals(upper) || "ЧЕТВЕРГ".equals(upper) || "ЧТ".equals(upper)) return "THURSDAY";
        if ("FRIDAY".equals(upper) || "ПЯТНИЦА".equals(upper) || "ПТ".equals(upper)) return "FRIDAY";
        if ("SATURDAY".equals(upper) || "СУББОТА".equals(upper) || "СБ".equals(upper)) return "SATURDAY";
        return fallback;
    }

    private static String normalizeWeekType(String trimmed, String fallback) {
        String upper = trimmed.toUpperCase(RU);
        if ("BOTH".equals(upper) || "ОБЕ НЕДЕЛИ".equals(upper) || "ОБЕ".equals(upper)) return "BOTH";
        if ("NUMERATOR".equals(upper) || "ЧИСЛИТЕЛЬ".equals(upper)) return "NUMERATOR";
        if ("DENOMINATOR".equals(upper) || "ЗНАМЕНАТЕЛЬ".equals(upper)) return "DENOMINATOR";
        return fallback;
    }

    private static String normalizeBoolean(String trimmed, String fallback) {
        if ("true".equalsIgnoreCase(trimmed) || "Да".equalsIgnoreCase(trimmed) || "Истина".equalsIgnoreCase(trimmed)) {
            return "true";
        }
        if ("false".equalsIgnoreCase(trimmed) || "Нет".equalsIgnoreCase(trimmed) || "Ложь".equalsIgnoreCase(trimmed)) {
            return "false";
        }
        return fallback;
    }

    private static String normalizeChangeType(String trimmed, String fallback) {
        String upper = trimmed.toUpperCase(RU);
        if ("CHANGE".equals(upper) || "ЗАМЕНА".equals(upper)) return "CHANGE";
        if ("CANCEL".equals(upper) || "ОТМЕНА".equals(upper)) return "CANCEL";
        if ("MOVE".equals(upper) || "ПЕРЕНОС".equals(upper)) return "MOVE";
        return fallback;
    }
}
