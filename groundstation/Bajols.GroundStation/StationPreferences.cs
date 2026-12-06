namespace Bajols.GroundStation;

internal static class StationPreferences
{
    public static string? GetFilePath(string fileName)
    {
        var dataDirectory = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        return string.IsNullOrEmpty(dataDirectory)
            ? null
            : Path.Combine(dataDirectory, "Bajols.GroundStation", fileName);
    }

    public static void Write(string preferenceFile, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(preferenceFile)!);
        string temporaryFile = $"{preferenceFile}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryFile, value);
            File.Move(temporaryFile, preferenceFile, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryFile);
        }
    }
}
