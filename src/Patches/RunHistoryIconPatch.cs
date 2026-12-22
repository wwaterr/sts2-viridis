using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using MegaCrit.Sts2.Core.Runs;

namespace Viridis.Patches;

// History uses the raw texture as a minimum size. Keep the 256px art elsewhere.
[HarmonyPatch(typeof(NRunHistoryPlayerIcon), nameof(NRunHistoryPlayerIcon.LoadRun))]
internal static class RunHistoryIconPatch
{
    private static void Prefix(NRunHistoryPlayerIcon __instance, RunHistoryPlayer player)
    {
        if (player.Character != ModelDb.GetId<ViridisCharacter>() ||
            __instance.GetNodeOrNull<TextureRect>("%Icon") is not { } icon)
            return;

        icon.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        icon.CustomMinimumSize = new Vector2(85, 85);
    }
}
