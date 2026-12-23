package ru.bgtu.schedule.db;

import android.database.Cursor;
import androidx.annotation.NonNull;
import androidx.room.EntityDeletionOrUpdateAdapter;
import androidx.room.EntityInsertionAdapter;
import androidx.room.RoomDatabase;
import androidx.room.RoomSQLiteQuery;
import androidx.room.SharedSQLiteStatement;
import androidx.room.util.CursorUtil;
import androidx.room.util.DBUtil;
import androidx.sqlite.db.SupportSQLiteStatement;
import java.lang.Class;
import java.lang.Override;
import java.lang.String;
import java.lang.SuppressWarnings;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import javax.annotation.processing.Generated;

@Generated("androidx.room.RoomProcessor")
@SuppressWarnings({"unchecked", "deprecation"})
public final class ScheduleDao_Impl implements ScheduleDao {
  private final RoomDatabase __db;

  private final EntityInsertionAdapter<PackageMetadataEntity> __insertionAdapterOfPackageMetadataEntity;

  private final EntityInsertionAdapter<DictionaryRecordEntity> __insertionAdapterOfDictionaryRecordEntity;

  private final EntityInsertionAdapter<ScheduleLessonEntity> __insertionAdapterOfScheduleLessonEntity;

  private final EntityInsertionAdapter<ReplacementRecordEntity> __insertionAdapterOfReplacementRecordEntity;

  private final EntityDeletionOrUpdateAdapter<ScheduleLessonEntity> __deletionAdapterOfScheduleLessonEntity;

  private final SharedSQLiteStatement __preparedStmtOfClearMetadata;

  private final SharedSQLiteStatement __preparedStmtOfClearDictionaries;

  private final SharedSQLiteStatement __preparedStmtOfClearLessons;

  private final SharedSQLiteStatement __preparedStmtOfClearReplacements;

