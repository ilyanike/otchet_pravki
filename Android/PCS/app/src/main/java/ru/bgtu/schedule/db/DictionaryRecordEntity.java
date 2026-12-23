package ru.bgtu.schedule.db;

import androidx.annotation.NonNull;
import androidx.room.Entity;
import androidx.room.PrimaryKey;

/** Унифицированная запись справочников, звонков и календаря недель схемы 1.1. */
@Entity(tableName = "dictionary_records")
public class DictionaryRecordEntity {
    @PrimaryKey
    @NonNull
    public String pk = "";

    @NonNull
    public String kind = "";

    @NonNull
    public String itemId = "";

    public String primaryText;
    public String secondaryText;
    public boolean flagValue;
    public boolean active;
}
