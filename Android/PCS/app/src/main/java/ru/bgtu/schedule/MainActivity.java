package ru.bgtu.schedule;

import android.app.AlertDialog;
import android.app.DatePickerDialog;
import android.content.Intent;
import android.content.SharedPreferences;
import android.net.Uri;
import android.os.Bundle;
import android.view.View;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.DatePicker;
import android.widget.EditText;
import android.widget.Spinner;
import android.widget.TextView;
import android.widget.Toast;

import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.appcompat.app.AppCompatActivity;
import androidx.lifecycle.ViewModelProvider;
import androidx.recyclerview.widget.LinearLayoutManager;
import androidx.recyclerview.widget.RecyclerView;

import java.time.LocalDate;
import java.time.format.DateTimeFormatter;
import java.util.List;
import java.util.Locale;

public class MainActivity extends AppCompatActivity {

    private static final DateTimeFormatter DATE = DateTimeFormatter.ofPattern("dd.MM.yyyy", new Locale("ru"));

    private ScheduleViewModel viewModel;
    private LessonsAdapter adapter;

    private Spinner profileType, profile, subgroupFilter;
    private TextView dateLabel, weekLabel, emptyLabel, statusLabel;
    private RecyclerView lessonList;
    private EditText urlInput, search;
    private Button pickDate, viewModeButton;