  public ScheduleDao_Impl(@NonNull final RoomDatabase __db) {
    this.__db = __db;
    this.__insertionAdapterOfPackageMetadataEntity = new EntityInsertionAdapter<PackageMetadataEntity>(__db) {
      @Override
      @NonNull
      protected String createQuery() {
        return "INSERT OR REPLACE INTO `package_metadata` (`id`,`datasetId`,`publishedAt`,`termStart`,`termEnd`,`weekAnchor`,`anchorNumerator`,`cachedAtMillis`) VALUES (?,?,?,?,?,?,?,?)";
      }

      @Override
      protected void bind(@NonNull final SupportSQLiteStatement statement,
          final PackageMetadataEntity entity) {
        statement.bindLong(1, entity.id);
        if (entity.datasetId == null) {
          statement.bindNull(2);
        } else {
          statement.bindString(2, entity.datasetId);
        }
        if (entity.publishedAt == null) {
          statement.bindNull(3);
        } else {
          statement.bindString(3, entity.publishedAt);
        }
        if (entity.termStart == null) {
          statement.bindNull(4);
        } else {
          statement.bindString(4, entity.termStart);
        }
        if (entity.termEnd == null) {
          statement.bindNull(5);
        } else {
          statement.bindString(5, entity.termEnd);
        }
        if (entity.weekAnchor == null) {
          statement.bindNull(6);
        } else {
          statement.bindString(6, entity.weekAnchor);
        }
        final int _tmp = entity.anchorNumerator ? 1 : 0;
        statement.bindLong(7, _tmp);
        statement.bindLong(8, entity.cachedAtMillis);
      }
    };
    this.__insertionAdapterOfDictionaryRecordEntity = new EntityInsertionAdapter<DictionaryRecordEntity>(__db) {
      @Override
      @NonNull
      protected String createQuery() {
        return "INSERT OR REPLACE INTO `dictionary_records` (`pk`,`kind`,`itemId`,`primaryText`,`secondaryText`,`flagValue`,`active`) VALUES (?,?,?,?,?,?,?)";
      }

      @Override
      protected void bind(@NonNull final SupportSQLiteStatement statement,
          final DictionaryRecordEntity entity) {
        if (entity.pk == null) {
          statement.bindNull(1);
        } else {
          statement.bindString(1, entity.pk);
        }
        if (entity.kind == null) {
          statement.bindNull(2);
        } else {
          statement.bindString(2, entity.kind);
        }
        if (entity.itemId == null) {
          statement.bindNull(3);
        } else {
          statement.bindString(3, entity.itemId);
        }
        if (entity.primaryText == null) {
          statement.bindNull(4);
        } else {
          statement.bindString(4, entity.primaryText);
        }
        if (entity.secondaryText == null) {
          statement.bindNull(5);
        } else {
          statement.bindString(5, entity.secondaryText);
        }
        final int _tmp = entity.flagValue ? 1 : 0;
        statement.bindLong(6, _tmp);
        final int _tmp_1 = entity.active ? 1 : 0;
        statement.bindLong(7, _tmp_1);
      }
    };
    this.__insertionAdapterOfScheduleLessonEntity = new EntityInsertionAdapter<ScheduleLessonEntity>(__db) {
      @Override
      @NonNull
      protected String createQuery() {
        return "INSERT OR REPLACE INTO `schedule_lessons` (`scheduleId`,`dayOfWeek`,`weekType`,`pairNumber`,`startTime`,`endTime`,`groupId`,`subgroupId`,`subjectId`,`lessonTypeId`,`isStream`,`streamId`,`teacherIdsPacked`,`roomIdsPacked`,`comment`) VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)";
      }

      @Override
      protected void bind(@NonNull final SupportSQLiteStatement statement,
          final ScheduleLessonEntity entity) {
        if (entity.scheduleId == null) {
          statement.bindNull(1);
        } else {
          statement.bindString(1, entity.scheduleId);
        }
        if (entity.dayOfWeek == null) {
          statement.bindNull(2);
        } else {
          statement.bindString(2, entity.dayOfWeek);
        }
        if (entity.weekType == null) {
          statement.bindNull(3);
        } else {
          statement.bindString(3, entity.weekType);
        }
        statement.bindLong(4, entity.pairNumber);
        if (entity.startTime == null) {
          statement.bindNull(5);
        } else {
          statement.bindString(5, entity.startTime);
        }
        if (entity.endTime == null) {
          statement.bindNull(6);
        } else {
          statement.bindString(6, entity.endTime);
        }
        if (entity.groupId == null) {
          statement.bindNull(7);
        } else {
          statement.bindString(7, entity.groupId);
        }
        if (entity.subgroupId == null) {
          statement.bindNull(8);
        } else {
          statement.bindString(8, entity.subgroupId);
        }
        if (entity.subjectId == null) {
          statement.bindNull(9);
        } else {
          statement.bindString(9, entity.subjectId);
        }
        if (entity.lessonTypeId == null) {
          statement.bindNull(10);
        } else {
          statement.bindString(10, entity.lessonTypeId);
        }
        final int _tmp = entity.isStream ? 1 : 0;
        statement.bindLong(11, _tmp);
        if (entity.streamId == null) {
          statement.bindNull(12);
        } else {
          statement.bindString(12, entity.streamId);
        }
        if (entity.teacherIdsPacked == null) {
          statement.bindNull(13);
        } else {
          statement.bindString(13, entity.teacherIdsPacked);
        }
        if (entity.roomIdsPacked == null) {
          statement.bindNull(14);
        } else {
          statement.bindString(14, entity.roomIdsPacked);
        }
        if (entity.comment == null) {
          statement.bindNull(15);
        } else {
          statement.bindString(15, entity.comment);
        }
      }
    };
    this.__insertionAdapterOfReplacementRecordEntity = new EntityInsertionAdapter<ReplacementRecordEntity>(__db) {
      @Override
      @NonNull
      protected String createQuery() {
        return "INSERT OR REPLACE INTO `replacement_records` (`replacementId`,`rootScheduleId`,`previousId`,`revisionNumber`,`changeType`,`sourceDate`,`sourcePair`,`groupId`,`subgroupId`,`targetDate`,`targetPair`,`targetSubjectId`,`targetLessonTypeId`,`targetIsStream`,`targetStreamId`,`teacherIdsPacked`,`roomIdsPacked`,`comment`) VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)";
      }

      @Override
      protected void bind(@NonNull final SupportSQLiteStatement statement,
          final ReplacementRecordEntity entity) {
        if (entity.replacementId == null) {
          statement.bindNull(1);
        } else {
          statement.bindString(1, entity.replacementId);
        }
        if (entity.rootScheduleId == null) {
          statement.bindNull(2);
        } else {
          statement.bindString(2, entity.rootScheduleId);
        }
        if (entity.previousId == null) {
          statement.bindNull(3);
        } else {
          statement.bindString(3, entity.previousId);
        }
        statement.bindLong(4, entity.revisionNumber);
        if (entity.changeType == null) {
          statement.bindNull(5);
        } else {
          statement.bindString(5, entity.changeType);
        }
        if (entity.sourceDate == null) {
          statement.bindNull(6);
        } else {
          statement.bindString(6, entity.sourceDate);
        }
        statement.bindLong(7, entity.sourcePair);
        if (entity.groupId == null) {
          statement.bindNull(8);
        } else {
          statement.bindString(8, entity.groupId);
        }
        if (entity.subgroupId == null) {
          statement.bindNull(9);
        } else {
          statement.bindString(9, entity.subgroupId);
        }
        if (entity.targetDate == null) {
          statement.bindNull(10);
        } else {
          statement.bindString(10, entity.targetDate);
        }
        if (entity.targetPair == null) {
          statement.bindNull(11);
        } else {
          statement.bindLong(11, entity.targetPair);
        }
        if (entity.targetSubjectId == null) {
          statement.bindNull(12);
        } else {
          statement.bindString(12, entity.targetSubjectId);
        }
        if (entity.targetLessonTypeId == null) {
          statement.bindNull(13);
        } else {
          statement.bindString(13, entity.targetLessonTypeId);
        }
        final int _tmp = entity.targetIsStream ? 1 : 0;
        statement.bindLong(14, _tmp);
        if (entity.targetStreamId == null) {
          statement.bindNull(15);
        } else {
          statement.bindString(15, entity.targetStreamId);
        }
        if (entity.teacherIdsPacked == null) {
          statement.bindNull(16);
        } else {
          statement.bindString(16, entity.teacherIdsPacked);
        }
        if (entity.roomIdsPacked == null) {
          statement.bindNull(17);
        } else {
          statement.bindString(17, entity.roomIdsPacked);
        }
        if (entity.comment == null) {
          statement.bindNull(18);
        } else {
          statement.bindString(18, entity.comment);
        }
      }
    };
    this.__deletionAdapterOfScheduleLessonEntity = new EntityDeletionOrUpdateAdapter<ScheduleLessonEntity>(__db) {
      @Override
      @NonNull
      protected String createQuery() {
        return "DELETE FROM `schedule_lessons` WHERE `scheduleId` = ?";
      }

      @Override
      protected void bind(@NonNull final SupportSQLiteStatement statement,
          final ScheduleLessonEntity entity) {
        if (entity.scheduleId == null) {
          statement.bindNull(1);
        } else {
          statement.bindString(1, entity.scheduleId);
        }
      }
    };
    this.__preparedStmtOfClearMetadata = new SharedSQLiteStatement(__db) {
      @Override
      @NonNull
      public String createQuery() {
        final String _query = "DELETE FROM package_metadata";
        return _query;
      }
    };
    this.__preparedStmtOfClearDictionaries = new SharedSQLiteStatement(__db) {
      @Override
      @NonNull
      public String createQuery() {
        final String _query = "DELETE FROM dictionary_records";
        return _query;
      }
    };
    this.__preparedStmtOfClearLessons = new SharedSQLiteStatement(__db) {
      @Override
      @NonNull
      public String createQuery() {
        final String _query = "DELETE FROM schedule_lessons";
        return _query;
      }
    };
    this.__preparedStmtOfClearReplacements = new SharedSQLiteStatement(__db) {
      @Override
      @NonNull
      public String createQuery() {
        final String _query = "DELETE FROM replacement_records";
        return _query;
      }
    };
  }

