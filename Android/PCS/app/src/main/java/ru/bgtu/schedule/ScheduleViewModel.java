package ru.bgtu.schedule;

import android.app.Application;
import android.content.SharedPreferences;
import androidx.annotation.NonNull;
import androidx.lifecycle.AndroidViewModel;
import androidx.lifecycle.LiveData;
import androidx.lifecycle.MutableLiveData;
import androidx.lifecycle.MediatorLiveData;

import java.time.DayOfWeek;
import java.time.LocalDate;
import java.time.format.DateTimeFormatter;
import java.time.format.TextStyle;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** ViewModel экрана расписания. Инкапсулирует загрузку пакета, фильтрацию и рендеринг занятий. */
public class ScheduleViewModel extends AndroidViewModel {

    private static final DateTimeFormatter DATE = DateTimeFormatter.ofPattern("dd.MM.yyyy", new Locale("ru"));

    private final PackageCache cache;
    private final SharedPreferences preferences;
    private final ExecutorService worker = Executors.newSingleThreadExecutor();

    private final MutableLiveData<SchedulePackage> dataLive = new MutableLiveData<>(null);
    private final MutableLocalDate selectedDate = new MutableLocalDate(LocalDate.now());
    private final MutableLiveData<Boolean> teacherProfileLive = new MutableLiveData<>(false);
    private final MutableLiveData<String> selectedProfileIdLive = new MutableLiveData<>(null);
    private final MutableLiveData<String> selectedSubgroupFilterLive = new MutableLiveData<>("*");
    private final MutableLiveData<Boolean> weekModeLive = new MutableLiveData<>(false);
    private final MutableLiveData<String> searchQueryLive = new MutableLiveData<>("");
    private final MutableLiveData<String> errorLive = new MutableLiveData<>();

    private SchedulePackage data;
    private boolean applyingProfileOptions;
    private boolean applyingSubgroupOptions;
    private final List<String> subgroupFilterOptions = new ArrayList<>();

    private final MediatorLiveData<ScheduleUiState> uiState;

    private final MutableLiveData<List<String>> profileIdsLive = new MutableLiveData<>();
    private final MutableLiveData<List<String>> profileLabelsLive = new MutableLiveData<>();
    private final MutableLiveData<Integer> profileSelectedLive = new MutableLiveData<>();
    private final MutableLiveData<List<String>> subgroupFilterIdsLive = new MutableLiveData<>();
    private final MutableLiveData<List<String>> subgroupFilterLabelsLive = new MutableLiveData<>();
    private final MutableLiveData<Integer> subgroupFilterSelectedLive = new MutableLiveData<>();

    public ScheduleViewModel(@NonNull Application application) {
        super(application);
        preferences = application.getSharedPreferences("profile", android.content.Context.MODE_PRIVATE);
        cache = new PackageCache(application.getApplicationContext(), application.getFilesDir());

        boolean teacher = preferences.getBoolean("teacher", false);
        String id = preferences.getString(teacher ? "teacherId" : "groupId", preferences.getString("id", null));
        String subgroup = preferences.getString("subgroup", "*");
        boolean weekMode = preferences.getBoolean("weekMode", false);

        teacherProfileLive.setValue(teacher);
        selectedProfileIdLive.setValue(id);
        selectedSubgroupFilterLive.setValue(subgroup);
        weekModeLive.setValue(weekMode);

        uiState = new MediatorLiveData<>();
        uiState.addSource(dataLive, pkg -> {
            if (pkg != null) populateProfiles();
            refreshUiState();
        });
        uiState.addSource(selectedDate, ignored -> refreshUiState());
        uiState.addSource(teacherProfileLive, ignored -> {
            if (dataLive.getValue() != null) populateProfiles();
            refreshUiState();
        });
        uiState.addSource(selectedProfileIdLive, ignored -> refreshUiState());
        uiState.addSource(selectedSubgroupFilterLive, ignored -> refreshUiState());
        uiState.addSource(weekModeLive, ignored -> refreshUiState());
        uiState.addSource(searchQueryLive, ignored -> refreshUiState());

        loadLastCache();
    }