    private final ActivityResultLauncher<String> xlsxLauncher = registerForActivityResult(
            new ActivityResultContracts.GetContent(),
            uri -> { if (uri != null) viewModel.importXlsx(getContentResolver(), uri); });
    private final ActivityResultLauncher<Uri> csvLauncher = registerForActivityResult(
            new ActivityResultContracts.OpenDocumentTree(),
            uri -> { if (uri != null) viewModel.importCsv(getContentResolver(), uri); });

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_main);

        viewModel = new ViewModelProvider(this).get(ScheduleViewModel.class);

        bindViews();
        setupAdapters();
        observeViewModel();

        viewModel.getUiState().observe(this, this::applyUiState);
        viewModel.getError().observe(this, this::showError);

        if (!getSharedPreferences("profile", MODE_PRIVATE).getBoolean("onboardingDone", false)) {
            showInitialModePicker();
        }
    }

    private void bindViews() {
        statusLabel = findViewById(R.id.status_label);
        dateLabel = findViewById(R.id.date_label);
        weekLabel = findViewById(R.id.week_label);
        emptyLabel = findViewById(R.id.empty_label);
        lessonList = findViewById(R.id.lesson_list);
        urlInput = findViewById(R.id.url_input);
        search = findViewById(R.id.search);
        pickDate = findViewById(R.id.btn_pick_date);
        viewModeButton = findViewById(R.id.btn_view_mode);

        profileType = findViewById(R.id.profile_type);
        profile = findViewById(R.id.profile);
        subgroupFilter = findViewById(R.id.subgroup_filter);

        Button btnCsv = findViewById(R.id.btn_csv);
        Button btnXlsx = findViewById(R.id.btn_xlsx);
        Button btnDownload = findViewById(R.id.btn_download);
        Button btnCollegeSite = findViewById(R.id.btn_college_site);
        Button btnPrev = findViewById(R.id.btn_prev);
        Button btnToday = findViewById(R.id.btn_today);
        Button btnNext = findViewById(R.id.btn_next);

        btnCsv.setOnClickListener(v -> csvLauncher.launch(null));
        btnXlsx.setOnClickListener(v -> xlsxLauncher.launch("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        btnDownload.setOnClickListener(v -> viewModel.downloadPackage(urlInput.getText().toString().trim()));
        btnCollegeSite.setOnClickListener(v -> openCollegeSite());
        btnPrev.setOnClickListener(v -> viewModel.changeDate(Boolean.TRUE.equals(viewModel.getWeekMode().getValue()) ? -7 : -1));
        btnToday.setOnClickListener(v -> viewModel.setToday());
        btnNext.setOnClickListener(v -> viewModel.changeDate(Boolean.TRUE.equals(viewModel.getWeekMode().getValue()) ? 7 : 1));
        pickDate.setOnClickListener(v -> showDatePicker());
        viewModeButton.setOnClickListener(v -> viewModel.toggleWeekMode());

        search.addTextChangedListener(new android.text.TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int start, int count, int after) { }
            @Override public void onTextChanged(CharSequence s, int start, int before, int count) {
                viewModel.setSearchQuery(s.toString());
            }
            @Override public void afterTextChanged(android.text.Editable e) { }
        });
    }

    private void setupAdapters() {
        adapter = LessonsAdapter.create(false);
        adapter.setListener(lesson -> {
            StringBuilder details = new StringBuilder();
            details.append(lesson.subject == null ? "Дисциплина не указана" : lesson.subject);
            if (lesson.date != null) details.append("\\n").append(DATE.format(lesson.date));
            details.append("\\n\\n").append("Пара ").append(lesson.pair)
                    .append(" • ").append(lesson.start).append("–").append(lesson.end);
            if (lesson.group != null && !lesson.group.isEmpty())
                details.append("\\nГруппа: ").append(lesson.group);
            if (lesson.subgroupName != null && !lesson.subgroupName.isEmpty())
                details.append("\\nПодгруппа: ").append(lesson.subgroupName);
            if (lesson.teacherNames != null && !lesson.teacherNames.isEmpty())
                details.append("\\nПреподаватель: ").append(String.join(", ", lesson.teacherNames));
            if (lesson.roomNames != null && !lesson.roomNames.isEmpty())
                details.append("\\nАудитория: ").append(String.join(", ", lesson.roomNames));
            if (lesson.cancelled) details.append("\\nЗанятие отменено");
            else if (lesson.replacementId != null && !lesson.replacementId.isEmpty())
                details.append("\\nВ расписании действует замена");
            new AlertDialog.Builder(this).setTitle("Информация о занятии")
                    .setMessage(details.toString()).setPositiveButton("Закрыть", null).show();
        });
        lessonList.setLayoutManager(new LinearLayoutManager(this));
        lessonList.setAdapter(adapter);
    }

    private void observeViewModel() {
        viewModel.getTeacherProfile().observe(this, isTeacher -> {
            adapter.setTeacherProfile(isTeacher);
            subgroupFilter.setVisibility(isTeacher ? View.GONE : View.VISIBLE);
            ArrayAdapter<String> types = new ArrayAdapter<>(this,
                    android.R.layout.simple_spinner_item,
                    new String[]{"Учебная группа", "Преподаватель"});
            types.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
            profileType.setAdapter(types);
            profileType.setSelection(isTeacher ? 1 : 0);
            profileType.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
                @Override public void onItemSelected(AdapterView<?> p, View v, int position, long id) {
                    viewModel.setTeacherProfile(position == 1);
                }
                @Override public void onNothingSelected(AdapterView<?> p) { }
            });
        });

        viewModel.getProfileLabels().observe(this, labels -> {
            ArrayAdapter<String> adapterSp = new ArrayAdapter<>(this,
                    android.R.layout.simple_spinner_item, labels);
            adapterSp.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
            profile.setAdapter(adapterSp);
        });

        viewModel.getProfileSelected().observe(this, selected -> {
            if (selected >= 0) profile.setSelection(selected);
        });

        profile.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override
            public void onItemSelected(AdapterView<?> p, View v, int position, long id) {
                List<String> ids = viewModel.getProfileIds().getValue();
                if (ids == null || position < 0 || position >= ids.size()) return;
                viewModel.setSelectedProfileId(ids.get(position));
                viewModel.populateSubgroupFilters();
            }
            @Override public void onNothingSelected(AdapterView<?> p) {
                viewModel.setSelectedProfileId(null);
            }
        });

        viewModel.getSubgroupFilterLabels().observe(this, labels -> {
            ArrayAdapter<String> adapterSp = new ArrayAdapter<>(this,
                    android.R.layout.simple_spinner_item, labels);
            adapterSp.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
            subgroupFilter.setAdapter(adapterSp);
        });

        viewModel.getSubgroupFilterSelected().observe(this, selected -> {
            if (selected >= 0) subgroupFilter.setSelection(selected);
        });

        subgroupFilter.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override
            public void onItemSelected(AdapterView<?> p, View v, int position, long id) {
                List<String> ids = viewModel.getSubgroupFilterIds().getValue();
                if (ids == null || position < 0 || position >= ids.size()) return;
                viewModel.setSelectedSubgroupFilter(ids.get(position));
            }
            @Override public void onNothingSelected(AdapterView<?> p) { }
        });

        viewModel.getWeekMode().observe(this, week ->
                viewModeButton.setText(week ? "Показать день" : "Показать неделю"));
    }

    private void applyUiState(ScheduleUiState state) {
        if (state == null) return;

        statusLabel.setText(state.statusText);
        dateLabel.setText(state.dateLabel);
        weekLabel.setText(state.weekLabel);

        if (state.data == null) {
            emptyLabel.setText("Выберите опубликованный пакет CSV или XLSX.");
            emptyLabel.setVisibility(View.VISIBLE);
            adapter.submitList(null);
            return;
        }

        if (viewModel.getSelectedProfileId().getValue() == null) {
            emptyLabel.setText("Выберите группу или преподавателя.");
            emptyLabel.setVisibility(View.VISIBLE);
            adapter.submitList(null);
            return;
        }

        emptyLabel.setText(state.emptyText);
        emptyLabel.setVisibility(state.emptyVisible ? View.VISIBLE : View.GONE);
        adapter.submitList(state.lessons);
    }

    private void showError(String message) {
        if (message == null || message.isEmpty()) return;
        new AlertDialog.Builder(this)
                .setTitle("Ошибка загрузки пакета")
                .setMessage(message)
                .setPositiveButton("Закрыть", null)
                .show();
    }

    private void showInitialModePicker() {
        new AlertDialog.Builder(this)
                .setTitle("Кто будет пользоваться расписанием?")
                .setItems(new String[]{"Студент", "Преподаватель"}, (dialog, which) -> {
                    boolean teacher = which == 1;
                    getSharedPreferences("profile", MODE_PRIVATE).edit()
                            .putBoolean("teacher", teacher)
                            .putBoolean("onboardingDone", true)
                            .apply();
                    viewModel.setTeacherProfile(teacher);
                })
                .setCancelable(false)
                .show();
    }

    private void showDatePicker() {
        LocalDate now = viewModel.getSelectedDate();
        new DatePickerDialog(this, (DatePicker view, int year, int month, int day) -> {
            viewModel.setSelectedDate(LocalDate.of(year, month + 1, day));
        }, now.getYear(), now.getMonthValue() - 1, now.getDayOfMonth()).show();
    }

    private void openCollegeSite() {
        Intent intent = new Intent(Intent.ACTION_VIEW,
                Uri.parse("https://college.tu-bryansk.ru/?page_id=4043"));
        startActivity(intent);
    }
}
