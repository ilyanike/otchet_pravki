package ru.bgtu.schedule;

import android.content.Context;

import androidx.room.Room;
import androidx.test.core.app.ApplicationProvider;
import androidx.test.ext.junit.runners.AndroidJUnit4;

import org.junit.After;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;

import java.time.LocalDate;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

import ru.bgtu.schedule.db.AppDatabase;
import ru.bgtu.schedule.db.PackageMetadataEntity;
import ru.bgtu.schedule.db.ScheduleDao;
import ru.bgtu.schedule.db.ScheduleLessonEntity;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNotNull;
import static org.junit.Assert.assertTrue;

/** Интеграционные и сквозные тесты локальной БД Room (inMemoryDatabaseBuilder). */
@RunWith(AndroidJUnit4.class)
public class RoomScheduleDatabaseTest {
    private AppDatabase db;
    private ScheduleDao dao;

    @Before
    public void createDb() {
        Context context = ApplicationProvider.getApplicationContext();
        db = Room.inMemoryDatabaseBuilder(context, AppDatabase.class)
                .allowMainThreadQueries()
                .build();
        dao = db.scheduleDao();
    }

    @After
    public void closeDb() {
        db.close();
    }

    @Test
    public void insertAndReadScheduleLessonInMemory() {
        ScheduleLessonEntity entity = new ScheduleLessonEntity();
        entity.scheduleId = "s1";
        entity.dayOfWeek = "MONDAY";
        entity.weekType = "BOTH";
        entity.pairNumber = 1;
        entity.startTime = "09:00";
        entity.endTime = "10:35";
        entity.groupId = "g1";
        entity.subjectId = "sub1";
        entity.lessonTypeId = "lt1";
        entity.teacherIdsPacked = "t1";
        entity.roomIdsPacked = "r1";

        dao.insertLessons(Collections.singletonList(entity));
        List<ScheduleLessonEntity> loaded = dao.getLessonsForGroup("g1");
        assertEquals(1, loaded.size());
        assertEquals("s1", loaded.get(0).scheduleId);
        assertEquals(1, loaded.get(0).pairNumber);
    }

    @Test
    public void deleteLessonRemovesRecordFromRoom() {
        ScheduleLessonEntity entity = new ScheduleLessonEntity();
        entity.scheduleId = "s-del";
        entity.dayOfWeek = "TUESDAY";
        entity.weekType = "NUMERATOR";
        entity.pairNumber = 2;
        entity.startTime = "10:50";
        entity.endTime = "12:25";
        entity.groupId = "g1";
        entity.subjectId = "sub1";
        entity.lessonTypeId = "lt1";
        entity.teacherIdsPacked = "t1";
        entity.roomIdsPacked = "r1";

        dao.insertLessons(Collections.singletonList(entity));
        assertEquals(1, dao.getAllLessons().size());

        dao.deleteLesson(entity);
        assertTrue(dao.getAllLessons().isEmpty());
    }

    @Test
    public void endToEndPackageRoundTripThroughRoomPreservesSchedulesAndMoves() throws Exception {
        Map<String, List<List<String>>> tables = sampleTables();
        SchedulePackage parsed = SchedulePackage.parse(tables);
        parsed.saveToRoom(dao, 1733558400000L);

        PackageMetadataEntity meta = dao.getMetadata();
        assertNotNull(meta);
        assertEquals("ds-room-1", meta.datasetId);

        SchedulePackage restored = SchedulePackage.loadFromRoom(dao);
        assertNotNull(restored);
        assertEquals(1, restored.lessons.size());
        assertEquals(0, restored.forGroupOn("g1", LocalDate.parse("2026-12-07")).size());
        List<SchedulePackage.RenderedLesson> moved = restored.forGroupOn("g1", LocalDate.parse("2026-12-14"));
        assertEquals(2, moved.size());
        assertEquals(2, moved.get(1).pair);
        assertEquals("Математика", moved.get(1).subject);
    }

