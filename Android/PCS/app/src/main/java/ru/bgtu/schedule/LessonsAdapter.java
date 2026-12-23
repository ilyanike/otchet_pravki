package ru.bgtu.schedule;

import android.view.LayoutInflater;
import android.view.ViewGroup;
import android.widget.TextView;

import androidx.annotation.NonNull;
import androidx.recyclerview.widget.DiffUtil;
import androidx.recyclerview.widget.ListAdapter;
import androidx.recyclerview.widget.RecyclerView;

import java.util.List;
import java.util.Locale;
import java.time.format.DateTimeFormatter;

/** Адаптер списка занятий для RecyclerView с DiffUtil. */
public class LessonsAdapter extends ListAdapter<SchedulePackage.RenderedLesson, LessonsAdapter.LessonViewHolder> {

    private static final DateTimeFormatter DATE =
            DateTimeFormatter.ofPattern("EEE, dd.MM.yyyy", new Locale("ru"));

    private boolean teacherProfile;
    private OnLessonClickListener listener;

    protected LessonsAdapter(boolean teacherProfile, @NonNull DiffUtil.ItemCallback<SchedulePackage.RenderedLesson> diffCallback) {
        super(diffCallback);
        this.teacherProfile = teacherProfile;
    }

    public static LessonsAdapter create(boolean teacherProfile) {
        DiffUtil.ItemCallback<SchedulePackage.RenderedLesson> diffCallback = new DiffUtil.ItemCallback<SchedulePackage.RenderedLesson>() {
            @Override
            public boolean areItemsTheSame(@NonNull SchedulePackage.RenderedLesson oldItem,
                                           @NonNull SchedulePackage.RenderedLesson newItem) {
                return oldItem.rootScheduleId != null
                        && oldItem.rootScheduleId.equals(newItem.rootScheduleId)
                        && oldItem.pair == newItem.pair
                        && oldItem.date.equals(newItem.date);
            }

            @Override
            public boolean areContentsTheSame(@NonNull SchedulePackage.RenderedLesson oldItem,
                                              @NonNull SchedulePackage.RenderedLesson newItem) {
                return oldItem.equals(newItem);
            }
        };
        return new LessonsAdapter(teacherProfile, diffCallback);
    }

    public void setListener(OnLessonClickListener listener) {
        this.listener = listener;
    }

    public void setTeacherProfile(boolean teacherProfile) {
        if (this.teacherProfile == teacherProfile) return;
        this.teacherProfile = teacherProfile;
        notifyDataSetChanged();
    }

    @NonNull
    @Override
    public LessonViewHolder onCreateViewHolder(@NonNull ViewGroup parent, int viewType) {
        android.view.View view = LayoutInflater.from(parent.getContext())
                .inflate(R.layout.item_lesson, parent, false);
        return new LessonViewHolder(view);
    }

    @Override
    public void onBindViewHolder(@NonNull LessonViewHolder holder, int position) {
        SchedulePackage.RenderedLesson lesson = getItem(position);
        holder.bind(lesson, listener);
    }

    class LessonViewHolder extends RecyclerView.ViewHolder {
        private final android.view.View vIndicator;
        private final TextView tvDate;
        private final TextView tvTime;
        private final TextView tvSubject;
        private final TextView tvGroup;
        private final TextView tvSubgroup;
        private final TextView tvTeacher;
        private final TextView tvStream;
        private final TextView tvRoom;
        private final TextView tvStatus;
        private final TextView tvChange;

        LessonViewHolder(@NonNull android.view.View itemView) {
            super(itemView);
            vIndicator = itemView.findViewById(R.id.v_indicator);
            tvDate = itemView.findViewById(R.id.tv_date);
            tvTime = itemView.findViewById(R.id.tv_time);
            tvSubject = itemView.findViewById(R.id.tv_subject);
            tvGroup = itemView.findViewById(R.id.tv_group);
            tvSubgroup = itemView.findViewById(R.id.tv_subgroup);
            tvTeacher = itemView.findViewById(R.id.tv_teacher);
            tvStream = itemView.findViewById(R.id.tv_stream);
            tvRoom = itemView.findViewById(R.id.tv_room);
            tvStatus = itemView.findViewById(R.id.tv_status);
            tvChange = itemView.findViewById(R.id.tv_change);
        }

        void bind(SchedulePackage.RenderedLesson l, OnLessonClickListener listener) {
            int indicatorColor;
            if (l.cancelled) {
                indicatorColor = 0xFFDC2626; // Красный
            } else if (l.replacementId != null && !l.replacementId.isEmpty()) {
                indicatorColor = 0xFFD97706; // Оранжевый/Замена
            } else if (l.stream) {
                indicatorColor = 0xFF059669; // Зеленый/Поток
            } else {
                indicatorColor = 0xFF2563EB; // Основной синий
            }
            if (vIndicator != null) {
                vIndicator.setBackgroundColor(indicatorColor);
            }

            tvDate.setText(l.date == null ? "" : DATE.format(l.date));
            String time = l.start + "–" + l.end;
            String typeStr = (l.lessonType == null || l.lessonType.isEmpty()) ? "" : " • " + l.lessonType;
            tvTime.setText("Пара " + l.pair + " • " + time + typeStr);
            tvSubject.setText(l.subject == null || l.subject.isEmpty() ? "Дисциплина не указана" : l.subject);

            tvGroup.setVisibility(teacherProfile ? android.view.View.VISIBLE : android.view.View.GONE);
            if (teacherProfile) {
                tvGroup.setText("👥 Группа: " + l.group);
            }

            tvSubgroup.setVisibility(l.subgroupName != null && !l.subgroupName.isEmpty() ? android.view.View.VISIBLE : android.view.View.GONE);
            if (l.subgroupName != null) {
                tvSubgroup.setText("🔹 Подгруппа: " + l.subgroupName);
            }

            String teacherText = l.teacherNames == null || l.teacherNames.isEmpty()
                    ? "Преподаватель не указан"
                    : "👤 " + join(l.teacherNames);
            tvTeacher.setText(teacherText);

            tvStream.setVisibility(l.stream ? android.view.View.VISIBLE : android.view.View.GONE);
            if (l.stream) {
                tvStream.setText("🌐 ЭИОС БГТУ (поток)");
            }

            tvRoom.setVisibility(l.stream ? android.view.View.GONE : android.view.View.VISIBLE);
            if (!l.stream) {
                String roomText = l.roomNames == null || l.roomNames.isEmpty()
                        ? "Кабинет —"
                        : "📍 ауд. " + join(l.roomNames);
                tvRoom.setText(roomText);
            }

            tvStatus.setVisibility(l.cancelled ? android.view.View.VISIBLE : android.view.View.GONE);
            if (l.cancelled) {
                tvStatus.setText("Отменено");
            }

            boolean isReplacement = l.replacementId != null && !l.replacementId.isEmpty();
            tvChange.setVisibility(isReplacement && !l.cancelled ? android.view.View.VISIBLE : android.view.View.GONE);
            if (isReplacement && !l.cancelled) {
                tvChange.setText("⚠️ Замена в расписании");
            }

            if (listener != null) {
                itemView.setOnClickListener(v -> listener.onLessonClick(l));
            }
        }

        private static String join(List<String> values) {
            StringBuilder b = new StringBuilder();
            for (String v : values) {
                if (b.length() > 0) b.append(", ");
                b.append(v);
            }
            return b.toString();
        }
    }

    public interface OnLessonClickListener {
        void onLessonClick(SchedulePackage.RenderedLesson lesson);
    }
}