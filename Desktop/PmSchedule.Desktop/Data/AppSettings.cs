using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PmSchedule.Desktop.Data;

/// <summary>
/// Сохраняемые локальные настройки папок пользователя.
/// </summary>
internal sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [JsonPropertyName("Папка_публикации")]
    public string DefaultPublishFolder { get; set; } = "";

    [JsonPropertyName("Последний_путь_пакета")]
    public string LastWorkingPath { get; set; } = "";

    [JsonPropertyName("Последний_лист_замен")]
    public string LastSheetImportPath { get; set; } = "";

    [JsonPropertyName("Обучение_пройдено")]
    public bool TutorialCompleted { get; set; }

    private static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PmSchedule.Desktop",
        "Настройки.json");

    private static string LegacySettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PmSchedule.Desktop",
        "settings.json");

    public static AppSettings Load()
    {
        try
        {
            var path = File.Exists(SettingsPath) ? SettingsPath : (File.Exists(LegacySettingsPath) ? LegacySettingsPath : null);
            if (path is null)
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(path, Encoding.UTF8);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new AppSettings();
            }

            return new AppSettings
            {
                DefaultPublishFolder = ReadString(root, "Папка_публикации", "DefaultPublishFolder"),
                LastWorkingPath = ReadString(root, "Последний_путь_пакета", "LastWorkingPath"),
                LastSheetImportPath = ReadString(root, "Последний_лист_замен", "LastSheetImportPath"),
                TutorialCompleted = ReadBool(root, "Обучение_пройдено", "TutorialCompleted")
            };
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        var dir = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(SettingsPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string ReadString(JsonElement root, string primary, string fallback)
    {
        if (root.TryGetProperty(primary, out var p) && p.ValueKind == JsonValueKind.String)
        {
            return p.GetString() ?? "";
        }

        if (root.TryGetProperty(fallback, out var f) && f.ValueKind == JsonValueKind.String)
        {
            return f.GetString() ?? "";
        }

        return "";
    }

    private static bool ReadBool(JsonElement root, string primary, string fallback)
    {
        if (root.TryGetProperty(primary, out var p) && (p.ValueKind == JsonValueKind.True || p.ValueKind == JsonValueKind.False))
        {
            return p.GetBoolean();
        }

        if (root.TryGetProperty(fallback, out var f) && (f.ValueKind == JsonValueKind.True || f.ValueKind == JsonValueKind.False))
        {
            return f.GetBoolean();
        }

        return false;
    }
}
