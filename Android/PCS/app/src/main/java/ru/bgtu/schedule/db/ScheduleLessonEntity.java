package ru.bgtu.schedule.db;

import androidx.annotation.NonNull;
import androidx.room.Entity;
import androidx.room.PrimaryKey;

/** Запись базового семестрового расписания в локальной БД Room. */
@Entity(tableName = "schedule_lessons")
public class ScheduleLessonEntity {
    @PrimaryKey
    @NonNull
    public String scheduleId = "";

    @NonNull
    public String dayOfWeek = "";

    @NonNull
    public String weekType = "";

    public int pairNumber;

    @NonNull
    public String startTime = "";

    @NonNull
    public String endTime = "";

    @NonNull
    public String groupId = "";

    public String subgroupId;

    @NonNull
    public String subjectId = "";

    @NonNull
    public String lessonTypeId = "";

    public boolean isStream;
    public String streamId;

    @NonNull
    public String teacherIdsPacked = "";

    @NonNull
    public String roomIdsPacked = "";

    public String comment;
}