  @Override
  public void insertMetadata(final PackageMetadataEntity metadata) {
    __db.assertNotSuspendingTransaction();
    __db.beginTransaction();
    try {
      __insertionAdapterOfPackageMetadataEntity.insert(metadata);
      __db.setTransactionSuccessful();
    } finally {
      __db.endTransaction();
    }
  }

  @Override
  public void insertDictionaries(final List<DictionaryRecordEntity> records) {
    __db.assertNotSuspendingTransaction();
    __db.beginTransaction();
    try {
      __insertionAdapterOfDictionaryRecordEntity.insert(records);
      __db.setTransactionSuccessful();
    } finally {
      __db.endTransaction();
    }
  }

  @Override
  public void insertLessons(final List<ScheduleLessonEntity> lessons) {
    __db.assertNotSuspendingTransaction();
    __db.beginTransaction();
    try {
      __insertionAdapterOfScheduleLessonEntity.insert(lessons);
      __db.setTransactionSuccessful();
    } finally {
      __db.endTransaction();
    }
  }

  @Override
  public void insertReplacements(final List<ReplacementRecordEntity> replacements) {
    __db.assertNotSuspendingTransaction();
    __db.beginTransaction();
    try {
      __insertionAdapterOfReplacementRecordEntity.insert(replacements);
      __db.setTransactionSuccessful();
    } finally {
      __db.endTransaction();
    }
  }

  @Override
  public void deleteLesson(final ScheduleLessonEntity lesson) {
    __db.assertNotSuspendingTransaction();
    __db.beginTransaction();
    try {
      __deletionAdapterOfScheduleLessonEntity.handle(lesson);
      __db.setTransactionSuccessful();
    } finally {
      __db.endTransaction();
    }
  }

  @Override
  public void replacePackage(final PackageMetadataEntity metadata,
      final List<DictionaryRecordEntity> dictionaries, final List<ScheduleLessonEntity> lessons,
      final List<ReplacementRecordEntity> replacements) {
    __db.beginTransaction();
    try {
      ScheduleDao.super.replacePackage(metadata, dictionaries, lessons, replacements);
      __db.setTransactionSuccessful();
    } finally {
      __db.endTransaction();
    }
  }

  @Override
  public void clearMetadata() {
    __db.assertNotSuspendingTransaction();
    final SupportSQLiteStatement _stmt = __preparedStmtOfClearMetadata.acquire();
    try {
      __db.beginTransaction();
      try {
        _stmt.executeUpdateDelete();
        __db.setTransactionSuccessful();
      } finally {
        __db.endTransaction();
      }
    } finally {
      __preparedStmtOfClearMetadata.release(_stmt);
    }
  }

  @Override
  public void clearDictionaries() {
    __db.assertNotSuspendingTransaction();
    final SupportSQLiteStatement _stmt = __preparedStmtOfClearDictionaries.acquire();
    try {
      __db.beginTransaction();
      try {
        _stmt.executeUpdateDelete();
        __db.setTransactionSuccessful();
      } finally {
        __db.endTransaction();
      }
    } finally {
      __preparedStmtOfClearDictionaries.release(_stmt);
    }
  }

