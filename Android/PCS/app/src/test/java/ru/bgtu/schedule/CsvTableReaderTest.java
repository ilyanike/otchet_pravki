package ru.bgtu.schedule;

import org.junit.Test;

import java.io.ByteArrayInputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.List;

import static org.junit.Assert.assertEquals;

public class CsvTableReaderTest {
    @Test public void readsCyrillicQuotedDelimiterQuotesAndMultiline() throws Exception {
        String csv = "Name;Comment\r\n\"Физика; общая\";\"кавычка \"\"внутри\"\"\nвторая строка\"\r\n";
        List<List<String>> rows = CsvTableReader.read(input(csv));
        assertEquals("Физика; общая", rows.get(1).get(0));
        assertEquals("кавычка \"внутри\"\nвторая строка", rows.get(1).get(1));
    }

    @Test public void acceptsBomAndRejectsRaggedRows() throws Exception {
        assertEquals("Name", CsvTableReader.read(input("\uFEFFName;Value\nА;Б\n")).get(0).get(0));
        try {
            CsvTableReader.read(input("A;B\n1\n"));
            throw new AssertionError("Expected column count error");
        } catch (IOException expected) { }
    }

    @Test public void preservesSignificantSpacesInSourceValues() throws Exception {
        List<List<String>> rows = CsvTableReader.read(input("OriginalName\n 309н \n"));
        assertEquals(" 309н ", rows.get(1).get(0));
        SchedulePackage.Table table = new SchedulePackage.Table(rows);
        assertEquals(" 309н ", table.rows.get(0).get("OriginalName"));
    }

    @Test public void keepsEmptyFieldsAndDoesNotIgnoreBlankShortRecords() throws Exception {
        List<List<String>> rows = CsvTableReader.read(input("A;B;C\n;;\n"));
        assertEquals(3, rows.get(1).size());
        assertEquals("", rows.get(1).get(0));
        assertEquals("", rows.get(1).get(2));
        try {
            CsvTableReader.read(input("A;B\n\n"));
            throw new AssertionError("Expected blank short record error");
        } catch (IOException expected) { }
    }

    @Test public void rejectsMalformedUtf8AndUnclosedQuote() throws Exception {
        try {
            CsvTableReader.read(new ByteArrayInputStream(new byte[]{(byte) 0xC3, 0x28}));
            throw new AssertionError("Expected UTF-8 error");
        } catch (IOException expected) { }
        try {
            CsvTableReader.read(input("A;B\n1;\"broken\n"));
            throw new AssertionError("Expected quote error");
        } catch (IOException expected) { }
    }

    private static ByteArrayInputStream input(String value) {
        return new ByteArrayInputStream(value.getBytes(StandardCharsets.UTF_8));
    }
}
