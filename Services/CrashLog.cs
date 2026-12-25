namespace OpenQCY_Desktop.Services;

/// <summary>Appends failures to a file on this PC, next to the saved profile. Nothing is uploaded.</summary>
public static class CrashLog
{
    private const long MaximumLength = 1024 * 1024;

    public static void Write(string source, string? details)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenQCY Desktop");
            Directory.CreateDirectory(directory);
            var file = new FileInfo(Path.Combine(directory, "crash.log"));
            if (file.Exists && file.Length > MaximumLength)
            {
                file.Delete();
            }

            File.AppendAllText(
                file.FullName,
                $"[{DateTimeOffset.Now:O}] {source}: {details}{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Logging must never turn into a second failure.
        }
    }
}
