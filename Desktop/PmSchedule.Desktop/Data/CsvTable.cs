using System.Text;

namespace PmSchedule.Desktop.Data;

internal static class CsvTable
{
    public static List<string[]> Read(string path)
    {
        using var reader = new StreamReader(path, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        return Parse(reader.ReadToEnd());
    }

    public static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var justClosedQuote = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') { quoted = false; justClosedQuote = true; }
                else field.Append(ch);
            }
            else if (justClosedQuote && ch == ';') { row.Add(field.ToString()); field.Clear(); justClosedQuote = false; }
            else if (justClosedQuote && (ch == '\r' || ch == '\n'))
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear(); justClosedQuote = false;
                if (row.Any(x => x.Length > 0) || row.Count > 1) rows.Add(row.ToArray());
                row.Clear();
            }
            else if (justClosedQuote) throw new InvalidDataException("CSV содержит символ после закрывающей кавычки.");
            else if (ch == '"' && field.Length == 0) quoted = true;
            else if (ch == '"') throw new InvalidDataException("CSV содержит кавычку внутри незаключённого в кавычки поля.");
            else if (ch == ';') { row.Add(field.ToString()); field.Clear(); }
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                if (row.Any(x => x.Length > 0) || row.Count > 1) rows.Add(row.ToArray());
                row.Clear();
            }
            else field.Append(ch);
        }
        if (quoted) throw new InvalidDataException("CSV содержит незакрытое поле в кавычках.");
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            if (row.Any(x => x.Length > 0) || row.Count > 1) rows.Add(row.ToArray());
        }
        return rows;
    }

    public static void Write(string path, IReadOnlyList<string> headers, IEnumerable<IReadOnlyDictionary<string, string>> rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new StreamWriter(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        WriteRow(writer, headers);
        foreach (var row in rows) WriteRow(writer, headers.Select(h => row.TryGetValue(h, out var value) ? value : ""));
    }

    private static void WriteRow(TextWriter writer, IEnumerable<string> values) =>
        writer.WriteLine(string.Join(';', values.Select(Escape)));

    private static string Escape(string value)
    {
        if (!value.Contains(';') && !value.Contains('"') && !value.Contains('\r') && !value.Contains('\n')) return value;
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    public static List<Dictionary<string, string>> ToRecords(IReadOnlyList<string[]> rows, string tableName)
    {
        if (rows.Count == 0)
        {
            throw new InvalidDataException($"Таблица «{PackageLocalization.RussianTableName(tableName)}» пуста.");
        }

        var canonicalKeys = PackageLocalization.ResolveHeaderMapping(tableName, rows[0]);
        var result = new List<Dictionary<string, string>>();
        for (var r = 1; r < rows.Count; r++)
        {
            if (rows[r].Length != canonicalKeys.Length)
            {
                throw new InvalidDataException(
                    $"{PackageLocalization.RussianCsvFileName(tableName)}, строка {r + 1}: найдено полей {rows[r].Length}, ожидалось {canonicalKeys.Length}.");
            }

            var record = new Dictionary<string, string>(canonicalKeys.Length, StringComparer.Ordinal);
            for (var c = 0; c < canonicalKeys.Length; c++)
            {
                var key = canonicalKeys[c];
                record[key] = PackageLocalization.ImportValue(key, rows[r][c]);
            }

            result.Add(record);
        }

        return result;
    }
}
