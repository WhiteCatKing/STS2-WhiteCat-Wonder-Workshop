using System.Globalization;
using GD = Godot.GD;

namespace OppressiveCombatUI.Core;

// Local display options live outside run saves and the replaceable mod directory.
// Separate files prevent a second game instance from overwriting unrelated edits.
internal sealed class LocalOption<T>(string module, string name, T fallback) where T : struct, IParsable<T>
{
    private T? cached;
    private string Location => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OppressiveCombatUI", module, name + ".txt");

    internal T Value
    {
        get => cached ??= Read();
        set
        {
            // Existing controls keep the session value even if the disk is read-only.
            if (!TrySet(value)) cached = value;
        }
    }

    internal bool TrySet(T value)
    {
        if (cached?.Equals(value) == true) return true;
        try
        {
            var path = Location;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Convert.ToString(value, CultureInfo.InvariantCulture));
                File.Move(temp, path, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            cached = value;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr($"[OppressiveCombatUI] Could not save {module}/{name}: {e.Message}");
            return false;
        }
    }

    private T Read()
    {
        try
        {
            if (File.Exists(Location) && T.TryParse(File.ReadAllText(Location).Trim(), CultureInfo.InvariantCulture, out var result))
                return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PrintErr($"[OppressiveCombatUI] Could not load {module}/{name}: {e.Message}");
        }
        return fallback;
    }
}
