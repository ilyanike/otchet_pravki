package ru.bgtu.schedule.db;

import android.content.Context;

import androidx.room.Database;
import androidx.room.Room;
import androidx.room.RoomDatabase;

/** Локальная база данных SQLite (Room) для автономного хранения пакета расписания. */
@Database(
        entities = {
                PackageMetadataEntity.class,
                DictionaryRecordEntity.class,
                ScheduleLessonEntity.class,
                ReplacementRecordEntity.class
        },
        version = 1,
        exportSchema = false
)
public abstract class AppDatabase extends RoomDatabase {
    public abstract ScheduleDao scheduleDao();

    private static volatile AppDatabase instance;

    public static AppDatabase getInstance(Context context) {
        if (instance == null) {
            synchronized (AppDatabase.class) {
                if (instance == null) {
                    instance = Room.databaseBuilder(
                            context.getApplicationContext(),
                            AppDatabase.class,
                            "schedule_cache.db"
                    ).build();
                }
            }
        }
        return instance;
    }
}
