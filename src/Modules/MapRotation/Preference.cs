namespace OppressiveCombatUI.Modules.MapRotation;

internal static class Preference
{
    internal static string Location => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OppressiveCombatUI", "MapRotation", "orientation.txt");

    internal static bool Read(string path) =>
        !File.Exists(path) || File.ReadAllText(path).Trim() != "vertical";

    internal static void Write(string path, bool horizontal)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, horizontal ? "horizontal" : "vertical");
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
