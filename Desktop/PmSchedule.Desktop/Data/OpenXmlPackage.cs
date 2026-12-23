using System.IO.Compression;
using System.Xml.Linq;

namespace PmSchedule.Desktop.Data;

/// <summary>
/// Чтение и запись нормализованного пакета расписания в формате XLSX.
/// </summary>
internal static class OpenXmlPackage
{
    public static Dictionary<string, List<Dictionary<string, string>>> Read(string path)
    {
        using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read);

        var workbook = OpenXmlHelpers.LoadXml(archive, "xl/workbook.xml");
        var targets = OpenXmlHelpers.ReadWorkbookRelationships(archive);
        var shared = OpenXmlHelpers.ReadSharedStrings(archive);

        var result = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.Ordinal);
        foreach (var sheet in workbook.Root!.Element(OpenXmlHelpers.MainNs + "sheets")!.Elements(OpenXmlHelpers.MainNs + "sheet"))
        {
            var rawName = (string?)sheet.Attribute("name") ?? "";
            var name = PackageLocalization.ResolveCanonicalTable(rawName);
            if (name is null)
            {
                continue;
            }

            var id = (string?)sheet.Attribute(OpenXmlHelpers.RelNs + "id") ?? "";
            if (!targets.TryGetValue(id, out var target))
            {
                throw new InvalidDataException($"Для листа «{rawName}» не найдена связь в XLSX.");
            }

            var entry = OpenXmlHelpers.ResolveSheetEntryPath(target);
            var document = OpenXmlHelpers.LoadXml(archive, entry);
            var rows = ReadSheetRows(document, shared);

            if (rows.Count == 0)
            {
                throw new InvalidDataException($"Лист «{rawName}» пуст.");
            }

            var expectedCount = PackageSchema.Tables[name].Length;
            var grid = rows.Values.ToArray();
            var actualHeaders = Enumerable.Range(0, expectedCount)
                .Select(i => grid[0].TryGetValue(i, out var value) ? value : "")
                .ToArray();
            var canonicalKeys = PackageLocalization.ResolveHeaderMapping(name, actualHeaders);

            var records = new List<Dictionary<string, string>>();
            foreach (var row in grid.Skip(1))
            {
                if (row.Values.All(string.IsNullOrEmpty))
                {
                    continue;
                }

                var record = new Dictionary<string, string>(canonicalKeys.Length, StringComparer.Ordinal);
                for (var i = 0; i < canonicalKeys.Length; i++)
                {
                    var key = canonicalKeys[i];
                    var rawValue = row.TryGetValue(i, out var value) ? value : "";
                    record[key] = PackageLocalization.ImportValue(key, rawValue);
                }

                records.Add(record);
            }

            result[name] = records;
        }

        foreach (var name in PackageSchema.Tables.Keys)
        {
            if (!result.ContainsKey(name))
            {
                throw new InvalidDataException($"В XLSX отсутствует обязательный лист «{PackageLocalization.RussianTableName(name)}».");
            }
        }

        return result;
    }

    public static void Write(string path, IReadOnlyDictionary<string, List<Dictionary<string, string>>> tables)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var names = PackageSchema.Tables.Keys.ToArray();

        OpenXmlHelpers.WriteXml(archive, "[Content_Types].xml", new XDocument(
            new XElement(
                OpenXmlHelpers.ContentTypesNs + "Types",
                new XAttribute(XNamespace.Xmlns + "r", OpenXmlHelpers.RelNs),
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Default",
                    new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Default",
                    new XAttribute("Extension", "xml"),
                    new XAttribute("ContentType", "application/xml")),
                new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Override",
                    new XAttribute("PartName", "/xl/workbook.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                names.Select((_, i) => new XElement(
                    OpenXmlHelpers.ContentTypesNs + "Override",
                    new XAttribute("PartName", $"/xl/worksheets/sheet{i + 1}.xml"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"))))));

        OpenXmlHelpers.WriteXml(archive, "_rels/.rels", new XDocument(
            new XElement(
                OpenXmlHelpers.PackageRelNs + "Relationships",
                new XElement(
                    OpenXmlHelpers.PackageRelNs + "Relationship",
                    new XAttribute("Id", "rId1"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                    new XAttribute("Target", "xl/workbook.xml")))));

        OpenXmlHelpers.WriteXml(archive, "xl/workbook.xml", new XDocument(
            new XElement(
                OpenXmlHelpers.MainNs + "workbook",
                new XAttribute(XNamespace.Xmlns + "r", OpenXmlHelpers.RelNs),
                new XElement(
                    OpenXmlHelpers.MainNs + "sheets",
                    names.Select((name, i) => new XElement(
                        OpenXmlHelpers.MainNs + "sheet",
                        new XAttribute("name", PackageLocalization.RussianTableName(name)),
                        new XAttribute("sheetId", i + 1),
                        new XAttribute(OpenXmlHelpers.RelNs + "id", $"rId{i + 1}")))))));

        OpenXmlHelpers.WriteXml(archive, "xl/_rels/workbook.xml.rels", new XDocument(
            new XElement(
                OpenXmlHelpers.PackageRelNs + "Relationships",
                names.Select((_, i) => new XElement(
                    OpenXmlHelpers.PackageRelNs + "Relationship",
                    new XAttribute("Id", $"rId{i + 1}"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                    new XAttribute("Target", $"worksheets/sheet{i + 1}.xml"))))));

        for (var i = 0; i < names.Length; i++)
        {
            var table = names[i];
            var canonicalHeaders = PackageSchema.Tables[table];
            var russianHeaders = PackageLocalization.ExportHeaders(table);
            var rows = new List<IReadOnlyList<string>> { russianHeaders };
            rows.AddRange(tables[table].Select(record =>
                (IReadOnlyList<string>)canonicalHeaders
                    .Select(h => PackageLocalization.ExportValue(h, record.GetValueOrDefault(h, "")))
                    .ToArray()));

            var sheetData = new XElement(OpenXmlHelpers.MainNs + "sheetData");
            for (var r = 0; r < rows.Count; r++)
            {
                var row = new XElement(OpenXmlHelpers.MainNs + "row", new XAttribute("r", r + 1));
                for (var c = 0; c < rows[r].Count; c++)
                {
                    var cell = new XElement(
                        OpenXmlHelpers.MainNs + "c",
                        new XAttribute("r", OpenXmlHelpers.ColumnName(c) + (r + 1)),
                        new XAttribute("t", "inlineStr"),
                        new XElement(
                            OpenXmlHelpers.MainNs + "is",
                            new XElement(
                                OpenXmlHelpers.MainNs + "t",
                                new XAttribute(XNamespace.Xml + "space", "preserve"),
                                rows[r][c])));
                    row.Add(cell);
                }

                sheetData.Add(row);
            }

            OpenXmlHelpers.WriteXml(archive, $"xl/worksheets/sheet{i + 1}.xml", new XDocument(new XElement(OpenXmlHelpers.MainNs + "worksheet", sheetData)));
        }
    }

    private static SortedDictionary<int, SortedDictionary<int, string>> ReadSheetRows(XDocument document, IReadOnlyList<string> sharedStrings)
    {
        var rows = new SortedDictionary<int, SortedDictionary<int, string>>();
        foreach (var row in document.Descendants(OpenXmlHelpers.MainNs + "row"))
        {
            var rowNumber = int.TryParse((string?)row.Attribute("r"), out var parsedRow) ? parsedRow : rows.Count + 1;
            var cells = new SortedDictionary<int, string>();
            foreach (var cell in row.Elements(OpenXmlHelpers.MainNs + "c"))
            {
                var reference = (string?)cell.Attribute("r") ?? "A1";
                var column = OpenXmlHelpers.ColumnIndex(reference);
                cells[column] = OpenXmlHelpers.ReadCellValue(cell, sharedStrings);
            }

            rows[rowNumber] = cells;
        }

        return rows;
    }
}
