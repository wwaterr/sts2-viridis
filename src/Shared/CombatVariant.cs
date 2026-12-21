using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;

namespace ViridisCombat;

internal static class CombatVariant
{
    internal static bool OwnsModel(AbstractModel model) => model.GetType().Assembly == typeof(CombatVariant).Assembly;

    internal static bool Owns(Player p) => p.PlayerCombatState != null &&
        (OwnsModel(p.Character) || p.Deck.Cards.Any(OwnsModel) ||
         p.Relics.Any(OwnsModel) || p.Potions.Any(OwnsModel));
}
