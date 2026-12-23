package ru.bgtu.schedule.db;

import androidx.annotation.NonNull;
import androidx.room.Entity;
import androidx.room.PrimaryKey;

/** Метаданные активного кэшированного пакета расписания (схема 1.1). */
@Entity(tableName = "package_metadata")
public class PackageMetadataEntity {
    @PrimaryKey
    public int id = 1;

    @NonNull
    public String datasetId = "";

    @NonNull
    public String publishedAt = "";

    public String termStart;
    public String termEnd;

    @NonNull
    public String weekAnchor = "";

    public boolean anchorNumerator;
    public long cachedAtMillis;
}
