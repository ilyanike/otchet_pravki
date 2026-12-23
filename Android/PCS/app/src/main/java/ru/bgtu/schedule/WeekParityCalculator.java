package ru.bgtu.schedule;

import java.time.DayOfWeek;
import java.time.LocalDate;
import java.util.Map;

/** Shared schema 1.1 calendar semantics used by the schedule package. */
final class WeekParityCalculator {
    static final class Rule {
        final boolean excluded;
        final String override;
        Rule(boolean excluded, String override) { this.excluded = excluded; this.override = override; }
    }

    private WeekParityCalculator() { }

    static String weekTypeOn(LocalDate anchorDate, String anchorType,
                             Map<LocalDate, Rule> calendar, LocalDate date) {
        LocalDate anchor = anchorDate.with(DayOfWeek.MONDAY);
        LocalDate target = date.with(DayOfWeek.MONDAY);
        String current = anchorType;
        Rule anchorRule = calendar.get(anchor);
        if (anchorRule != null && anchorRule.override != null) current = anchorRule.override;
        long direction = target.isBefore(anchor) ? -1 : 1;
        for (LocalDate week = anchor; !week.equals(target); week = week.plusDays(7 * direction)) {
            LocalDate next = week.plusDays(7 * direction);
            Rule rule = calendar.get(next);
            if (rule != null && rule.excluded) {
                if (next.equals(target)) return null;
                continue;
            }
            if (rule != null && rule.override != null) current = rule.override;
            else current = "NUMERATOR".equals(current) ? "DENOMINATOR" : "NUMERATOR";
            if (next.equals(target)) return current;
        }
        return current;
    }
}
