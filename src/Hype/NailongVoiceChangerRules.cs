using System.Linq;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cards;

namespace Viridis.Hype;

/// <summary>
/// Shared card-cost and Anti-Stomp-provider rules for Nailong Voice Changer.
/// Card text and gameplay must agree on which cards are affected.
/// </summary>
internal static class NailongVoiceChangerRules
{
    /// <summary>0-cost cards use their printed cost; temporary cost reductions do not turn a 1-cost card into a target.</summary>
    internal static bool IsZeroCostCard(CardModel card)
        => !card.EnergyCost.CostsX && card.EnergyCost.Canonical == 0m;

    internal static bool GrantsAntiStomp(CardModel card)
    {
        if (card.Keywords.Contains(AntiStompKeyword.Value))
            return true;

        return card is ClimbHill
            or MountainClimbing
            or VtuberAppreciationStream
            or StreamEmperor
            or Boomerang;
    }

    /// <summary>Cards that intrinsically provide Anti-Stomp, matching the second clause of the power.</summary>
    internal static bool ProvidesAntiStomp(CardModel card)
        => GrantsAntiStomp(card);
}