    public LiveData<ScheduleUiState> getUiState() { return uiState; }
    public LiveData<Boolean> getTeacherProfile() { return teacherProfileLive; }
    public LiveData<String> getSelectedProfileId() { return selectedProfileIdLive; }
    public LiveData<String> getSelectedSubgroupFilter() { return selectedSubgroupFilterLive; }
    public LiveData<Boolean> getWeekMode() { return weekModeLive; }
    public LiveData<String> getSearchQuery() { return searchQueryLive; }
    public LiveData<String> getError() { return errorLive; }
    public LiveData<List<String>> getProfileIds() { return profileIdsLive; }
    public LiveData<List<String>> getProfileLabels() { return profileLabelsLive; }
    public LiveData<Integer> getProfileSelected() { return profileSelectedLive; }
    public LiveData<List<String>> getSubgroupFilterIds() { return subgroupFilterIdsLive; }
    public LiveData<List<String>> getSubgroupFilterLabels() { return subgroupFilterLabelsLive; }
    public LiveData<Integer> getSubgroupFilterSelected() { return subgroupFilterSelectedLive; }
    public LocalDate getSelectedDate() { return selectedDate.getValue(); }

    public void setSelectedDate(LocalDate date) { selectedDate.setValue(date); }
    public void changeDate(int amount) { selectedDate.setValue(selectedDate.getValue().plusDays(amount)); }
    public void setToday() { selectedDate.setValue(LocalDate.now()); }
    public void toggleWeekMode() {
        boolean next = !weekModeLive.getValue();
        weekModeLive.setValue(next);
        preferences.edit().putBoolean("weekMode", next).apply();
    }

    public void setTeacherProfile(boolean teacher) {
        if (Boolean.valueOf(teacher).equals(teacherProfileLive.getValue())) return;
        teacherProfileLive.setValue(teacher);
        preferences.edit().putBoolean("teacher", teacher).apply();
        String id = preferences.getString(teacher ? "teacherId" : "groupId", null);
        selectedProfileIdLive.setValue(id);
        if (dataLive.getValue() != null) populateProfiles();
    }

    public void setSelectedProfileId(String id) {
        selectedProfileIdLive.setValue(id);
        preferences.edit()
                .putBoolean("teacher", teacherProfileLive.getValue())
                .putString(teacherProfileLive.getValue() ? "teacherId" : "groupId", id)
                .apply();
    }

    public void setSelectedSubgroupFilter(String filter) {
        selectedSubgroupFilterLive.setValue(filter);
        preferences.edit().putString("subgroup", filter).apply();
    }

    public void setSearchQuery(String q) { searchQueryLive.setValue(q); }

    public void loadLastCache() {
        worker.execute(() -> {
            try {
                SchedulePackage loaded = cache.loadLast();
                if (loaded != null) {
                    data = loaded;
                    dataLive.postValue(loaded);
                }
            } catch (Exception ignored) { }
        });
    }

    public void importCsv(android.content.ContentResolver resolver, android.net.Uri tree) {
        worker.execute(() -> {
            try {
                SchedulePackage loaded = cache.importCsv(resolver, tree);
                data = loaded;
                dataLive.postValue(loaded);
            } catch (Exception e) {
                errorLive.postValue("CSV не импортирован: " + message(e));
            }
        });
    }

    public void importXlsx(android.content.ContentResolver resolver, android.net.Uri source) {
        worker.execute(() -> {
            try {
                SchedulePackage loaded = cache.importXlsx(resolver, source);
                data = loaded;
                dataLive.postValue(loaded);
            } catch (Exception e) {
                errorLive.postValue("XLSX не импортирован: " + message(e));
            }
        });
    }

