using System.Text.Json;

namespace nin9;

internal static class ConfigStore
{
    public static string Dir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NIN9");

    public static string FilePath { get; } = Path.Combine(Dir, "config.json");

    public static string? LoadError { get; private set; }

    public static bool FirstRun { get; private set; }

    public static MouseConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var file = JsonSerializer.Deserialize(File.ReadAllText(FilePath), ConfigJsonContext.Default.MouseConfig);
                if (file != null)
                {
                    file.Normalize();
                    return file;
                }
            }
            else
            {
                FirstRun = true;
            }
        }
        catch (Exception ex)
        {
            // busted json. start from defaults but keep the old file next door
            Log.Error("config load", ex);
            LoadError = ex.Message;

            try
            {
                File.Copy(FilePath, FilePath + ".bad", overwrite: true);
            }
            catch
            {
            }
        }

        return new MouseConfig();
    }

    public static void Save(MouseConfig file)
    {
        Directory.CreateDirectory(Dir);

        // temp then move so a reader never sees half a file
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, file.Json());
        File.Move(tmp, FilePath, overwrite: true);
        Log.Write("config saved");
    }
}
