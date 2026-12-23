package ru.bgtu.schedule;

import org.junit.Test;

import java.time.LocalDate;
import java.util.HashMap;
import java.util.Map;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

public class WeekParityCalculatorTest {
    private static final LocalDate ANCHOR = LocalDate.parse("2026-12-09");

    @Test public void alternatesAroundAnchorAndIgnoresAnchorWeekday() {
        Map<LocalDate, WeekParityCalculator.Rule> rules = new HashMap<>();
        assertEquals("NUMERATOR", type(rules, "2026-12-07"));
        assertEquals("DENOMINATOR", type(rules, "2026-12-14"));
        assertEquals("DENOMINATOR", type(rules, "2026-11-30"));
    }

    @Test public void excludedWeekHasNoTypeAndDoesNotShiftFollowingWeeks() {
        Map<LocalDate, WeekParityCalculator.Rule> rules = new HashMap<>();
        rules.put(LocalDate.parse("2026-12-14"), new WeekParityCalculator.Rule(true, null));
        assertNull(type(rules, "2026-12-14"));
        assertEquals("DENOMINATOR", type(rules, "2026-12-21"));
    }

    @Test public void overrideBecomesBasisForNextIncludedWeek() {
        Map<LocalDate, WeekParityCalculator.Rule> rules = new HashMap<>();
        rules.put(LocalDate.parse("2026-12-21"), new WeekParityCalculator.Rule(false, "NUMERATOR"));
        assertEquals("NUMERATOR", type(rules, "2026-12-21"));
        assertEquals("DENOMINATOR", type(rules, "2026-12-28"));
    }

    @Test public void appliesOverridesWhenWalkingBackward() {
        Map<LocalDate, WeekParityCalculator.Rule> rules = new HashMap<>();
        rules.put(LocalDate.parse("2026-11-23"), new WeekParityCalculator.Rule(false, "NUMERATOR"));
        assertEquals("NUMERATOR", type(rules, "2026-11-23"));
        assertEquals("DENOMINATOR", type(rules, "2026-11-16"));
    }

    @Test public void crossesYearAndLeapFebruaryByCalendarWeeks() {
        Map<LocalDate, WeekParityCalculator.Rule> rules = new HashMap<>();
        assertEquals("NUMERATOR", type(rules, "2027-01-04"));
        assertEquals("DENOMINATOR", WeekParityCalculator.weekTypeOn(LocalDate.parse("2024-02-28"), "NUMERATOR", rules, LocalDate.parse("2024-03-04")));
    }

    @Test public void booleanFieldsRejectNumericAliases() throws Exception {
        assertTrue(SchedulePackage.parseBoolean("true", "test"));
        assertFalse(SchedulePackage.parseBoolean("FALSE", "test"));
        assertTrue(SchedulePackage.parseBoolean("Да", "test"));
        assertFalse(SchedulePackage.parseBoolean("Нет", "test"));
        try {
            SchedulePackage.parseBoolean("1", "test");
            throw new AssertionError("Expected strict boolean validation");
        } catch (java.io.IOException expected) { }
        try {
            SchedulePackage.parseBoolean("0", "test");
            throw new AssertionError("Expected strict boolean validation");
        } catch (java.io.IOException expected) { }
    }

    private static String type(Map<LocalDate, WeekParityCalculator.Rule> rules, String date) {
        return WeekParityCalculator.weekTypeOn(ANCHOR, "NUMERATOR", rules, LocalDate.parse(date));
    }
}
