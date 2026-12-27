namespace Liddddd.Core;

/// <summary>Whole-file access for small state files. Every failure is a <see cref="LidddddError.StoreInaccessible"/>.</summary>
internal static class SmallFile
{
    public const int MaximumSize = 16 * 1024;

    /// <returns>Null if there is no file. A file over the size limit comes back empty, which is not valid JSON.</returns>
    public static byte[]? Read(string path) => Access(() =>
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length > MaximumSize) return [];
            var data = new byte[file.Length];
            file.ReadExactly(data);
            return data;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    });

    /// <summary>Writes beside the file and then moves over it, so a crash cannot leave half a file.</summary>
    public static void Write(string path, byte[] data) => Access<object?>(() =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(data);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite: true);
        return null;
    });

    public static void Delete(string path) => Access<object?>(() =>
    {
        try { File.Delete(path); } catch (DirectoryNotFoundException) { }
        return null;
    });

    private static T Access<T>(Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new LidddddException(LidddddError.StoreInaccessible, e);
        }
    }
}
