package ru.bgtu.schedule.db;

import androidx.room.Dao;
import androidx.room.Delete;
import androidx.room.Insert;
import androidx.room.OnConflictStrategy;
import androidx.room.Query;
import androidx.room.Transaction;

import java.util.List;

/** DAO-интерфейс для атомарного чтения и сохранения кэшированного расписания в Room. */
@Dao
public interface ScheduleDao {
    @Query("SELECT * FROM package_metadata WHERE id = 1 LIMIT 1")
    PackageMetadataEntity getMetadata();

    @Query("SELECT * FROM dictionary_records")
    List<DictionaryRecordEntity> getAllDictionaries();

    @Query("SELECT * FROM schedule_lessons")
    List<ScheduleLessonEntity> getAllLessons();

    @Query("SELECT * FROM schedule_lessons WHERE groupId = :groupId ORDER BY dayOfWeek, pairNumber")
    List<ScheduleLessonEntity> getLessonsForGroup(String groupId);

    @Query("SELECT * FROM replacement_records")
    List<ReplacementRecordEntity> getAllReplacements();

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    void insertMetadata(PackageMetadataEntity metadata);

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    void insertDictionaries(List<DictionaryRecordEntity> records);

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    void insertLessons(List<ScheduleLessonEntity> lessons);

    @Insert(onConflict = OnConflictStrategy.REPLACE)
    void insertReplacements(List<ReplacementRecordEntity> replacements);

    @Delete
    void deleteLesson(ScheduleLessonEntity lesson);

    @Query("DELETE FROM package_metadata")
    void clearMetadata();

    @Query("DELETE FROM dictionary_records")
    void clearDictionaries();

    @Query("DELETE FROM schedule_lessons")
    void clearLessons();

    @Query("DELETE FROM replacement_records")
    void clearReplacements();

    @Transaction
    default void replacePackage(
            PackageMetadataEntity metadata,
            List<DictionaryRecordEntity> dictionaries,
            List<ScheduleLessonEntity> lessons,
            List<ReplacementRecordEntity> replacements) {
        clearReplacements();
        clearLessons();
        clearDictionaries();
        clearMetadata();
        insertMetadata(metadata);
        insertDictionaries(dictionaries);
        insertLessons(lessons);
        insertReplacements(replacements);
    }
}
