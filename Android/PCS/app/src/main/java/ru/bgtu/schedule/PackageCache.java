package ru.bgtu.schedule;

import android.content.ContentResolver;
import android.content.Context;
import android.net.Uri;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.List;
import java.util.Map;

import ru.bgtu.schedule.db.AppDatabase;
import ru.bgtu.schedule.db.ScheduleDao;

/** Управляет валидацией импортированных пакетов (CSV/XLSX) и сохранением в локальную БД Room. */
final class PackageCache {
    private final File root;
    private final ScheduleDao dao;
    private static final String[] TABLES = {
            "Manifest", "WeekCalendar", "BellSchedule", "Groups", "Teachers",
            "LessonTypes", "Subjects", "RoomTypes", "Rooms", "Subgroups",
            "Schedule", "ScheduleTeachers", "ScheduleRooms",
            "Replacements", "ReplacementTeachers", "ReplacementRooms"
    };

    PackageCache(Context context, File filesDir) {
        this.root = new File(filesDir, "schedule-package");
        this.dao = AppDatabase.getInstance(context).scheduleDao();
    }

    SchedulePackage loadLast() throws Exception {
        SchedulePackage fromDb = SchedulePackage.loadFromRoom(dao);
        if (fromDb != null) return fromDb;

        // Одноразовая миграция ранее кэшированного файлового пакета в Room.
        if (!root.isDirectory()) return null;
        File xlsx = new File(root, "published.xlsx");
        Map<String, List<List<String>>> tables;
        if (xlsx.isFile()) {
            try (InputStream in = new FileInputStream(xlsx)) { tables = XlsxPackageReader.read(in); }
        } else {
            tables = CsvPackageReader.readDirectory(root);
        }
        SchedulePackage migrated = SchedulePackage.parse(tables);
        migrated.saveToRoom(dao, System.currentTimeMillis());
        deleteTree(root);
        return migrated;
    }

    SchedulePackage importCsv(ContentResolver resolver, Uri tree) throws Exception {
        Map<String, List<List<String>>> tables = CsvPackageReader.readFolder(resolver, tree);
        SchedulePackage data = SchedulePackage.parse(tables);
        data.saveToRoom(dao, System.currentTimeMillis());
        return data;
    }

    SchedulePackage importXlsx(ContentResolver resolver, Uri source) throws Exception {
        File staged = new File(root.getParentFile(), "schedule-import-staging.xlsx");
        try (InputStream in = resolver.openInputStream(source)) {
            if (in == null) throw new java.io.IOException("Не удалось открыть XLSX.");
            copy(in, staged);
            Map<String, List<List<String>>> tables;
            try (InputStream cached = new FileInputStream(staged)) { tables = XlsxPackageReader.read(cached); }
            SchedulePackage data = SchedulePackage.parse(tables);
            data.saveToRoom(dao, System.currentTimeMillis());
            return data;
        } finally {
            staged.delete();
        }
    }

    SchedulePackage importDownloadedXlsx(File source) throws Exception {
        Map<String, List<List<String>>> tables;
        try (InputStream cached = new FileInputStream(source)) { tables = XlsxPackageReader.read(cached); }
        SchedulePackage data = SchedulePackage.parse(tables);
        data.saveToRoom(dao, System.currentTimeMillis());
        return data;
    }

    SchedulePackage importDownloadedCsv(Map<String, File> sourceFiles) throws Exception {
        Map<String, List<List<String>>> tables = new java.util.HashMap<>();
        for (String name : TABLES) {
            String russianName = PackageLocalization.russianCsvFileName(name);
            File source = sourceFiles.get(name);
            if (source == null || !source.isFile())
                throw new java.io.IOException("Не загружена таблица «" + russianName + "»");
            try (InputStream input = new FileInputStream(source)) { tables.put(name, CsvTableReader.read(input)); }
        }
        SchedulePackage data = SchedulePackage.parse(tables);
        data.saveToRoom(dao, System.currentTimeMillis());
        return data;
    }

    private static void copy(InputStream input, File target) throws Exception {
        if (input == null) throw new java.io.IOException("Пустой источник файла.");
        try (InputStream in = input; OutputStream out = new FileOutputStream(target)) {
            byte[] b = new byte[8192];
            int n;
            while ((n = in.read(b)) != -1) out.write(b, 0, n);
            out.flush();
        }
    }

    private static void deleteTree(File f) {
        if (f == null || !f.exists()) return;
        File[] children = f.listFiles();
        if (children != null) for (File child : children) deleteTree(child);
        f.delete();
    }
}
