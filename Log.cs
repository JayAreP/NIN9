namespace nin9;

// plain text log next to config.json. rolls at 1MB and never throws
internal static class Log
{
    private const long RollAt = 1024 * 1024;
    private static readonly object Gate = new();

    public static string FilePath { get; } = Path.Combine(ConfigStore.Dir, "log.txt");

    public static void Write(string text)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(ConfigStore.Dir);

                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > RollAt)
                {
                    File.Move(FilePath, Path.ChangeExtension(FilePath, ".1.txt"), overwrite: true);
                }

                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {text}{Environment.NewLine}");
            }
        }
        catch
        {
        }
    }

    public static void Error(string where, Exception ex)
    {
        Write($"ERROR {where}: {ex.GetType().Name}: {ex.Message}");
        Write(ex.StackTrace ?? "(no stack)");
    }
}