    private static Map<String, List<List<String>>> sampleTables() {
        Map<String, List<List<String>>> t = new HashMap<>();
        t.put("Manifest", Arrays.asList(
                Arrays.asList("SchemaVersion", "DatasetId", "AcademicYear", "Semester", "TermStartDate", "TermEndDate", "PublishedAt", "WeekAnchorDate", "AnchorWeekType"),
                Arrays.asList("1.1", "ds-room-1", "2026/27", "1", "2026-12-01", "2026-12-31", "2026-12-07T08:00:00+03:00", "2026-12-07", "NUMERATOR")
        ));
        t.put("WeekCalendar", Collections.singletonList(Arrays.asList("WeekStartDate", "IsExcluded", "WeekTypeOverride")));
        t.put("BellSchedule", Arrays.asList(
                Arrays.asList("DayOfWeek", "PairNumber", "StartTime", "EndTime"),
                Arrays.asList("MONDAY", "1", "09:00", "10:35"),
                Arrays.asList("MONDAY", "2", "10:50", "12:25")
        ));
        t.put("Groups", Arrays.asList(
                Arrays.asList("GroupId", "FullName", "ShortName", "Course", "Specialty", "StudyForm", "IsActive"),
                Arrays.asList("g1", "26-ТМ", "26-ТМ", "1", "15.02.16", "FULL_TIME", "true")
        ));
        t.put("Teachers", Arrays.asList(
                Arrays.asList("TeacherId", "LastName", "FirstName", "MiddleName", "DisplayName", "IsActive", "Notes"),
                Arrays.asList("t1", "Иванов", "Иван", "", "Иванов И.", "true", "")
        ));
        t.put("LessonTypes", Arrays.asList(
                Arrays.asList("LessonTypeId", "Name", "IsActive", "Sequence", "Notes"),
                Arrays.asList("lt1", "Лекция", "true", "0", "")
        ));
        t.put("Subjects", Arrays.asList(
                Arrays.asList("SubjectId", "FullName", "ShortName", "Code", "LessonTypeId", "IsStream", "Notes"),
                Arrays.asList("sub1", "Математика", "Мат.", "", "lt1", "false", "")
        ));
        t.put("RoomTypes", Arrays.asList(
                Arrays.asList("RoomTypeId", "Name", "IsActive", "Sequence", "Notes"),
                Arrays.asList("rt1", "Аудитория", "true", "0", "")
        ));
        t.put("Rooms", Arrays.asList(
                Arrays.asList("RoomId", "OriginalName", "RoomNumber", "Building", "RoomTypeId", "Description", "Capacity", "IsActive"),
                Arrays.asList("r1", "203", "203", "", "rt1", "", "", "true")
        ));
        t.put("Subgroups", Collections.singletonList(Arrays.asList("SubgroupId", "GroupId", "Name", "IsActive")));
        t.put("Schedule", Arrays.asList(
                Arrays.asList("ScheduleId", "DayOfWeek", "WeekType", "PairNumber", "StartTime", "EndTime", "GroupId", "SubgroupId", "SubjectId", "LessonTypeId", "IsStream", "StreamSessionId", "Comment"),
                Arrays.asList("s1", "MONDAY", "BOTH", "1", "09:00", "10:35", "g1", "", "sub1", "lt1", "false", "", "")
        ));
        t.put("ScheduleTeachers", Arrays.asList(
                Arrays.asList("ScheduleId", "TeacherId", "Sequence"),
                Arrays.asList("s1", "t1", "0")
        ));
        t.put("ScheduleRooms", Arrays.asList(
                Arrays.asList("ScheduleId", "RoomId", "Sequence"),
                Arrays.asList("s1", "r1", "0")
        ));
        t.put("Replacements", Arrays.asList(
                Arrays.asList("ReplacementId", "RootScheduleId", "PreviousReplacementId", "RevisionNumber", "ChangeType", "SourceDate", "SourcePairNumber", "GroupId", "SubgroupId", "TargetDate", "TargetPairNumber", "TargetSubjectId", "TargetLessonTypeId", "TargetIsStream", "TargetStreamSessionId", "Comment", "RecordedAt"),
                Arrays.asList("rep1", "s1", "", "1", "MOVE", "2026-12-07", "1", "g1", "", "2026-12-14", "2", "sub1", "lt1", "false", "", "", "2026-12-07T08:00:00+03:00")
        ));
        t.put("ReplacementTeachers", Arrays.asList(
                Arrays.asList("ReplacementId", "TeacherId", "Sequence"),
                Arrays.asList("rep1", "t1", "0")
        ));
        t.put("ReplacementRooms", Arrays.asList(
                Arrays.asList("ReplacementId", "RoomId", "Sequence"),
                Arrays.asList("rep1", "r1", "0")
        ));
        return t;
    }
}