  @Override
  public void clearLessons() {
    __db.assertNotSuspendingTransaction();
    final SupportSQLiteStatement _stmt = __preparedStmtOfClearLessons.acquire();
    try {
      __db.beginTransaction();
      try {
        _stmt.executeUpdateDelete();
        __db.setTransactionSuccessful();
      } finally {
        __db.endTransaction();
      }
    } finally {
      __preparedStmtOfClearLessons.release(_stmt);
    }
  }

  @Override
  public void clearReplacements() {
    __db.assertNotSuspendingTransaction();
    final SupportSQLiteStatement _stmt = __preparedStmtOfClearReplacements.acquire();
    try {
      __db.beginTransaction();
      try {
        _stmt.executeUpdateDelete();
        __db.setTransactionSuccessful();
      } finally {
        __db.endTransaction();
      }
    } finally {
      __preparedStmtOfClearReplacements.release(_stmt);
    }
  }

  @Override
  public PackageMetadataEntity getMetadata() {
    final String _sql = "SELECT * FROM package_metadata WHERE id = 1 LIMIT 1";
    final RoomSQLiteQuery _statement = RoomSQLiteQuery.acquire(_sql, 0);
    __db.assertNotSuspendingTransaction();
    final Cursor _cursor = DBUtil.query(__db, _statement, false, null);
    try {
      final int _cursorIndexOfId = CursorUtil.getColumnIndexOrThrow(_cursor, "id");
      final int _cursorIndexOfDatasetId = CursorUtil.getColumnIndexOrThrow(_cursor, "datasetId");
      final int _cursorIndexOfPublishedAt = CursorUtil.getColumnIndexOrThrow(_cursor, "publishedAt");
      final int _cursorIndexOfTermStart = CursorUtil.getColumnIndexOrThrow(_cursor, "termStart");
      final int _cursorIndexOfTermEnd = CursorUtil.getColumnIndexOrThrow(_cursor, "termEnd");
      final int _cursorIndexOfWeekAnchor = CursorUtil.getColumnIndexOrThrow(_cursor, "weekAnchor");
      final int _cursorIndexOfAnchorNumerator = CursorUtil.getColumnIndexOrThrow(_cursor, "anchorNumerator");
      final int _cursorIndexOfCachedAtMillis = CursorUtil.getColumnIndexOrThrow(_cursor, "cachedAtMillis");
      final PackageMetadataEntity _result;
      if (_cursor.moveToFirst()) {
        _result = new PackageMetadataEntity();
        _result.id = _cursor.getInt(_cursorIndexOfId);
        if (_cursor.isNull(_cursorIndexOfDatasetId)) {
          _result.datasetId = null;
        } else {
          _result.datasetId = _cursor.getString(_cursorIndexOfDatasetId);
        }
        if (_cursor.isNull(_cursorIndexOfPublishedAt)) {
          _result.publishedAt = null;
        } else {
          _result.publishedAt = _cursor.getString(_cursorIndexOfPublishedAt);
        }
        if (_cursor.isNull(_cursorIndexOfTermStart)) {
          _result.termStart = null;
        } else {
          _result.termStart = _cursor.getString(_cursorIndexOfTermStart);
        }
        if (_cursor.isNull(_cursorIndexOfTermEnd)) {
          _result.termEnd = null;
        } else {
          _result.termEnd = _cursor.getString(_cursorIndexOfTermEnd);
        }
        if (_cursor.isNull(_cursorIndexOfWeekAnchor)) {
          _result.weekAnchor = null;
        } else {
          _result.weekAnchor = _cursor.getString(_cursorIndexOfWeekAnchor);
        }
        final int _tmp;
        _tmp = _cursor.getInt(_cursorIndexOfAnchorNumerator);
        _result.anchorNumerator = _tmp != 0;
        _result.cachedAtMillis = _cursor.getLong(_cursorIndexOfCachedAtMillis);
      } else {
        _result = null;
      }
      return _result;
    } finally {
      _cursor.close();
      _statement.release();
    }
  }

