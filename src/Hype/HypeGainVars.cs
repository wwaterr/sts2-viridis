using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cards;

namespace Viridis.Hype;

/// <summary>
/// Shared preview maths for cards that gain Kaozi or Anti-Stomp. The card is
/// showing what HypeSystem.GainKaozi / GainAntiStomp would actually add in the
/// owner's current polarity state, so the normal DynamicVar green/red highlight
/// works like Strength-adjusted damage.
/// </summary>
internal static class HypeGainPreview
{
    internal static decimal KaoziGain(CardModel? card, decimal baseAmount)
    {
        int amount = (int)baseAmount;
        var player = card?.Owner;
        if (amount <= 0 || player?.Creature is null)
            return amount;

        int anti = HypeSystem.AntiStompStacks(player);
        if (anti <= 0)
            return amount;

        // With Essential Flirting, the would-be cancellation instead
        // converts this Kaozi gain into Anti-Stomp.
        if (player.Creature.GetPower<FusionEssentialFlirtingPower>() is not null)
            return 0m;

        int doubled = amount * 2;
        return Math.Max(0, doubled - anti);
    }

    internal static decimal AntiStompGain(CardModel? card, decimal baseAmount)
    {
        int amount = (int)baseAmount;
        var player = card?.Owner;
        if (amount <= 0 || player?.Creature is null)
            return amount;

        int kaozi = HypeSystem.KaoziStacks(player);
        if (kaozi <= 0)
            return amount;

        // With Essential Flirting, the would-be cancellation instead
        // converts this Anti-Stomp gain into Kaozi.
        if (player.Creature.GetPower<FusionEssentialFlirtingPower>() is not null)
            return 0m;

        int doubled = amount * 2;
        return Math.Max(0, doubled - kaozi);
    }
}

/// <summary>Kaozi gain var with polarity-aware card preview.</summary>
public sealed class KaoziGainVar : PowerVar<FusionKaoziPower>
{
    public KaoziGainVar(decimal amount) : base(amount) { }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
        if (card.Owner?.Creature is null)
            return;
        PreviewValue = HypeGainPreview.KaoziGain(card, BaseValue);
    }
}

/// <summary>Anti-Stomp gain var with polarity-aware card preview.</summary>
public sealed class AntiStompGainVar : PowerVar<FusionAntiStompPower>
{
    public AntiStompGainVar(decimal amount) : base(amount) { }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
        if (card.Owner?.Creature is null)
            return;
        PreviewValue = HypeGainPreview.AntiStompGain(card, BaseValue);
    }
}

/// <summary>IntVar variant used by Fruit Smash KaoziGain.</summary>
public sealed class KaoziGainIntVar : IntVar
{
    public KaoziGainIntVar(decimal amount) : base("KaoziGain", amount) { }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
        if (card.Owner?.Creature is null)
            return;
        PreviewValue = HypeGainPreview.KaoziGain(card, BaseValue);
    }
}

/// <summary>IntVar variant used by Mountain Climbing AntiStomp.</summary>
public sealed class AntiStompGainIntVar : IntVar
{
    public AntiStompGainIntVar(decimal amount) : base("AntiStomp", amount) { }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
        if (card.Owner?.Creature is null)
            return;
        PreviewValue = HypeGainPreview.AntiStompGain(card, BaseValue);
    }
}
