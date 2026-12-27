using Viridis.Cultivate;

namespace Viridis.Powers;

internal static class ViridisPowerIcons
{
    private const string Root = "res://Viridis/images/powers";
    private const string Fallback = "res://Viridis/images/ui/cultivate_pile.ctex";

    internal static string For(string typeName) => typeName switch
    {
        nameof(FusionCedarPower) => $"{Root}/cedar.ctex",
        nameof(FusionFlightPower) => $"{Root}/flight.ctex",
        nameof(FusionEmperorPower) => $"{Root}/emperor.ctex",
        nameof(FusionDay0Power) => $"{Root}/day0.ctex",
        nameof(FusionSlowStartSongPower) => $"{Root}/slow_start_song.ctex",
        nameof(FusionCuteCommotionPower) => $"{Root}/cute_commotion.ctex",
        nameof(FusionCoinStreamPower) => $"{Root}/coin_stream.ctex",
        nameof(FusionOverwaterPower) => $"{Root}/overwater.ctex",
        nameof(FusionLeafLitterPower) => $"{Root}/leaf_litter.ctex",
        nameof(FusionOldTreeRootsPower) => $"{Root}/old_tree_roots.ctex",
        nameof(FusionRootNetworkPower) => $"{Root}/root_network.ctex",
        nameof(FusionMycorrhizalNetworkPower) => $"{Root}/mycorrhizal_network.ctex",
        nameof(FusionMycorrhizaPower) => $"{Root}/mycorrhiza.ctex",
        nameof(FusionFlowerBudPower) => $"{Root}/flower_bud.ctex",
        nameof(FusionLandedRootPower) => $"{Root}/landed_root.ctex",
        nameof(FusionLeafVeinPower) => $"{Root}/leaf_vein.ctex",
        nameof(FusionForestLordPower) => $"{Root}/forest_lord.ctex",
        nameof(FusionCanopyPower) => $"{Root}/canopy.ctex",
        nameof(FusionNextCultivateEnergyPower) => $"{Root}/next_cultivate_energy.ctex",
        nameof(FusionNextCultivateFastPower) => $"{Root}/next_cultivate_fast.ctex",
        nameof(FusionDelayedDrawPower) => $"{Root}/delayed_draw.ctex",
        nameof(FusionDelayedGrowPower) => $"{Root}/delayed_grow.ctex",
        nameof(FusionNoCultivatePower) => $"{Root}/no_cultivate.ctex",
        nameof(FusionSymbiosisPower) => $"{Root}/symbiosis.ctex",
        nameof(FusionAncientTreePower) => $"{Root}/ancient_tree.ctex",
        nameof(FusionTreeRingMarkPower) => $"{Root}/tree_ring_mark.ctex",
        nameof(FusionMotherPlantPower) => "res://images/relics/ghost_seed.png",
        nameof(FusionTundraPower) => "res://images/relics/permafrost.png",
        nameof(FusionDeepRootPower) => "res://images/powers/hidden_roots_power.png",
        nameof(FusionSpringCyclePower) => "res://images/relics/stone_calendar.png",
        nameof(FusionWorldTreePower) => "res://images/relics/new_leaf.png",
        nameof(FusionPrimordialSporePower) => "res://images/relics/big_mushroom.png",
        nameof(FusionHumusCyclePower) => "res://images/powers/duplication_power.png",
        nameof(FusionSmugVillagerPower) => $"{Root}/smug_villager.ctex",
        nameof(FusionDocumentaryFiledPower) => $"{Root}/documentary_filed.ctex",
        nameof(FusionGreenFriendsPower) => $"{Root}/green_friends.ctex",
        _ => Fallback
    };
}
