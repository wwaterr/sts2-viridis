using System.Linq;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cards;
using Viridis.Powers;

namespace Viridis.Hype;

/// <summary>
/// Shared Anti-Stomp-provider rules for Nailong Voice Changer.
/// Card text and gameplay must agree on which cards are affected.
/// </summary>
internal static class NailongVoiceChangerRules
{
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

    /// <summary>Cards that intrinsically provide Anti-Stomp, including Heavenly Melody while Nailong Voice Changer is active.</summary>
    internal static bool ProvidesAntiStomp(CardModel card)
        => GrantsAntiStomp(card)
            || (card is HeavenlyMelody && card.Owner?.Creature?.GetPower<FusionNailongVoiceChangerPower>() is not null);
}