    public void downloadPackage(String address) {
        if (address == null || address.isEmpty()) {
            errorLive.postValue("Укажите HTTPS-ссылку на XLSX или каталог CSV-пакета.");
            return;
        }
        worker.execute(() -> {
            try {
                java.net.URL url = new java.net.URL(address);
                if (!"https".equalsIgnoreCase(url.getProtocol()))
                    throw new java.io.IOException("Разрешена только HTTPS-ссылка.");
                SchedulePackage loaded;
                if (url.getPath() != null && url.getPath().toLowerCase(Locale.ROOT).endsWith(".xlsx")) {
                    java.io.File temp = new java.io.File(getApplication().getCacheDir(), "published-download.xlsx");
                    downloadHttps(url, temp);
                    try { loaded = cache.importDownloadedXlsx(temp); }
                    finally { temp.delete(); }
                } else {
                    String base = csvBaseAddress(address);
                    String query = "";
                    int queryAt = base.indexOf('?');
                    if (queryAt >= 0) { query = base.substring(queryAt); base = base.substring(0, queryAt); }
                    String[] tables = {"Manifest", "WeekCalendar", "BellSchedule", "Groups", "Teachers",
                            "LessonTypes", "Subjects", "RoomTypes", "Rooms", "Subgroups", "Schedule",
                            "ScheduleTeachers", "ScheduleRooms", "Replacements", "ReplacementTeachers",
                            "ReplacementRooms"};
                    java.util.Map<String, java.io.File> downloads = new java.util.HashMap<>();
                    java.io.File tempDir = new java.io.File(getApplication().getCacheDir(), "csv-download-staging");
                    deleteTree(tempDir); tempDir.mkdirs();
                    try {
                        boolean russianNaming = true;
                        java.io.File manifestTarget = new java.io.File(tempDir,
                                PackageLocalization.russianCsvFileName("Manifest"));
                        try {
                            downloadHttps(new java.net.URL(base + encodePathSegment(
                                    PackageLocalization.russianCsvFileName("Manifest")) + query), manifestTarget);
                        } catch (Exception russianMiss) {
                            russianNaming = false;
                            manifestTarget = new java.io.File(tempDir, PackageLocalization.englishCsvFileName("Manifest"));
                            downloadHttps(new java.net.URL(base + PackageLocalization.englishCsvFileName("Manifest") + query), manifestTarget);
                        }
                        downloads.put("Manifest", manifestTarget);
                        for (int i = 1; i < tables.length; i++) {
                            String table = tables[i];
                            String fileName = russianNaming
                                    ? PackageLocalization.russianCsvFileName(table)
                                    : PackageLocalization.englishCsvFileName(table);
                            java.io.File target = new java.io.File(tempDir, fileName);
                            downloadHttps(new java.net.URL(base + encodePathSegment(fileName) + query), target);
                            downloads.put(table, target);
                        }
                        loaded = cache.importDownloadedCsv(downloads);
                    } finally { deleteTree(tempDir); }
                }
                data = loaded;
                dataLive.postValue(loaded);
            } catch (Exception e) {
                errorLive.postValue("Пакет не загружен: " + message(e));
            }
        });
    }

    public void populateProfiles() {
        if (data == null) return;
        applyingProfileOptions = true;
        List<String> ids = data.profileIds(teacherProfileLive.getValue());
        List<String> labels = new ArrayList<>();
        int selected = -1;
        String currentId = selectedProfileIdLive.getValue();
        for (int i = 0; i < ids.size(); i++) {
            labels.add(data.profileName(teacherProfileLive.getValue(), ids.get(i)));
            if (currentId != null && currentId.equals(ids.get(i))) selected = i;
        }
        if (!ids.isEmpty() && selected < 0) selected = 0;
        profileIdsLive.setValue(ids);
        profileLabelsLive.setValue(labels);
        profileSelectedLive.setValue(selected);
        if (selected >= 0) {
            String selectedId = ids.get(selected);
            if (!selectedId.equals(selectedProfileIdLive.getValue())) {
                selectedProfileIdLive.setValue(selectedId);
            }
        } else {
            selectedProfileIdLive.setValue(null);
        }
        applyingProfileOptions = false;
    }

