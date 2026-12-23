package ru.bgtu.schedule.db;

import androidx.annotation.NonNull;
import androidx.room.Entity;
import androidx.room.PrimaryKey;

/** Запись изменения, отмены или переноса занятия в локальной БД Room. */
@Entity(tableName = "replacement_records")
public class ReplacementRecordEntity {
    @PrimaryKey
    @NonNull
    public String replacementId = "";

    @NonNull
    public String rootScheduleId = "";

    public String previousId;
    public int revisionNumber;

    @NonNull
    public String changeType = "";

    @NonNull
    public String sourceDate = "";

    public int sourcePair;

    @NonNull
    public String groupId = "";

    public String subgroupId;
    public String targetDate;
    public Integer targetPair;
    public String targetSubjectId;
    public String targetLessonTypeId;
    public boolean targetIsStream;
    public String targetStreamId;

    @NonNull
    public String teacherIdsPacked = "";

    @NonNull
    public String roomIdsPacked = "";

    public String comment;
}
