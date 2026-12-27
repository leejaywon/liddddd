namespace Liddddd;

/// <summary>Overrides for testing, described in windows/README.md.</summary>
internal static class Development
{
    public static bool ForceLid { get; } = Environment.GetEnvironmentVariable("LIDDDDD_FORCE_LID") == "1";

    public static string? DataDirectory { get; } =
        Environment.GetEnvironmentVariable("LIDDDDD_DATA_DIR") is { Length: > 0 } path ? Path.GetFullPath(path) : null;

    /// <summary>The theme to use instead of the system's, or null.</summary>
    public static bool? IsLightTheme { get; } = Environment.GetEnvironmentVariable("LIDDDDD_THEME") switch
    {
        "light" => true,
        "dark" => false,
        _ => null,
    };
}
