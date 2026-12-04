using System.IO;
using System.Text.Json;

namespace Limen;

public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized);

public static class WindowPlacementStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Limen", "window.json");

    public static WindowPlacement? Load(string? path = null)
    {
        path ??= FilePath;
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<WindowPlacement>(File.ReadAllText(path))
                : null;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(WindowPlacement placement, string? path = null)
    {
        path ??= FilePath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(placement));
        }
        catch
        {
        }
    }
}