  @Override
  public List<DictionaryRecordEntity> getAllDictionaries() {
    final String _sql = "SELECT * FROM dictionary_records";
    final RoomSQLiteQuery _statement = RoomSQLiteQuery.acquire(_sql, 0);
    __db.assertNotSuspendingTransaction();
    final Cursor _cursor = DBUtil.query(__db, _statement, false, null);
    try {
      final int _cursorIndexOfPk = CursorUtil.getColumnIndexOrThrow(_cursor, "pk");
      final int _cursorIndexOfKind = CursorUtil.getColumnIndexOrThrow(_cursor, "kind");
      final int _cursorIndexOfItemId = CursorUtil.getColumnIndexOrThrow(_cursor, "itemId");
      final int _cursorIndexOfPrimaryText = CursorUtil.getColumnIndexOrThrow(_cursor, "primaryText");
      final int _cursorIndexOfSecondaryText = CursorUtil.getColumnIndexOrThrow(_cursor, "secondaryText");
      final int _cursorIndexOfFlagValue = CursorUtil.getColumnIndexOrThrow(_cursor, "flagValue");
      final int _cursorIndexOfActive = CursorUtil.getColumnIndexOrThrow(_cursor, "active");
      final List<DictionaryRecordEntity> _result = new ArrayList<DictionaryRecordEntity>(_cursor.getCount());
      while (_cursor.moveToNext()) {
        final DictionaryRecordEntity _item;
        _item = new DictionaryRecordEntity();
        if (_cursor.isNull(_cursorIndexOfPk)) {
          _item.pk = null;
        } else {
          _item.pk = _cursor.getString(_cursorIndexOfPk);
        }
        if (_cursor.isNull(_cursorIndexOfKind)) {
          _item.kind = null;
        } else {
          _item.kind = _cursor.getString(_cursorIndexOfKind);
        }
        if (_cursor.isNull(_cursorIndexOfItemId)) {
          _item.itemId = null;
        } else {
          _item.itemId = _cursor.getString(_cursorIndexOfItemId);
        }
        if (_cursor.isNull(_cursorIndexOfPrimaryText)) {
          _item.primaryText = null;
        } else {
          _item.primaryText = _cursor.getString(_cursorIndexOfPrimaryText);
        }
        if (_cursor.isNull(_cursorIndexOfSecondaryText)) {
          _item.secondaryText = null;
        } else {
          _item.secondaryText = _cursor.getString(_cursorIndexOfSecondaryText);
        }
        final int _tmp;
        _tmp = _cursor.getInt(_cursorIndexOfFlagValue);
        _item.flagValue = _tmp != 0;
        final int _tmp_1;
        _tmp_1 = _cursor.getInt(_cursorIndexOfActive);
        _item.active = _tmp_1 != 0;
        _result.add(_item);
      }
      return _result;
    } finally {
      _cursor.close();
      _statement.release();
    }
  }

  @Override
  public List<ScheduleLessonEntity> getAllLessons() {
    final String _sql = "SELECT * FROM schedule_lessons";
    final RoomSQLiteQuery _statement = RoomSQLiteQuery.acquire(_sql, 0);
    __db.assertNotSuspendingTransaction();
    final Cursor _cursor = DBUtil.query(__db, _statement, false, null);
    try {
      final int _cursorIndexOfScheduleId = CursorUtil.getColumnIndexOrThrow(_cursor, "scheduleId");
      final int _cursorIndexOfDayOfWeek = CursorUtil.getColumnIndexOrThrow(_cursor, "dayOfWeek");
      final int _cursorIndexOfWeekType = CursorUtil.getColumnIndexOrThrow(_cursor, "weekType");
      final int _cursorIndexOfPairNumber = CursorUtil.getColumnIndexOrThrow(_cursor, "pairNumber");
      final int _cursorIndexOfStartTime = CursorUtil.getColumnIndexOrThrow(_cursor, "startTime");
      final int _cursorIndexOfEndTime = CursorUtil.getColumnIndexOrThrow(_cursor, "endTime");
      final int _cursorIndexOfGroupId = CursorUtil.getColumnIndexOrThrow(_cursor, "groupId");
      final int _cursorIndexOfSubgroupId = CursorUtil.getColumnIndexOrThrow(_cursor, "subgroupId");
      final int _cursorIndexOfSubjectId = CursorUtil.getColumnIndexOrThrow(_cursor, "subjectId");
      final int _cursorIndexOfLessonTypeId = CursorUtil.getColumnIndexOrThrow(_cursor, "lessonTypeId");
      final int _cursorIndexOfIsStream = CursorUtil.getColumnIndexOrThrow(_cursor, "isStream");
      final int _cursorIndexOfStreamId = CursorUtil.getColumnIndexOrThrow(_cursor, "streamId");
      final int _cursorIndexOfTeacherIdsPacked = CursorUtil.getColumnIndexOrThrow(_cursor, "teacherIdsPacked");
      final int _cursorIndexOfRoomIdsPacked = CursorUtil.getColumnIndexOrThrow(_cursor, "roomIdsPacked");
      final int _cursorIndexOfComment = CursorUtil.getColumnIndexOrThrow(_cursor, "comment");
      final List<ScheduleLessonEntity> _result = new ArrayList<ScheduleLessonEntity>(_cursor.getCount());
      while (_cursor.moveToNext()) {
        final ScheduleLessonEntity _item;
        _item = new ScheduleLessonEntity();
        if (_cursor.isNull(_cursorIndexOfScheduleId)) {
          _item.scheduleId = null;
        } else {
          _item.scheduleId = _cursor.getString(_cursorIndexOfScheduleId);
        }
        if (_cursor.isNull(_cursorIndexOfDayOfWeek)) {
          _item.dayOfWeek = null;
        } else {
          _item.dayOfWeek = _cursor.getString(_cursorIndexOfDayOfWeek);
        }
        if (_cursor.isNull(_cursorIndexOfWeekType)) {
          _item.weekType = null;
        } else {
          _item.weekType = _cursor.getString(_cursorIndexOfWeekType);
        }
        _item.pairNumber = _cursor.getInt(_cursorIndexOfPairNumber);
        if (_cursor.isNull(_cursorIndexOfStartTime)) {
          _item.startTime = null;
        } else {
          _item.startTime = _cursor.getString(_cursorIndexOfStartTime);
        }
        if (_cursor.isNull(_cursorIndexOfEndTime)) {
          _item.endTime = null;
        } else {
          _item.endTime = _cursor.getString(_cursorIndexOfEndTime);
        }
        if (_cursor.isNull(_cursorIndexOfGroupId)) {
          _item.groupId = null;
        } else {
          _item.groupId = _cursor.getString(_cursorIndexOfGroupId);
        }
        if (_cursor.isNull(_cursorIndexOfSubgroupId)) {
          _item.subgroupId = null;
        } else {
          _item.subgroupId = _cursor.getString(_cursorIndexOfSubgroupId);
        }
        if (_cursor.isNull(_cursorIndexOfSubjectId)) {
          _item.subjectId = null;
        } else {
          _item.subjectId = _cursor.getString(_cursorIndexOfSubjectId);
        }
        if (_cursor.isNull(_cursorIndexOfLessonTypeId)) {
          _item.lessonTypeId = null;
        } else {
          _item.lessonTypeId = _cursor.getString(_cursorIndexOfLessonTypeId);
        }
        final int _tmp;
        _tmp = _cursor.getInt(_cursorIndexOfIsStream);
        _item.isStream = _tmp != 0;
        if (_cursor.isNull(_cursorIndexOfStreamId)) {
          _item.streamId = null;
        } else {
          _item.streamId = _cursor.getString(_cursorIndexOfStreamId);
        }
        if (_cursor.isNull(_cursorIndexOfTeacherIdsPacked)) {
          _item.teacherIdsPacked = null;
        } else {
          _item.teacherIdsPacked = _cursor.getString(_cursorIndexOfTeacherIdsPacked);
        }
        if (_cursor.isNull(_cursorIndexOfRoomIdsPacked)) {
          _item.roomIdsPacked = null;
        } else {
          _item.roomIdsPacked = _cursor.getString(_cursorIndexOfRoomIdsPacked);
        }
        if (_cursor.isNull(_cursorIndexOfComment)) {
          _item.comment = null;
        } else {
          _item.comment = _cursor.getString(_cursorIndexOfComment);
        }
        _result.add(_item);
      }
      return _result;
    } finally {
      _cursor.close();
      _statement.release();
    }
  }

