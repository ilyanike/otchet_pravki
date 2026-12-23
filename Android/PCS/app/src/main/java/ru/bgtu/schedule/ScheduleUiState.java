package ru.bgtu.schedule;

import androidx.annotation.Nullable;

import java.time.LocalDate;
import java.util.List;

/** Состояние экрана расписания, которое транслирует ViewModel. */
public class ScheduleUiState {
    @Nullable public final SchedulePackage data;
    @Nullable public final List<SchedulePackage.RenderedLesson> lessons;
    public final String statusText;
    public final String dateLabel;
    public final String weekLabel;
    public final String emptyText;
    public final boolean emptyVisible;
    public final boolean weekMode;
    public final boolean teacherProfile;

    public ScheduleUiState(@Nullable SchedulePackage data,
                           @Nullable List<SchedulePackage.RenderedLesson> lessons,
                           String statusText,
                           String dateLabel,
                           String weekLabel,
                           String emptyText,
                           boolean emptyVisible,
                           boolean weekMode,
                           boolean teacherProfile) {
        this.data = data;
        this.lessons = lessons;
        this.statusText = statusText;
        this.dateLabel = dateLabel;
        this.weekLabel = weekLabel;
        this.emptyText = emptyText;
        this.emptyVisible = emptyVisible;
        this.weekMode = weekMode;
        this.teacherProfile = teacherProfile;
    }
}