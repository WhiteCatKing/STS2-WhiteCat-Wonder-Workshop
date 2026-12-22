namespace OppressiveCombatUI.Modules.MapRotation;

internal static class Preference
{
    internal static string Location => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OppressiveCombatUI", "MapRotation", "orientation.txt");

    internal static bool Read(string path) =>
        !File.Exists(path) || File.ReadAllText(path).Trim() != "vertical";

    internal static string ZoomPath => Path.Combine(Path.GetDirectoryName(Location)!, "zoom.txt");

    internal static float ReadZoom(string path) =>
        File.Exists(path) && float.TryParse(File.ReadAllText(path), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float scale) && scale is > 0 and <= 1
            ? scale : 1;

    internal static void WriteZoom(string path, float value) =>
        Save(path, value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));

    internal static void Write(string path, bool horizontal) => Save(path, horizontal ? "horizontal" : "vertical");

    private static void Save(string path, string value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, value);
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