  @Override
  public List<ScheduleLessonEntity> getLessonsForGroup(final String groupId) {
    final String _sql = "SELECT * FROM schedule_lessons WHERE groupId = ? ORDER BY dayOfWeek, pairNumber";
    final RoomSQLiteQuery _statement = RoomSQLiteQuery.acquire(_sql, 1);
    int _argIndex = 1;
    if (groupId == null) {
      _statement.bindNull(_argIndex);
    } else {
      _statement.bindString(_argIndex, groupId);
    }
    __db.assertNotSuspendingTransaction();
    final Cursor _cursor = DBUtil.query(__db, _statement, false, null);
    try {
      final int _cursorIndexOfScheduleId = CursorUtil.getColumnIndexOrThrow(_cursor, "scheduleId");
      final int _cursorIndexOfDayOfWeek = CursorUtil.getColumnIndexOrThrow(_cursor, "dayOfWeek");
      final int _cursorIndexOfWeekType = CursorUtil.getColumnIndexOrThrow(_cursor, "weekType");
      final int _cursorIndexOfPairNumber = CursorUtil.getColumnIndexOrThrow(_cursor, "pairNumber");
      final int _cursorIndexOfStartTime = CursorUtil.getColumnIndexOrThrow(_cursor, "startTime");
      final int _cursorIndexOfEndTime = CursorUtil.getColumnIndexOrThrow(_cursor, "endTime");
      final int _cursorIndexOfGroupId = CursorUtil.getColumnIndexOrThrow(_cursor, "groupId");
      final int _cursorIndexOfSubgroupId = CursorUtil.getColumnIndexOrThrow(_cursor, "subgroupId");
      final int _cursorIndexOfSubjectId = CursorUtil.getColumnIndexOrThrow(_cursor, "subjectId");
      final int _cursorIndexOfLessonTypeId = CursorUtil.getColumnIndexOrThrow(_cursor, "lessonTypeId");
      final int _cursorIndexOfIsStream = CursorUtil.getColumnIndexOrThrow(_cursor, "isStream");
      final int _cursorIndexOfStreamId = CursorUtil.getColumnIndexOrThrow(_cursor, "streamId");
      final int _cursorIndexOfTeacherIdsPacked = CursorUtil.getColumnIndexOrThrow(_cursor, "teacherIdsPacked");
      final int _cursorIndexOfRoomIdsPacked = CursorUtil.getColumnIndexOrThrow(_cursor, "roomIdsPacked");
      final int _cursorIndexOfComment = CursorUtil.getColumnIndexOrThrow(_cursor, "comment");
      final List<ScheduleLessonEntity> _result = new ArrayList<ScheduleLessonEntity>(_cursor.getCount());
      while (_cursor.moveToNext()) {
        final ScheduleLessonEntity _item;
        _item = new ScheduleLessonEntity();
        if (_cursor.isNull(_cursorIndexOfScheduleId)) {
          _item.scheduleId = null;
        } else {
          _item.scheduleId = _cursor.getString(_cursorIndexOfScheduleId);
        }
        if (_cursor.isNull(_cursorIndexOfDayOfWeek)) {
          _item.dayOfWeek = null;
        } else {
          _item.dayOfWeek = _cursor.getString(_cursorIndexOfDayOfWeek);
        }
        if (_cursor.isNull(_cursorIndexOfWeekType)) {
          _item.weekType = null;
        } else {
          _item.weekType = _cursor.getString(_cursorIndexOfWeekType);
        }
        _item.pairNumber = _cursor.getInt(_cursorIndexOfPairNumber);
        if (_cursor.isNull(_cursorIndexOfStartTime)) {
          _item.startTime = null;
        } else {
          _item.startTime = _cursor.getString(_cursorIndexOfStartTime);
        }
        if (_cursor.isNull(_cursorIndexOfEndTime)) {
          _item.endTime = null;
        } else {
          _item.endTime = _cursor.getString(_cursorIndexOfEndTime);
        }
        if (_cursor.isNull(_cursorIndexOfGroupId)) {
          _item.groupId = null;
        } else {
          _item.groupId = _cursor.getString(_cursorIndexOfGroupId);
        }
        if (_cursor.isNull(_cursorIndexOfSubgroupId)) {
          _item.subgroupId = null;
        } else {
          _item.subgroupId = _cursor.getString(_cursorIndexOfSubgroupId);
        }
        if (_cursor.isNull(_cursorIndexOfSubjectId)) {
          _item.subjectId = null;
        } else {
          _item.subjectId = _cursor.getString(_cursorIndexOfSubjectId);
        }
        if (_cursor.isNull(_cursorIndexOfLessonTypeId)) {
          _item.lessonTypeId = null;
        } else {
          _item.lessonTypeId = _cursor.getString(_cursorIndexOfLessonTypeId);
        }
        final int _tmp;
        _tmp = _cursor.getInt(_cursorIndexOfIsStream);
        _item.isStream = _tmp != 0;
        if (_cursor.isNull(_cursorIndexOfStreamId)) {
          _item.streamId = null;
        } else {
          _item.streamId = _cursor.getString(_cursorIndexOfStreamId);
        }
        if (_cursor.isNull(_cursorIndexOfTeacherIdsPacked)) {
          _item.teacherIdsPacked = null;
        } else {
          _item.teacherIdsPacked = _cursor.getString(_cursorIndexOfTeacherIdsPacked);
        }
        if (_cursor.isNull(_cursorIndexOfRoomIdsPacked)) {
          _item.roomIdsPacked = null;
        } else {
          _item.roomIdsPacked = _cursor.getString(_cursorIndexOfRoomIdsPacked);
        }
        if (_cursor.isNull(_cursorIndexOfComment)) {
          _item.comment = null;
        } else {
          _item.comment = _cursor.getString(_cursorIndexOfComment);
        }
        _result.add(_item);
      }
      return _result;
    } finally {
      _cursor.close();
      _statement.release();
    }
  }

