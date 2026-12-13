using System.Text.Json;
using MegaCrit.Sts2.Core.Logging;

namespace Viridis.Config;

public enum ViridisVersion
{
    Main = 0,
    B = 1,
}

public static class ViridisMode
{
    private static ViridisVersion _current = ViridisVersion.Main;

    public static ViridisVersion Current => _current;

    public static ViridisVersion Load()
    {
        try
        {
            if (!File.Exists(ModPaths.ModeFile))
            {
                _current = ViridisVersion.Main;
                return _current;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(ModPaths.ModeFile));
            var root = doc.RootElement;
            var value = 0;
            if (root.TryGetProperty("Version", out var upper) && upper.TryGetInt32(out var parsedUpper))
                value = parsedUpper;
            else if (root.TryGetProperty("version", out var lower) && lower.TryGetInt32(out var parsedLower))
                value = parsedLower;
            else if (root.ValueKind == JsonValueKind.Number && root.TryGetInt32(out var parsedRoot))
                value = parsedRoot;

            _current = value == (int)ViridisVersion.B ? ViridisVersion.B : ViridisVersion.Main;
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] Failed to read {ModPaths.ModeFile}: {ex}");
            _current = ViridisVersion.Main;
        }

        return _current;
    }

    public static void Set(ViridisVersion version)
    {
        try
        {
            var json = JsonSerializer.Serialize(new { version = (int)version }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ModPaths.ModeFile, json);
            Log.Info($"[Viridis] Version mode saved: {version} (restart required)");
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] Failed to write {ModPaths.ModeFile}: {ex}");
        }
    }
}
