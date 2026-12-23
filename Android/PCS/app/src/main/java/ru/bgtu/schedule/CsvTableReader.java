package ru.bgtu.schedule;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.nio.ByteBuffer;
import java.nio.charset.CodingErrorAction;
import java.util.ArrayList;
import java.util.List;

/** RFC-4180-style reader using the project semicolon separator. */
final class CsvTableReader {
    static List<List<String>> read(InputStream input) throws IOException {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        byte[] buffer = new byte[8192];
        int count;
        while ((count = input.read(buffer)) != -1) bytes.write(buffer, 0, count);
        if (bytes.size() > 32L * 1024L * 1024L) throw new IOException("CSV превышает допустимый размер 32 МБ.");
        String text;
        try {
            text = StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(bytes.toByteArray())).toString();
        } catch (java.nio.charset.CharacterCodingException e) { throw new IOException("CSV должен быть в корректной кодировке UTF-8.", e); }
        if (!text.isEmpty() && text.charAt(0) == '\uFEFF') text = text.substring(1);

        List<List<String>> rows = new ArrayList<>();
        List<String> row = new ArrayList<>();
        StringBuilder field = new StringBuilder();
        boolean quoted = false;
        boolean closedQuote = false;
        for (int i = 0; i < text.length(); i++) {
            char c = text.charAt(i);
            if (quoted) {
                if (c == '"') {
                    if (i + 1 < text.length() && text.charAt(i + 1) == '"') {
                        field.append('"'); i++;
                    } else { quoted = false; closedQuote = true; }
                } else field.append(c);
            } else if (c == '"' && field.length() == 0) {
                quoted = true;
            } else if (closedQuote && c == ';') {
                row.add(field.toString()); field.setLength(0); closedQuote = false;
            } else if (closedQuote && (c == '\n' || c == '\r')) {
                if (c == '\r' && i + 1 < text.length() && text.charAt(i + 1) == '\n') i++;
                row.add(field.toString()); field.setLength(0); closedQuote = false;
                rows.add(row);
                row = new ArrayList<>();
            } else if (closedQuote) {
                throw new IOException("CSV содержит данные после закрывающей кавычки.");
            } else if (c == ';') {
                row.add(field.toString()); field.setLength(0);
            } else if (c == '\n' || c == '\r') {
                if (c == '\r' && i + 1 < text.length() && text.charAt(i + 1) == '\n') i++;
                row.add(field.toString()); field.setLength(0);
                rows.add(row);
                row = new ArrayList<>();
            } else if (c == '"') throw new IOException("CSV содержит кавычку внутри незаключённого в кавычки поля.");
            else field.append(c);
        }
        if (quoted) throw new IOException("CSV содержит незакрытое поле в кавычках.");
        if (field.length() > 0 || !row.isEmpty()) {
            row.add(field.toString());
            rows.add(row);
        }
        if (!rows.isEmpty()) {
            int columns = rows.get(0).size();
            for (int i = 1; i < rows.size(); i++) if (rows.get(i).size() != columns)
                throw new IOException("CSV: запись " + (i + 1) + " содержит " + rows.get(i).size() + " полей вместо " + columns + ".");
        }
        return rows;
    }
}
