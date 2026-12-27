using System.Text.Json;
using System.Text.Json.Serialization;

namespace Liddddd.Core;

/// <summary>What the user chose in the menu for the next session.</summary>
public sealed record Preferences(TimeSpan Duration, int BatteryFloor, bool KeepDisplayOn)
{
    public static Preferences Default { get; } = new(Choices.DefaultDuration, Choices.DefaultBatteryFloor, false);
}

public sealed class JsonPreferencesStore(string directory)
{
    public const string FileName = "preferences.json";

    private readonly string path = Path.Combine(directory, FileName);

    /// <summary>Uses the default for each value that is missing or not a choice. Never throws.</summary>
    public Preferences Load()
    {
        try
        {
            if (SmallFile.Read(path) is { } data
                && JsonSerializer.Deserialize(data, PreferencesJson.Default.PreferencesFile) is { } file)
            {
                return new Preferences(
                    Choices.DurationOrDefault(TimeSpan.FromMinutes((long)file.DurationMinutes)),
                    Choices.BatteryFloorOrDefault(file.BatteryFloor),
                    file.KeepDisplayOn);
            }
        }
        catch (Exception e) when (e is JsonException or LidddddException)
        {
        }
        return Preferences.Default;
    }

    public void Save(Preferences preferences)
    {
        var file = new PreferencesFile(
            (int)preferences.Duration.TotalMinutes, preferences.BatteryFloor, preferences.KeepDisplayOn);
        SmallFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(file, PreferencesJson.Default.PreferencesFile));
    }
}

internal sealed record PreferencesFile(int DurationMinutes = 0, int BatteryFloor = 0, bool KeepDisplayOn = false);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(PreferencesFile))]
internal sealed partial class PreferencesJson : JsonSerializerContext;
