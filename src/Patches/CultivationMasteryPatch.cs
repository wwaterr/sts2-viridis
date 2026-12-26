using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cards;

namespace Viridis.Patches;

// Includes newly acquired rewards, generated cards and detached previews with an owner.
[HarmonyPatch(typeof(CardModel), nameof(CardModel.Owner), MethodType.Setter)]
internal static class CultivationMasteryPatch
{
    [HarmonyPostfix]
    private static void Postfix(CardModel __instance)
    {
        if (__instance is CultivationMastery mastery && mastery.Owner is { } owner)
            mastery.SyncDamage(owner);
    }
}
