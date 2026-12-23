package ru.bgtu.schedule;

import android.content.Context;

import androidx.test.core.app.ActivityScenario;
import androidx.test.core.app.ApplicationProvider;
import androidx.test.ext.junit.runners.AndroidJUnit4;

import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;

import static androidx.test.espresso.Espresso.onView;
import static androidx.test.espresso.action.ViewActions.click;
import static androidx.test.espresso.action.ViewActions.replaceText;
import static androidx.test.espresso.assertion.ViewAssertions.matches;
import static androidx.test.espresso.matcher.ViewMatchers.isDisplayed;
import static androidx.test.espresso.matcher.ViewMatchers.withHint;
import static androidx.test.espresso.matcher.ViewMatchers.withText;

/** UI-тесты главного экрана мобильного приложения (Espresso). */
@RunWith(AndroidJUnit4.class)
public class MainActivityEspressoTest {
    @Before
    public void skipOnboardingPrompt() {
        Context context = ApplicationProvider.getApplicationContext();
        context.getSharedPreferences("profile", Context.MODE_PRIVATE)
                .edit()
                .putBoolean("onboardingDone", true)
                .putBoolean("weekMode", false)
                .apply();
    }

    @Test
    public void launchesMainScreenAndTogglesWeekMode() {
        try (ActivityScenario<MainActivity> scenario = ActivityScenario.launch(MainActivity.class)) {
            onView(withText("Расписание ПК БГТУ")).check(matches(isDisplayed()));
            onView(withText("Показать неделю")).perform(click());
            onView(withText("Показать день")).check(matches(isDisplayed()));
        }
    }

    @Test
    public void rejectsInvalidNonHttpsUrlWithDialogMessage() {
        try (ActivityScenario<MainActivity> scenario = ActivityScenario.launch(MainActivity.class)) {
            onView(withHint("HTTPS-ссылка на XLSX или CSV"))
                    .perform(replaceText("http://example.com/published.xlsx"));
            onView(withText("Обновить")).perform(click());
            android.os.SystemClock.sleep(300);
            onView(withText("Ошибка загрузки пакета")).check(matches(isDisplayed()));
        }
    }
}