  @Override
  public List<ReplacementRecordEntity> getAllReplacements() {
    final String _sql = "SELECT * FROM replacement_records";
    final RoomSQLiteQuery _statement = RoomSQLiteQuery.acquire(_sql, 0);
    __db.assertNotSuspendingTransaction();
    final Cursor _cursor = DBUtil.query(__db, _statement, false, null);
    try {
      final int _cursorIndexOfReplacementId = CursorUtil.getColumnIndexOrThrow(_cursor, "replacementId");
      final int _cursorIndexOfRootScheduleId = CursorUtil.getColumnIndexOrThrow(_cursor, "rootScheduleId");
      final int _cursorIndexOfPreviousId = CursorUtil.getColumnIndexOrThrow(_cursor, "previousId");
      final int _cursorIndexOfRevisionNumber = CursorUtil.getColumnIndexOrThrow(_cursor, "revisionNumber");
      final int _cursorIndexOfChangeType = CursorUtil.getColumnIndexOrThrow(_cursor, "changeType");
      final int _cursorIndexOfSourceDate = CursorUtil.getColumnIndexOrThrow(_cursor, "sourceDate");
      final int _cursorIndexOfSourcePair = CursorUtil.getColumnIndexOrThrow(_cursor, "sourcePair");
      final int _cursorIndexOfGroupId = CursorUtil.getColumnIndexOrThrow(_cursor, "groupId");
      final int _cursorIndexOfSubgroupId = CursorUtil.getColumnIndexOrThrow(_cursor, "subgroupId");
      final int _cursorIndexOfTargetDate = CursorUtil.getColumnIndexOrThrow(_cursor, "targetDate");
      final int _cursorIndexOfTargetPair = CursorUtil.getColumnIndexOrThrow(_cursor, "targetPair");
      final int _cursorIndexOfTargetSubjectId = CursorUtil.getColumnIndexOrThrow(_cursor, "targetSubjectId");
      final int _cursorIndexOfTargetLessonTypeId = CursorUtil.getColumnIndexOrThrow(_cursor, "targetLessonTypeId");
      final int _cursorIndexOfTargetIsStream = CursorUtil.getColumnIndexOrThrow(_cursor, "targetIsStream");
      final int _cursorIndexOfTargetStreamId = CursorUtil.getColumnIndexOrThrow(_cursor, "targetStreamId");
      final int _cursorIndexOfTeacherIdsPacked = CursorUtil.getColumnIndexOrThrow(_cursor, "teacherIdsPacked");
      final int _cursorIndexOfRoomIdsPacked = CursorUtil.getColumnIndexOrThrow(_cursor, "roomIdsPacked");
      final int _cursorIndexOfComment = CursorUtil.getColumnIndexOrThrow(_cursor, "comment");
      final List<ReplacementRecordEntity> _result = new ArrayList<ReplacementRecordEntity>(_cursor.getCount());
      while (_cursor.moveToNext()) {
        final ReplacementRecordEntity _item;
        _item = new ReplacementRecordEntity();
        if (_cursor.isNull(_cursorIndexOfReplacementId)) {
          _item.replacementId = null;
        } else {
          _item.replacementId = _cursor.getString(_cursorIndexOfReplacementId);
        }
        if (_cursor.isNull(_cursorIndexOfRootScheduleId)) {
          _item.rootScheduleId = null;
        } else {
          _item.rootScheduleId = _cursor.getString(_cursorIndexOfRootScheduleId);
        }
        if (_cursor.isNull(_cursorIndexOfPreviousId)) {
          _item.previousId = null;
        } else {
          _item.previousId = _cursor.getString(_cursorIndexOfPreviousId);
        }
        _item.revisionNumber = _cursor.getInt(_cursorIndexOfRevisionNumber);
        if (_cursor.isNull(_cursorIndexOfChangeType)) {
          _item.changeType = null;
        } else {
          _item.changeType = _cursor.getString(_cursorIndexOfChangeType);
        }
        if (_cursor.isNull(_cursorIndexOfSourceDate)) {
          _item.sourceDate = null;
        } else {
          _item.sourceDate = _cursor.getString(_cursorIndexOfSourceDate);
        }
        _item.sourcePair = _cursor.getInt(_cursorIndexOfSourcePair);
        if (_cursor.isNull(_cursorIndexOfGroupId)) {
          _item.groupId = null;
        } else {
          _item.groupId = _cursor.getString(_cursorIndexOfGroupId);
        }
        if (_cursor.isNull(_cursorIndexOfSubgroupId)) {
          _item.subgroupId = null;
        } else {
          _item.subgroupId = _cursor.getString(_cursorIndexOfSubgroupId);
        }
        if (_cursor.isNull(_cursorIndexOfTargetDate)) {
          _item.targetDate = null;
        } else {
          _item.targetDate = _cursor.getString(_cursorIndexOfTargetDate);
        }
        if (_cursor.isNull(_cursorIndexOfTargetPair)) {
          _item.targetPair = null;
        } else {
          _item.targetPair = _cursor.getInt(_cursorIndexOfTargetPair);
        }
        if (_cursor.isNull(_cursorIndexOfTargetSubjectId)) {
          _item.targetSubjectId = null;
        } else {
          _item.targetSubjectId = _cursor.getString(_cursorIndexOfTargetSubjectId);
        }
        if (_cursor.isNull(_cursorIndexOfTargetLessonTypeId)) {
          _item.targetLessonTypeId = null;
        } else {
          _item.targetLessonTypeId = _cursor.getString(_cursorIndexOfTargetLessonTypeId);
        }
        final int _tmp;
        _tmp = _cursor.getInt(_cursorIndexOfTargetIsStream);
        _item.targetIsStream = _tmp != 0;
        if (_cursor.isNull(_cursorIndexOfTargetStreamId)) {
          _item.targetStreamId = null;
        } else {
          _item.targetStreamId = _cursor.getString(_cursorIndexOfTargetStreamId);
        }
        if (_cursor.isNull(_cursorIndexOfTeacherIdsPacked)) {
          _item.teacherIdsPacked = null;
        } else {
          _item.teacherIdsPacked = _cursor.getString(_cursorIndexOfTeacherIdsPacked);
        }
        if (_cursor.isNull(_cursorIndexOfRoomIdsPacked)) {
          _item.roomIdsPacked = null;
        } else {
          _item.roomIdsPacked = _cursor.getString(_cursorIndexOfRoomIdsPacked);
        }
        if (_cursor.isNull(_cursorIndexOfComment)) {
          _item.comment = null;
        } else {
          _item.comment = _cursor.getString(_cursorIndexOfComment);
        }
        _result.add(_item);
      }
      return _result;
    } finally {
      _cursor.close();
      _statement.release();
    }
  }

  @NonNull
  public static List<Class<?>> getRequiredConverters() {
    return Collections.emptyList();
  }
}
