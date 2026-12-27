using Liddddd.Core;

namespace Liddddd;

internal static class AppData
{
    public static string Directory { get; } = Development.DataDirectory
        ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LidddddConstants.ProductName);

    /// <summary>Deletes only the app's own files, in case the folder holds anything else.</summary>
    public static void Delete()
    {
        if (!System.IO.Directory.Exists(Directory)) return;
        string[] names =
            [JsonSessionStore.SessionFileName, JsonSessionStore.LastStopFileName, JsonPreferencesStore.FileName];
        foreach (var name in names)
        {
            File.Delete(Path.Combine(Directory, name));
            File.Delete(Path.Combine(Directory, name + ".tmp"));
        }
        if (!System.IO.Directory.EnumerateFileSystemEntries(Directory).Any()) System.IO.Directory.Delete(Directory);
    }
}
