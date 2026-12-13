using System.Reflection;

namespace Viridis;

internal static class ModPaths
{
    public static string Directory
    {
        get
        {
            var location = typeof(ModPaths).Assembly.Location;
            if (!string.IsNullOrWhiteSpace(location))
            {
                var dir = Path.GetDirectoryName(location);
                if (!string.IsNullOrWhiteSpace(dir))
                    return dir;
            }

            var baseDir = Path.Combine(AppContext.BaseDirectory, "mods", "Viridis");
            if (System.IO.Directory.Exists(baseDir))
                return baseDir;

            return Path.Combine(Environment.CurrentDirectory, "mods", "Viridis");
        }
    }

    public static string ModeFile => Path.Combine(Directory, "ViridisMode.cfg");
}

