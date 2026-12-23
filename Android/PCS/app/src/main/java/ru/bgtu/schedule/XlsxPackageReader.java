package ru.bgtu.schedule;

import android.util.Xml;

import org.xmlpull.v1.XmlPullParser;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.zip.ZipEntry;
import java.util.zip.ZipInputStream;

/** Reads the published schema 1.1 workbook representation without third-party libraries. */
final class XlsxPackageReader {
    private static final String REL_NS = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    static Map<String, List<List<String>>> read(InputStream source) throws Exception {
        Map<String, byte[]> files = unzip(source);
        byte[] workbook = required(files, "xl/workbook.xml");
        Map<String, String> rels = readRelationships(required(files, "xl/_rels/workbook.xml.rels"));
        List<String> shared = files.containsKey("xl/sharedStrings.xml")
                ? readSharedStrings(files.get("xl/sharedStrings.xml")) : new ArrayList<String>();
        Map<String, List<List<String>>> result = new HashMap<>();
        XmlPullParser parser = parser(workbook);
        int event;
        while ((event = parser.next()) != XmlPullParser.END_DOCUMENT) {
            if (event != XmlPullParser.START_TAG || !"sheet".equals(parser.getName())) continue;
            String name = parser.getAttributeValue(null, "name");
            String id = parser.getAttributeValue(REL_NS, "id");
            String target = rels.get(id);
            if (name == null || target == null) throw new IOException("Не удалось определить лист XLSX.");
            String path = normalizeWorksheetPath(target);
            result.put(name, readSheet(required(files, path), shared));
        }
        if (result.isEmpty()) throw new IOException("В XLSX не найдены листы данных.");
        return result;
    }

    private static Map<String, byte[]> unzip(InputStream source) throws IOException {
        Map<String, byte[]> files = new HashMap<>();
        ZipInputStream zip = new ZipInputStream(source);
        ZipEntry entry;
        byte[] buffer = new byte[8192];
        long totalBytes = 0;
        while ((entry = zip.getNextEntry()) != null) {
            if (!entry.isDirectory()) {
                ByteArrayOutputStream out = new ByteArrayOutputStream();
                int n; long entryBytes = 0;
                while ((n = zip.read(buffer)) != -1) {
                    entryBytes += n; totalBytes += n;
                    if (entryBytes > 16L * 1024L * 1024L || totalBytes > 64L * 1024L * 1024L)
                        throw new IOException("XLSX превышает допустимый размер данных.");
                    out.write(buffer, 0, n);
                }
                files.put(entry.getName(), out.toByteArray());
            }
            zip.closeEntry();
        }
        return files;
    }

    private static Map<String, String> readRelationships(byte[] xml) throws Exception {
        Map<String, String> result = new HashMap<>();
        XmlPullParser p = parser(xml);
        int e;
        while ((e = p.next()) != XmlPullParser.END_DOCUMENT) {
            if (e == XmlPullParser.START_TAG && "Relationship".equals(p.getName())) {
                result.put(p.getAttributeValue(null, "Id"), p.getAttributeValue(null, "Target"));
            }
        }
        return result;
    }

    private static List<String> readSharedStrings(byte[] xml) throws Exception {
        List<String> result = new ArrayList<>();
        XmlPullParser p = parser(xml);
        StringBuilder current = null;
        int depth = 0, e;
        while ((e = p.next()) != XmlPullParser.END_DOCUMENT) {
            if (e == XmlPullParser.START_TAG) {
                if ("si".equals(p.getName())) { current = new StringBuilder(); depth = 1; }
                else if (current != null) {
                    depth++;
                    if ("t".equals(p.getName())) current.append(p.nextText());
                }
            } else if (e == XmlPullParser.END_TAG && current != null) {
                if ("si".equals(p.getName())) { result.add(current.toString()); current = null; }
                else depth--;
            }
        }
        return result;
    }

    private static List<List<String>> readSheet(byte[] xml, List<String> shared) throws Exception {
        List<List<String>> rows = new ArrayList<>();
        XmlPullParser p = parser(xml);
        List<String> row = null;
        int maxCol = -1;
        String cellType = null, cellRef = null, value = "";
        int e;
        while ((e = p.next()) != XmlPullParser.END_DOCUMENT) {
            if (e == XmlPullParser.START_TAG) {
                if ("row".equals(p.getName())) { row = new ArrayList<>(); maxCol = -1; }
                else if ("c".equals(p.getName()) && row != null) {
                    cellRef = p.getAttributeValue(null, "r");
                    cellType = p.getAttributeValue(null, "t");
                    value = "";
                } else if (("v".equals(p.getName()) || "t".equals(p.getName())) && cellRef != null) {
                    value += p.nextText();
                }
            } else if (e == XmlPullParser.END_TAG) {
                if ("c".equals(p.getName()) && row != null && cellRef != null) {
                    int column = columnIndex(cellRef);
                    while (row.size() <= column) row.add("");
                    String resolved = value;
                    if ("s".equals(cellType) && !value.isEmpty()) {
                        int index = Integer.parseInt(value);
                        if (index < 0 || index >= shared.size()) throw new IOException("Некорректная ссылка XLSX sharedStrings.");
                        resolved = shared.get(index);
                    } else if ("b".equals(cellType)) {
                        if ("1".equals(value)) resolved = "true";
                        else if ("0".equals(value)) resolved = "false";
                    }
                    row.set(column, resolved);
                    maxCol = Math.max(maxCol, column);
                    cellRef = null;
                    cellType = null;
                } else if ("row".equals(p.getName()) && row != null) {
                    if (maxCol >= 0) rows.add(row);
                    row = null;
                }
            }
        }
        return rows;
    }

    private static int columnIndex(String cellRef) throws IOException {
        int result = 0, i = 0;
        while (i < cellRef.length() && Character.isLetter(cellRef.charAt(i))) {
            result = result * 26 + Character.toUpperCase(cellRef.charAt(i)) - 'A' + 1;
            i++;
        }
        if (i == 0) throw new IOException("Некорректная координата ячейки XLSX: " + cellRef);
        return result - 1;
    }

    static String normalizeWorksheetPath(String target) {
        String raw = target.replace('\\', '/');
        String prefixed = raw.startsWith("/") ? raw.substring(1) : (raw.startsWith("xl/") ? raw : "xl/" + raw);
        List<String> parts = new ArrayList<>();
        for (String segment : prefixed.split("/")) {
            if (segment.isEmpty() || ".".equals(segment)) continue;
            if ("..".equals(segment)) {
                if (!parts.isEmpty()) parts.remove(parts.size() - 1);
            } else {
                parts.add(segment);
            }
        }
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < parts.size(); i++) {
            if (i > 0) sb.append('/');
            sb.append(parts.get(i));
        }
        return sb.toString();
    }

    private static byte[] required(Map<String, byte[]> files, String name) throws IOException {
        byte[] value = files.get(name);
        if (value == null) throw new IOException("В XLSX отсутствует обязательная часть " + name + ".");
        return value;
    }

    private static XmlPullParser parser(byte[] bytes) throws Exception {
        XmlPullParser p = Xml.newPullParser();
        p.setInput(new ByteArrayInputStream(bytes), StandardCharsets.UTF_8.name());
        return p;
    }
}
