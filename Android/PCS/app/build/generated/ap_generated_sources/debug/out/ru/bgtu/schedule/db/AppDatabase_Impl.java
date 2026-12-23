package ru.bgtu.schedule.db;

import androidx.annotation.NonNull;
import androidx.room.DatabaseConfiguration;
import androidx.room.InvalidationTracker;
import androidx.room.RoomDatabase;
import androidx.room.RoomOpenHelper;
import androidx.room.migration.AutoMigrationSpec;
import androidx.room.migration.Migration;
import androidx.room.util.DBUtil;
import androidx.room.util.TableInfo;
import androidx.sqlite.db.SupportSQLiteDatabase;
import androidx.sqlite.db.SupportSQLiteOpenHelper;
import java.lang.Class;
import java.lang.Override;
import java.lang.String;
import java.lang.SuppressWarnings;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import javax.annotation.processing.Generated;

@Generated("androidx.room.RoomProcessor")
@SuppressWarnings({"unchecked", "deprecation"})
public final class AppDatabase_Impl extends AppDatabase {
  private volatile ScheduleDao _scheduleDao;

  @Override
  @NonNull
  protected SupportSQLiteOpenHelper createOpenHelper(@NonNull final DatabaseConfiguration config) {
    final SupportSQLiteOpenHelper.Callback _openCallback = new RoomOpenHelper(config, new RoomOpenHelper.Delegate(1) {
      @Override
      public void createAllTables(@NonNull final SupportSQLiteDatabase db) {
        db.execSQL("CREATE TABLE IF NOT EXISTS `package_metadata` (`id` INTEGER NOT NULL, `datasetId` TEXT NOT NULL, `publishedAt` TEXT NOT NULL, `termStart` TEXT, `termEnd` TEXT, `weekAnchor` TEXT NOT NULL, `anchorNumerator` INTEGER NOT NULL, `cachedAtMillis` INTEGER NOT NULL, PRIMARY KEY(`id`))");
        db.execSQL("CREATE TABLE IF NOT EXISTS `dictionary_records` (`pk` TEXT NOT NULL, `kind` TEXT NOT NULL, `itemId` TEXT NOT NULL, `primaryText` TEXT, `secondaryText` TEXT, `flagValue` INTEGER NOT NULL, `active` INTEGER NOT NULL, PRIMARY KEY(`pk`))");
        db.execSQL("CREATE TABLE IF NOT EXISTS `schedule_lessons` (`scheduleId` TEXT NOT NULL, `dayOfWeek` TEXT NOT NULL, `weekType` TEXT NOT NULL, `pairNumber` INTEGER NOT NULL, `startTime` TEXT NOT NULL, `endTime` TEXT NOT NULL, `groupId` TEXT NOT NULL, `subgroupId` TEXT, `subjectId` TEXT NOT NULL, `lessonTypeId` TEXT NOT NULL, `isStream` INTEGER NOT NULL, `streamId` TEXT, `teacherIdsPacked` TEXT NOT NULL, `roomIdsPacked` TEXT NOT NULL, `comment` TEXT, PRIMARY KEY(`scheduleId`))");
        db.execSQL("CREATE TABLE IF NOT EXISTS `replacement_records` (`replacementId` TEXT NOT NULL, `rootScheduleId` TEXT NOT NULL, `previousId` TEXT, `revisionNumber` INTEGER NOT NULL, `changeType` TEXT NOT NULL, `sourceDate` TEXT NOT NULL, `sourcePair` INTEGER NOT NULL, `groupId` TEXT NOT NULL, `subgroupId` TEXT, `targetDate` TEXT, `targetPair` INTEGER, `targetSubjectId` TEXT, `targetLessonTypeId` TEXT, `targetIsStream` INTEGER NOT NULL, `targetStreamId` TEXT, `teacherIdsPacked` TEXT NOT NULL, `roomIdsPacked` TEXT NOT NULL, `comment` TEXT, PRIMARY KEY(`replacementId`))");
        db.execSQL("CREATE TABLE IF NOT EXISTS room_master_table (id INTEGER PRIMARY KEY,identity_hash TEXT)");
        db.execSQL("INSERT OR REPLACE INTO room_master_table (id,identity_hash) VALUES(42, 'ccf1be4c7d3b531102510c0c7e6258e7')");
      }

      @Override
      public void dropAllTables(@NonNull final SupportSQLiteDatabase db) {
        db.execSQL("DROP TABLE IF EXISTS `package_metadata`");
        db.execSQL("DROP TABLE IF EXISTS `dictionary_records`");
        db.execSQL("DROP TABLE IF EXISTS `schedule_lessons`");
        db.execSQL("DROP TABLE IF EXISTS `replacement_records`");
        final List<? extends RoomDatabase.Callback> _callbacks = mCallbacks;
        if (_callbacks != null) {
          for (RoomDatabase.Callback _callback : _callbacks) {
            _callback.onDestructiveMigration(db);
          }
        }
      }

      @Override
      public void onCreate(@NonNull final SupportSQLiteDatabase db) {
        final List<? extends RoomDatabase.Callback> _callbacks = mCallbacks;
        if (_callbacks != null) {
          for (RoomDatabase.Callback _callback : _callbacks) {
            _callback.onCreate(db);
          }
        }
      }

      @Override
      public void onOpen(@NonNull final SupportSQLiteDatabase db) {
        mDatabase = db;
        internalInitInvalidationTracker(db);
        final List<? extends RoomDatabase.Callback> _callbacks = mCallbacks;
        if (_callbacks != null) {
          for (RoomDatabase.Callback _callback : _callbacks) {
            _callback.onOpen(db);
          }
        }
      }

      @Override
      public void onPreMigrate(@NonNull final SupportSQLiteDatabase db) {
        DBUtil.dropFtsSyncTriggers(db);
      }

      @Override
      public void onPostMigrate(@NonNull final SupportSQLiteDatabase db) {
      }

      @Override
      @NonNull
      public RoomOpenHelper.ValidationResult onValidateSchema(
          @NonNull final SupportSQLiteDatabase db) {
        final HashMap<String, TableInfo.Column> _columnsPackageMetadata = new HashMap<String, TableInfo.Column>(8);
        _columnsPackageMetadata.put("id", new TableInfo.Column("id", "INTEGER", true, 1, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsPackageMetadata.put("datasetId", new TableInfo.Column("datasetId", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsPackageMetadata.put("publishedAt", new TableInfo.Column("publishedAt", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsPackageMetadata.put("termStart", new TableInfo.Column("termStart", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsPackageMetadata.put("termEnd", new TableInfo.Column("termEnd", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsPackageMetadata.put("weekAnchor", new TableInfo.Column("weekAnchor", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsPackageMetadata.put("anchorNumerator", new TableInfo.Column("anchorNumerator", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsPackageMetadata.put("cachedAtMillis", new TableInfo.Column("cachedAtMillis", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        final HashSet<TableInfo.ForeignKey> _foreignKeysPackageMetadata = new HashSet<TableInfo.ForeignKey>(0);
        final HashSet<TableInfo.Index> _indicesPackageMetadata = new HashSet<TableInfo.Index>(0);
        final TableInfo _infoPackageMetadata = new TableInfo("package_metadata", _columnsPackageMetadata, _foreignKeysPackageMetadata, _indicesPackageMetadata);
        final TableInfo _existingPackageMetadata = TableInfo.read(db, "package_metadata");
        if (!_infoPackageMetadata.equals(_existingPackageMetadata)) {
          return new RoomOpenHelper.ValidationResult(false, "package_metadata(ru.bgtu.schedule.db.PackageMetadataEntity).\n"
                  + " Expected:\n" + _infoPackageMetadata + "\n"
                  + " Found:\n" + _existingPackageMetadata);
        }
        final HashMap<String, TableInfo.Column> _columnsDictionaryRecords = new HashMap<String, TableInfo.Column>(7);
        _columnsDictionaryRecords.put("pk", new TableInfo.Column("pk", "TEXT", true, 1, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsDictionaryRecords.put("kind", new TableInfo.Column("kind", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsDictionaryRecords.put("itemId", new TableInfo.Column("itemId", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsDictionaryRecords.put("primaryText", new TableInfo.Column("primaryText", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsDictionaryRecords.put("secondaryText", new TableInfo.Column("secondaryText", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsDictionaryRecords.put("flagValue", new TableInfo.Column("flagValue", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsDictionaryRecords.put("active", new TableInfo.Column("active", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        final HashSet<TableInfo.ForeignKey> _foreignKeysDictionaryRecords = new HashSet<TableInfo.ForeignKey>(0);
        final HashSet<TableInfo.Index> _indicesDictionaryRecords = new HashSet<TableInfo.Index>(0);
        final TableInfo _infoDictionaryRecords = new TableInfo("dictionary_records", _columnsDictionaryRecords, _foreignKeysDictionaryRecords, _indicesDictionaryRecords);
        final TableInfo _existingDictionaryRecords = TableInfo.read(db, "dictionary_records");
        if (!_infoDictionaryRecords.equals(_existingDictionaryRecords)) {
          return new RoomOpenHelper.ValidationResult(false, "dictionary_records(ru.bgtu.schedule.db.DictionaryRecordEntity).\n"
                  + " Expected:\n" + _infoDictionaryRecords + "\n"
                  + " Found:\n" + _existingDictionaryRecords);
        }
        final HashMap<String, TableInfo.Column> _columnsScheduleLessons = new HashMap<String, TableInfo.Column>(15);
        _columnsScheduleLessons.put("scheduleId", new TableInfo.Column("scheduleId", "TEXT", true, 1, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("dayOfWeek", new TableInfo.Column("dayOfWeek", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("weekType", new TableInfo.Column("weekType", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("pairNumber", new TableInfo.Column("pairNumber", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("startTime", new TableInfo.Column("startTime", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("endTime", new TableInfo.Column("endTime", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("groupId", new TableInfo.Column("groupId", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("subgroupId", new TableInfo.Column("subgroupId", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("subjectId", new TableInfo.Column("subjectId", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("lessonTypeId", new TableInfo.Column("lessonTypeId", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("isStream", new TableInfo.Column("isStream", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("streamId", new TableInfo.Column("streamId", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("teacherIdsPacked", new TableInfo.Column("teacherIdsPacked", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("roomIdsPacked", new TableInfo.Column("roomIdsPacked", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsScheduleLessons.put("comment", new TableInfo.Column("comment", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        final HashSet<TableInfo.ForeignKey> _foreignKeysScheduleLessons = new HashSet<TableInfo.ForeignKey>(0);
        final HashSet<TableInfo.Index> _indicesScheduleLessons = new HashSet<TableInfo.Index>(0);
        final TableInfo _infoScheduleLessons = new TableInfo("schedule_lessons", _columnsScheduleLessons, _foreignKeysScheduleLessons, _indicesScheduleLessons);
        final TableInfo _existingScheduleLessons = TableInfo.read(db, "schedule_lessons");
        if (!_infoScheduleLessons.equals(_existingScheduleLessons)) {
          return new RoomOpenHelper.ValidationResult(false, "schedule_lessons(ru.bgtu.schedule.db.ScheduleLessonEntity).\n"
                  + " Expected:\n" + _infoScheduleLessons + "\n"
                  + " Found:\n" + _existingScheduleLessons);
        }
        final HashMap<String, TableInfo.Column> _columnsReplacementRecords = new HashMap<String, TableInfo.Column>(18);
        _columnsReplacementRecords.put("replacementId", new TableInfo.Column("replacementId", "TEXT", true, 1, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("rootScheduleId", new TableInfo.Column("rootScheduleId", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("previousId", new TableInfo.Column("previousId", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("revisionNumber", new TableInfo.Column("revisionNumber", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("changeType", new TableInfo.Column("changeType", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("sourceDate", new TableInfo.Column("sourceDate", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("sourcePair", new TableInfo.Column("sourcePair", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("groupId", new TableInfo.Column("groupId", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("subgroupId", new TableInfo.Column("subgroupId", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("targetDate", new TableInfo.Column("targetDate", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("targetPair", new TableInfo.Column("targetPair", "INTEGER", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("targetSubjectId", new TableInfo.Column("targetSubjectId", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("targetLessonTypeId", new TableInfo.Column("targetLessonTypeId", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("targetIsStream", new TableInfo.Column("targetIsStream", "INTEGER", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("targetStreamId", new TableInfo.Column("targetStreamId", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("teacherIdsPacked", new TableInfo.Column("teacherIdsPacked", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("roomIdsPacked", new TableInfo.Column("roomIdsPacked", "TEXT", true, 0, null, TableInfo.CREATED_FROM_ENTITY));
        _columnsReplacementRecords.put("comment", new TableInfo.Column("comment", "TEXT", false, 0, null, TableInfo.CREATED_FROM_ENTITY));
        final HashSet<TableInfo.ForeignKey> _foreignKeysReplacementRecords = new HashSet<TableInfo.ForeignKey>(0);
        final HashSet<TableInfo.Index> _indicesReplacementRecords = new HashSet<TableInfo.Index>(0);
        final TableInfo _infoReplacementRecords = new TableInfo("replacement_records", _columnsReplacementRecords, _foreignKeysReplacementRecords, _indicesReplacementRecords);
        final TableInfo _existingReplacementRecords = TableInfo.read(db, "replacement_records");
        if (!_infoReplacementRecords.equals(_existingReplacementRecords)) {
          return new RoomOpenHelper.ValidationResult(false, "replacement_records(ru.bgtu.schedule.db.ReplacementRecordEntity).\n"
                  + " Expected:\n" + _infoReplacementRecords + "\n"
                  + " Found:\n" + _existingReplacementRecords);
        }
        return new RoomOpenHelper.ValidationResult(true, null);
      }
    }, "ccf1be4c7d3b531102510c0c7e6258e7", "31882ec3d971d98268ad4631f10a1a7d");
    final SupportSQLiteOpenHelper.Configuration _sqliteConfig = SupportSQLiteOpenHelper.Configuration.builder(config.context).name(config.name).callback(_openCallback).build();
    final SupportSQLiteOpenHelper _helper = config.sqliteOpenHelperFactory.create(_sqliteConfig);
    return _helper;
  }

  @Override
  @NonNull
  protected InvalidationTracker createInvalidationTracker() {
    final HashMap<String, String> _shadowTablesMap = new HashMap<String, String>(0);
    final HashMap<String, Set<String>> _viewTables = new HashMap<String, Set<String>>(0);
    return new InvalidationTracker(this, _shadowTablesMap, _viewTables, "package_metadata","dictionary_records","schedule_lessons","replacement_records");
  }

  @Override
  public void clearAllTables() {
    super.assertNotMainThread();
    final SupportSQLiteDatabase _db = super.getOpenHelper().getWritableDatabase();
    try {
      super.beginTransaction();
      _db.execSQL("DELETE FROM `package_metadata`");
      _db.execSQL("DELETE FROM `dictionary_records`");
      _db.execSQL("DELETE FROM `schedule_lessons`");
      _db.execSQL("DELETE FROM `replacement_records`");
      super.setTransactionSuccessful();
    } finally {
      super.endTransaction();
      _db.query("PRAGMA wal_checkpoint(FULL)").close();
      if (!_db.inTransaction()) {
        _db.execSQL("VACUUM");
      }
    }
  }

  @Override
  @NonNull
  protected Map<Class<?>, List<Class<?>>> getRequiredTypeConverters() {
    final HashMap<Class<?>, List<Class<?>>> _typeConvertersMap = new HashMap<Class<?>, List<Class<?>>>();
    _typeConvertersMap.put(ScheduleDao.class, ScheduleDao_Impl.getRequiredConverters());
    return _typeConvertersMap;
  }

  @Override
  @NonNull
  public Set<Class<? extends AutoMigrationSpec>> getRequiredAutoMigrationSpecs() {
    final HashSet<Class<? extends AutoMigrationSpec>> _autoMigrationSpecsSet = new HashSet<Class<? extends AutoMigrationSpec>>();
    return _autoMigrationSpecsSet;
  }

  @Override
  @NonNull
  public List<Migration> getAutoMigrations(
      @NonNull final Map<Class<? extends AutoMigrationSpec>, AutoMigrationSpec> autoMigrationSpecs) {
    final List<Migration> _autoMigrations = new ArrayList<Migration>();
    return _autoMigrations;
  }

  @Override
  public ScheduleDao scheduleDao() {
    if (_scheduleDao != null) {
      return _scheduleDao;
    } else {
      synchronized(this) {
        if(_scheduleDao == null) {
          _scheduleDao = new ScheduleDao_Impl(this);
        }
        return _scheduleDao;
      }
    }
  }
}
