using Viridis.Cultivate;

namespace Viridis.Powers;

internal static class ViridisPowerIcons
{
    private const string Root = "res://Viridis/images/powers";
    private const string Fallback = "res://Viridis/images/ui/cultivate_pile.ctex";

    internal static string For(string typeName) => typeName switch
    {
        nameof(CedarPower) => $"{Root}/cedar.ctex",
        nameof(FlightPower) => $"{Root}/flight.ctex",
        nameof(EmperorPower) => $"{Root}/emperor.ctex",
        nameof(Day0Power) => $"{Root}/day0.ctex",
        nameof(SlowStartSongPower) => $"{Root}/slow_start_song.ctex",
        nameof(CuteCommotionPower) => $"{Root}/cute_commotion.ctex",
        nameof(CoinStreamPower) => $"{Root}/coin_stream.ctex",
        nameof(OverwaterPower) => $"{Root}/overwater.ctex",
        nameof(MuleDutyPower) => $"{Root}/mule_duty.ctex",
        nameof(LeafLitterPower) => $"{Root}/leaf_litter.ctex",
        nameof(OldTreeRootsPower) => $"{Root}/old_tree_roots.ctex",
        nameof(RootNetworkPower) => $"{Root}/root_network.ctex",
        nameof(MycorrhizaPower) => $"{Root}/mycorrhiza.ctex",
        nameof(FlowerBudPower) => $"{Root}/flower_bud.ctex",
        nameof(LandedRootPower) => $"{Root}/landed_root.ctex",
        nameof(LeafVeinPower) => $"{Root}/leaf_vein.ctex",
        nameof(ForestLordPower) => $"{Root}/forest_lord.ctex",
        nameof(CanopyPower) => $"{Root}/canopy.ctex",
        nameof(NextCultivateEnergyPower) => $"{Root}/next_cultivate_energy.ctex",
        nameof(NextCultivateFastPower) => $"{Root}/next_cultivate_fast.ctex",
        nameof(DelayedDrawPower) => $"{Root}/delayed_draw.ctex",
        nameof(DelayedGrowPower) => $"{Root}/delayed_grow.ctex",
        nameof(NoCultivatePower) => $"{Root}/no_cultivate.ctex",
        nameof(SymbiosisPower) => $"{Root}/symbiosis.ctex",
        nameof(AncientTreePower) => $"{Root}/ancient_tree.ctex",
        nameof(TreeRingMarkPower) => $"{Root}/tree_ring_mark.ctex",
        _ => Fallback
    };
}