    public void populateSubgroupFilters() {
        if (data == null || selectedProfileIdLive.getValue() == null) return;
        applyingSubgroupOptions = true;
        subgroupFilterOptions.clear();
        List<String> labels = new ArrayList<>();
        subgroupFilterOptions.add("*"); labels.add("Все подгруппы");
        subgroupFilterOptions.add(""); labels.add("Занятия всей группы");
        if (!teacherProfileLive.getValue() && data != null && selectedProfileIdLive.getValue() != null) {
            for (String id : data.subgroupIdsForGroup(selectedProfileIdLive.getValue())) {
                subgroupFilterOptions.add(id);
                labels.add(data.subgroupNames.get(id));
            }
        }
        String current = selectedSubgroupFilterLive.getValue();
        int selected = subgroupFilterOptions.indexOf(current);
        if (selected < 0) { selected = 0; selectedSubgroupFilterLive.setValue("*"); }
        subgroupFilterIdsLive.postValue(subgroupFilterOptions);
        subgroupFilterLabelsLive.postValue(labels);
        subgroupFilterSelectedLive.postValue(selected);
        applyingSubgroupOptions = false;
    }

    private void refreshUiState() {
        uiState.setValue(renderUiState(dataLive.getValue()));
    }

    private ScheduleUiState renderUiState(SchedulePackage pkg) {
        if (pkg == null) {
            return new ScheduleUiState(null, null, "Выберите опубликованный пакет CSV или XLSX.",
                    "", "", "Выберите профиль и загрузите опубликованный набор.", true,
                    weekModeLive.getValue(), teacherProfileLive.getValue());
        }
        LocalDate date = selectedDate.getValue();
        boolean teacher = teacherProfileLive.getValue();
        String profileId = selectedProfileIdLive.getValue();
        String subgroup = selectedSubgroupFilterLive.getValue();
        String query = searchQueryLive.getValue();
        boolean weekMode = weekModeLive.getValue();

        String dateLabel = date.getDayOfWeek().getDisplayName(TextStyle.FULL, new Locale("ru"))
                + ", " + DATE.format(date);
        String weekLabel;
        if (weekMode) {
            LocalDate first = date.with(DayOfWeek.MONDAY);
            LocalDate last = first.plusDays(5);
            String weekType = pkg.weekTypeOn(first);
            String parity = weekType == null ? "учебная неделя исключена"
                    : ("NUMERATOR".equals(weekType) ? "числитель" : "знаменатель");
            weekLabel = "Неделя " + DATE.format(first) + "–" + DATE.format(last)
                    + " • " + parity;
        } else {
            String wt = pkg.weekTypeOn(date);
            weekLabel = wt == null ? "Учебная неделя исключена календарём"
                    : ("NUMERATOR".equals(wt) ? "Числитель" : "Знаменатель");
        }

        List<SchedulePackage.RenderedLesson> lessons = new ArrayList<>();
        if (profileId != null) {
            LocalDate firstDate = weekMode ? date.with(DayOfWeek.MONDAY) : date;
            LocalDate lastDate = weekMode ? firstDate.plusDays(5) : firstDate;
            for (LocalDate day = firstDate; !day.isAfter(lastDate); day = day.plusDays(1)) {
                if (!pkg.withinTerm(day)) continue;
                if (day.getDayOfWeek() == DayOfWeek.SUNDAY) continue;
                List<SchedulePackage.RenderedLesson> rows = teacher
                        ? pkg.forTeacherOn(profileId, day)
                        : pkg.forGroupOn(profileId, day);
                for (SchedulePackage.RenderedLesson lesson : rows) {
                    if (!teacher && !"*".equals(subgroup)
                            && !subgroup.equals(lesson.subgroupId)) continue;
                    String haystack = (lesson.subject + " " + join(lesson.teacherNames) + " "
                            + join(lesson.roomNames) + " " + lesson.group + " "
                            + (lesson.subgroupName != null ? lesson.subgroupName : ""))
                            .toLowerCase(new Locale("ru"));
                    if (query != null && !query.isEmpty() && !haystack.contains(query.toLowerCase(new Locale("ru"))))
                        continue;
                    lessons.add(lesson);
                }
            }
        }

        String emptyText;
        boolean emptyVisible;
        if (lessons.isEmpty()) {
            emptyText = weekMode ? "В выбранной неделе нет занятий в пределах семестра."
                    : "Занятий нет либо совпадений по запросу нет.";
            emptyVisible = true;
        } else {
            emptyText = "";
            emptyVisible = false;
        }

        String status = "Кэш: " + (pkg.datasetId != null ? pkg.datasetId : "")
                + (pkg.publishedAt != null ? " • опубл. " + pkg.publishedAt.substring(0, Math.min(16, pkg.publishedAt.length())).replace('T', ' ') : "");

        return new ScheduleUiState(pkg, lessons, status, dateLabel, weekLabel, emptyText, emptyVisible, weekMode, teacher);
    }

