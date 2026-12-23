using System.Text;

namespace PmSchedule.Desktop.Data;

internal static class PackageIO
{
    public static Dictionary<string, List<Dictionary<string, string>>> Read(string path)
    {
        if (File.Exists(path) && Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            return OpenXmlPackage.Read(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException($"Папка пакета не найдена: {path}");
        var filesByName = Directory.EnumerateFiles(path, "*.csv")
            .ToDictionary(filePath => Path.GetFileName(filePath)!, StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.Ordinal);
        foreach (var table in PackageSchema.Tables.Keys)
        {
            var russianFile = PackageLocalization.RussianCsvFileName(table);
            var legacyFile = table + ".csv";
            var file = filesByName.GetValueOrDefault(russianFile) ?? filesByName.GetValueOrDefault(legacyFile);
            if (file is null || !File.Exists(file))
                throw new FileNotFoundException($"В пакете не найден обязательный файл «{russianFile}».", Path.Combine(path, russianFile));
            result[table] = CsvTable.ToRecords(CsvTable.Read(file), table);
        }
        return result;
    }

    public static string? Publish(string targetDirectory, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var errors = PackageValidator.Validate(tables, requirePublishedAt: true).Where(x => x.Severity == ValidationSeverity.Error).ToArray();
        if (errors.Length > 0) throw new InvalidDataException("Публикация заблокирована: " + string.Join(" | ", errors.Take(5).Select(x => x.Message)));

        var fullTarget = Path.GetFullPath(targetDirectory);
        var parent = Path.GetDirectoryName(fullTarget)!;
        Directory.CreateDirectory(parent);
        var name = Path.GetFileName(fullTarget);
        var temporary = Path.Combine(parent, "." + name + ".tmp-" + Guid.NewGuid().ToString("N"));
        var backup = Path.Combine(parent, "." + name + ".bak-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff"));
        var backupCreated = false;
        Directory.CreateDirectory(temporary);
        try
        {
            foreach (var table in PackageSchema.Tables.Keys)
            {
                var headers = PackageLocalization.ExportHeaders(table);
                var exportedRows = tables[table].Select(row => PackageLocalization.ExportRecord(table, row));
                CsvTable.Write(Path.Combine(temporary, PackageLocalization.RussianCsvFileName(table)), headers, exportedRows);
            }

            OpenXmlPackage.Write(Path.Combine(temporary, PackageLocalization.WorkbookFileName), tables);
            if (Directory.Exists(fullTarget))
            {
                Directory.Move(fullTarget, backup);
                backupCreated = true;
            }

            try
            {
                Directory.Move(temporary, fullTarget);
            }
            catch
            {
                if (backupCreated && Directory.Exists(backup) && !Directory.Exists(fullTarget))
                {
                    Directory.Move(backup, fullTarget);
                }

                throw;
            }
        }
        finally
        {
            if (Directory.Exists(temporary)) Directory.Delete(temporary, recursive: true);
        }

        return backupCreated ? backup : null;
    }

    public static string SerializeCsvPreview(string table, IReadOnlyList<Dictionary<string, string>> rows)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            var headers = PackageLocalization.ExportHeaders(table);
            var exportedRows = rows.Select(row => PackageLocalization.ExportRecord(table, row));
            CsvTable.Write(path, headers, exportedRows);
            return File.ReadAllText(path, Encoding.UTF8);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
