namespace PmSchedule.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--import-source-xlsx")
        {
            try
            {
                var draft = Import.SourceWorkbookReader.Read(args[1]);
                Import.SourceWorkbookReader.Save(draft, args[2]);
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { imported = true, cells = draft.Cells.Count, sheets = draft.Cells.Select(c => c.Sheet).Distinct().Count(), draft.SourceFile }));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { imported = false, exception = ex.Message }));
                return 2;
            }
        }
        if (args.Length >= 2 && args[0] == "--validate-package")
        {
            try
            {
                var package = Data.PackageIO.Read(args[1]);
                var issues = Data.PackageValidator.Validate(package, requirePublishedAt: true);
                var errors = issues.Count(x => x.Severity == Data.ValidationSeverity.Error);
                var report = System.Text.Json.JsonSerializer.Serialize(new { valid = errors == 0, errors, warnings = issues.Count - errors, issues }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                if (args.Length >= 3) File.WriteAllText(args[2], report, new System.Text.UTF8Encoding(true));
                else Console.WriteLine(report);
                return errors == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                if (args.Length >= 3) File.WriteAllText(args[2], System.Text.Json.JsonSerializer.Serialize(new { valid = false, exception = ex.Message }), new System.Text.UTF8Encoding(true));
                return 2;
            }
        }
        if (args.Length >= 3 && args[0] == "--publish-package")
        {
            try
            {
                var package = Data.PackageIO.Read(args[1]);
                Data.PackageIO.Publish(args[2], package);
                if (args.Length >= 4) File.WriteAllText(args[3], "{\"published\":true}", new System.Text.UTF8Encoding(true));
                return 0;
            }
            catch (Exception ex)
            {
                if (args.Length >= 4) File.WriteAllText(args[3], System.Text.Json.JsonSerializer.Serialize(new { published = false, exception = ex.Message }), new System.Text.UTF8Encoding(true));
                return 2;
            }
        }
        if (args.Length >= 3 && args[0] == "--compare-packages")
        {
            try
            {
                var left = Data.PackageIO.Read(args[1]);
                var right = Data.PackageIO.Read(args[2]);
                var differences = new List<string>();
                foreach (var table in Data.PackageSchema.Tables.Keys)
                {
                    var a = left[table]; var b = right[table];
                    if (a.Count != b.Count) differences.Add($"{table}: row count {a.Count} vs {b.Count}");
                    for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
                        foreach (var column in Data.PackageSchema.Tables[table])
                            if (a[i].GetValueOrDefault(column, "") != b[i].GetValueOrDefault(column, "")) differences.Add($"{table} row {i + 1}, {column} differs");
                }
                var report = System.Text.Json.JsonSerializer.Serialize(new { equal = differences.Count == 0, differences }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                if (args.Length >= 4) File.WriteAllText(args[3], report, new System.Text.UTF8Encoding(true));
                else Console.WriteLine(report);
                return differences.Count == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                if (args.Length >= 4) File.WriteAllText(args[3], System.Text.Json.JsonSerializer.Serialize(new { equal = false, exception = ex.Message }), new System.Text.UTF8Encoding(true));
                return 2;
            }
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
