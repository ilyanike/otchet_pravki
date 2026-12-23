using System.IO.Compression;
using System.Xml.Linq;

namespace PmSchedule.Desktop.Data;

/// <summary>
/// Общие вспомогательные методы для работы с OpenXML-архивами (.xlsx).
/// </summary>
internal static class OpenXmlHelpers
{
    public static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    public static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public static readonly XNamespace PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    public static readonly XNamespace ContentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";

    public static ZipArchiveEntry? FindEntry(ZipArchive archive, string entryPath)
    {
        var normalized = NormalizePath(entryPath);
        return archive.GetEntry(normalized)
            ?? archive.Entries.FirstOrDefault(e =>
                e.FullName.Replace('\\', '/').Equals(normalized, StringComparison.OrdinalIgnoreCase));
    }

    public static XDocument LoadXml(ZipArchive archive, string entryPath)
    {
        var entry = FindEntry(archive, entryPath)
            ?? throw new InvalidDataException($"В файле XLSX отсутствует обязательная часть {entryPath}.");
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    public static void WriteXml(ZipArchive archive, string entryPath, XDocument document)
    {
        var entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
        using var stream = entry.Open();
        document.Save(stream);
    }

    public static Dictionary<string, string> ReadWorkbookRelationships(ZipArchive archive)
    {
        var rels = LoadXml(archive, "xl/_rels/workbook.xml.rels");
        return rels.Root!
            .Elements(PackageRelNs + "Relationship")
            .Where(x => x.Attribute("Id") is not null && x.Attribute("Target") is not null)
            .ToDictionary(
                x => (string)x.Attribute("Id")!,
                x => (string)x.Attribute("Target")!,
                StringComparer.Ordinal);
    }

    public static string ResolveSheetEntryPath(string target)
    {
        var trimmed = target.Replace('\\', '/').TrimStart('/');
        var path = trimmed.StartsWith("xl/", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : "xl/" + trimmed;
        return NormalizePath(path);
    }

    public static List<string> ReadSharedStrings(ZipArchive archive)
    {
        if (FindEntry(archive, "xl/sharedStrings.xml") is null)
        {
            return [];
        }

        var doc = LoadXml(archive, "xl/sharedStrings.xml");
        return doc.Root!
            .Elements(MainNs + "si")
            .Select(si => string.Concat(
                si.Elements(MainNs + "t")
                    .Concat(si.Elements(MainNs + "r").Elements(MainNs + "t"))
                    .Select(t => t.Value)))
            .ToList();
    }

    public static string ReadCellValue(XElement cell, IReadOnlyList<string> sharedStrings, string booleanTrue = "true", string booleanFalse = "false")
    {
        var rawValue = cell.Element(MainNs + "v")?.Value ?? "";
        return (string?)cell.Attribute("t") switch
        {
            "s" => ReadSharedValue(sharedStrings, rawValue),
            "inlineStr" => string.Concat(cell.Descendants(MainNs + "t").Select(t => t.Value)),
            "str" => rawValue,
            "b" => rawValue == "1" ? booleanTrue : rawValue == "0" ? booleanFalse : rawValue,
            _ => rawValue
        };
    }

    public static string NormalizePath(string path)
    {
        var parts = new List<string>();
        foreach (var segment in path.Replace('\\', '/').Split('/'))
        {
            if (segment == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (segment.Length > 0 && segment != ".")
            {
                parts.Add(segment);
            }
        }

        return string.Join('/', parts);
    }

    public static int ColumnIndex(string reference)
    {
        var result = 0;
        foreach (var ch in reference.TakeWhile(char.IsLetter))
        {
            result = result * 26 + char.ToUpperInvariant(ch) - 'A' + 1;
        }

        return result - 1;
    }

    public static string ColumnName(int zeroBased)
    {
        var result = "";
        for (var n = zeroBased + 1; n > 0; n = (n - 1) / 26)
        {
            result = (char)('A' + (n - 1) % 26) + result;
        }

        return result;
    }

    private static string ReadSharedValue(IReadOnlyList<string> values, string rawIndex)
    {
        if (string.IsNullOrEmpty(rawIndex))
        {
            return "";
        }

        if (!int.TryParse(rawIndex, System.Globalization.CultureInfo.InvariantCulture, out var index)
            || index < 0
            || index >= values.Count)
        {
            throw new InvalidDataException($"XLSX содержит неверный индекс общей строки: {rawIndex}.");
        }

        return values[index];
    }
}
