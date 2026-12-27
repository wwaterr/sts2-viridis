using Godot;

namespace Viridis;

internal static class ViridisKeywordIcons
{
    internal const string Cultivate = "res://Viridis/images/keywords/cultivate.ctex";
    internal const string PermanentCultivate = "res://Viridis/images/keywords/permanent_cultivate.ctex";
    internal const string Grow = "res://Viridis/images/keywords/grow.ctex";
    internal const string Harvest = "res://Viridis/images/keywords/harvest.ctex";
    internal const string Wither = "res://Viridis/images/keywords/wither.ctex";
    internal const string WitherXTo = "res://Viridis/images/keywords/wither_x_to.ctex";
    internal const string Gymnosperm = "res://Viridis/images/keywords/gymnosperm.ctex";
    internal const string Fern = "res://Viridis/images/keywords/fern.ctex";
    internal const string Consumable = "res://Viridis/images/keywords/consumable.ctex";
    internal const string ViewerCount = "res://Viridis/images/keywords/viewer_count.ctex";
    internal const string Kaozi = "res://Viridis/images/powers/kaozi.ctex";
    internal const string AntiStomp = "res://Viridis/images/powers/anti_stomp.ctex";
    internal const string TargetedHarvest = "res://Viridis/images/keywords/targeted_harvest.ctex";

    internal static Texture2D? Load(string path)
        => ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
}
