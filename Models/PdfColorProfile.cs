using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FILIN.BatchExport.Models;

public sealed class RgbColor
{
    public string Name { get; set; } = "Цвет";
    public int R { get; set; }
    public int G { get; set; }
    public int B { get; set; }

    [JsonIgnore]
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    public override string ToString() => $"{Name} ({R}, {G}, {B})";
}

public sealed class PdfColorProfile
{
    public string Name { get; set; } = "Чёрный + исключения";
    public bool Enabled { get; set; } = true;
    public List<RgbColor> Exceptions { get; set; } = new();

    public PdfColorProfile Clone() => new()
    {
        Name = Name,
        Enabled = Enabled,
        Exceptions = Exceptions.Select(x => new RgbColor
        {
            Name = x.Name,
            R = x.R,
            G = x.G,
            B = x.B
        }).ToList()
    };
}

public sealed class ProfileStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string FolderPath { get; }
    public string FilePath { get; }

    public ProfileStore()
    {
        FolderPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "FILIN", "BatchExport");
        FilePath = Path.Combine(FolderPath, "profiles.json");
    }

    public List<PdfColorProfile> Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                var defaults = CreateDefaults();
                Save(defaults);
                return defaults;
            }

            var json = File.ReadAllText(FilePath);
            var profiles = JsonSerializer.Deserialize<List<PdfColorProfile>>(json, JsonOptions);
            if (profiles is { Count: > 0 })
                return profiles;
        }
        catch
        {
            // Damaged profile storage is preserved; defaults are returned for this session.
        }

        return CreateDefaults();
    }

    public void Save(IReadOnlyCollection<PdfColorProfile> profiles)
    {
        Directory.CreateDirectory(FolderPath);
        string tempPath = FilePath + ".tmp";
        string json = JsonSerializer.Serialize(profiles, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, FilePath, true);
    }

    private static List<PdfColorProfile> CreateDefaults() => new()
    {
        new PdfColorProfile
        {
            Name = "Чёрный + красный и синий",
            Enabled = true,
            Exceptions = new List<RgbColor>
            {
                new() { Name = "Красный", R = 255, G = 0, B = 0 },
                new() { Name = "Синий", R = 0, G = 0, B = 255 }
            }
        },
        new PdfColorProfile
        {
            Name = "Полностью чёрно-белый",
            Enabled = true,
            Exceptions = new List<RgbColor>()
        },
        new PdfColorProfile
        {
            Name = "Цветной без преобразования",
            Enabled = false,
            Exceptions = new List<RgbColor>()
        }
    };
}