    private static String join(List<String> values) {
        StringBuilder b = new StringBuilder();
        for (String v : values) {
            if (b.length() > 0) b.append(", ");
            b.append(v);
        }
        return b.toString();
    }

    private static String message(Exception e) {
        return e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage();
    }

    private static void downloadHttps(java.net.URL url, java.io.File target) throws Exception {
        java.net.HttpURLConnection connection = (java.net.HttpURLConnection) url.openConnection();
        try {
            connection.setConnectTimeout(12000); connection.setReadTimeout(20000);
            connection.setInstanceFollowRedirects(true); connection.connect();
            if (connection.getResponseCode() < 200 || connection.getResponseCode() >= 300)
                throw new java.io.IOException("Сервер вернул HTTP " + connection.getResponseCode() + " для " + url.getPath());
            try (java.io.InputStream in = connection.getInputStream();
                 java.io.FileOutputStream out = new java.io.FileOutputStream(target)) {
                byte[] b = new byte[8192]; int n; long total = 0;
                while ((n = in.read(b)) != -1) {
                    total += n;
                    if (total > 16L * 1024L * 1024L)
                        throw new java.io.IOException("Файл превышает лимит 16 МБ.");
                    out.write(b, 0, n);
                }
            }
        } finally { connection.disconnect(); }
    }

    private static String csvBaseAddress(String address) throws java.net.MalformedURLException {
        java.net.URL parsed = new java.net.URL(address);
        String path = parsed.getPath();
        String query = parsed.getQuery() == null ? "" : "?" + parsed.getQuery();
        String authority = parsed.getProtocol() + "://" + parsed.getAuthority();
        if (path.toLowerCase(Locale.ROOT).endsWith(".csv")) {
            int slash = path.lastIndexOf('/');
            path = slash < 0 ? "/" : path.substring(0, slash + 1);
        } else if (!path.endsWith("/")) path += "/";
        return authority + path + query;
    }

    private static void deleteTree(java.io.File f) {
        if (f == null || !f.exists()) return;
        java.io.File[] children = f.listFiles();
        if (children != null) for (java.io.File child : children) deleteTree(child);
        f.delete();
    }

    private static String encodePathSegment(String segment) {
        return android.net.Uri.encode(segment);
    }

    @Override
    protected void onCleared() {
        super.onCleared();
        worker.shutdownNow();
    }

    private static class MutableLocalDate extends MutableLiveData<LocalDate> {
        MutableLocalDate(LocalDate value) { setValue(value); }
    }
}