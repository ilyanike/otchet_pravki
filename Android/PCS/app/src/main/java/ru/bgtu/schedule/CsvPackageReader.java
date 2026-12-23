package ru.bgtu.schedule;

import android.content.ContentResolver;
import android.database.Cursor;
import android.net.Uri;
import android.provider.DocumentsContract;

import java.io.IOException;
import java.io.InputStream;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

final class CsvPackageReader {
    private static final String[] TABLES = {"Manifest", "WeekCalendar", "BellSchedule", "Groups", "Teachers", "LessonTypes", "Subjects", "RoomTypes", "Rooms", "Subgroups",
            "Schedule", "ScheduleTeachers", "ScheduleRooms", "Replacements", "ReplacementTeachers", "ReplacementRooms"};

    static Map<String, List<List<String>>> readFolder(ContentResolver resolver, Uri tree) throws Exception {
        String documentId = DocumentsContract.getTreeDocumentId(tree);
        Uri children = DocumentsContract.buildChildDocumentsUriUsingTree(tree, documentId);
        Map<String, List<List<String>>> tables = new HashMap<>();
        String[] columns = {DocumentsContract.Document.COLUMN_DOCUMENT_ID, DocumentsContract.Document.COLUMN_DISPLAY_NAME};
        try (Cursor cursor = resolver.query(children, columns, null, null, null)) {
            if (cursor == null) throw new IOException("Не удалось прочитать выбранную папку.");
            while (cursor.moveToNext()) {
                String id = cursor.getString(0), name = cursor.getString(1);
                if (name == null || !name.toLowerCase(java.util.Locale.ROOT).endsWith(".csv")) continue;
                String table = canonicalTable(name.substring(0, name.length() - 4));
                if (table == null) continue;
                Uri file = DocumentsContract.buildDocumentUriUsingTree(tree, id);
                try (InputStream input = resolver.openInputStream(file)) {
                    if (input == null) throw new IOException("Не удалось открыть " + name);
                    tables.put(table, CsvTableReader.read(input));
                }
            }
        }
        for (String table : TABLES) {
            if (!tables.containsKey(table)) {
                throw new IOException("В выбранной папке отсутствует «" + PackageLocalization.russianCsvFileName(table) + "»");
            }
        }
        return tables;
    }

    static Map<String, List<List<String>>> readDirectory(java.io.File directory) throws Exception {
        Map<String, List<List<String>>> tables = new HashMap<>();
        java.io.File[] entries = directory.listFiles();
        for (String table : TABLES) {
            String russianWanted = PackageLocalization.russianCsvFileName(table);
            String englishWanted = PackageLocalization.englishCsvFileName(table);
            java.io.File file = findDirectoryFile(directory, entries, russianWanted);
            if (file == null) file = findDirectoryFile(directory, entries, englishWanted);
            if (file == null) throw new IOException("В кэше отсутствует «" + russianWanted + "»");
            try (InputStream input = new java.io.FileInputStream(file)) { tables.put(table, CsvTableReader.read(input)); }
        }
        return tables;
    }

    private static java.io.File findDirectoryFile(java.io.File directory, java.io.File[] entries, String wanted) {
        java.io.File direct = new java.io.File(directory, wanted);
        if (direct.isFile()) return direct;
        if (entries != null) {
            for (java.io.File candidate : entries) {
                if (candidate.isFile() && wanted.equalsIgnoreCase(candidate.getName())) {
                    return candidate;
                }
            }
        }
        return null;
    }

    private static String canonicalTable(String value) {
        return PackageLocalization.resolveTableName(value);
    }
}
