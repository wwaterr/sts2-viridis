using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cards;
using Viridis.Config;
using Viridis.Powers;

namespace Viridis.Hype;

/// <summary>
/// Shared preview maths for cards that gain Kaozi or Anti-Stomp. Shows the
/// doubled gain amount (before mutual cancellation) when the opposite polarity
/// is active, so the DynamicVar green highlight reflects the 2x bonus.
/// </summary>
internal static class HypeGainPreview
{
    internal static decimal KaoziGain(CardModel? card, decimal baseAmount)
    {
        int amount = (int)baseAmount;
        var player = card?.Owner;
        if (amount <= 0 || player?.Creature is null || !ViridisSettings.IsFullHypeMode)
            return amount;

        int anti = HypeSystem.AntiStompStacks(player);
        if (anti <= 0)
            return amount;

        // With Essential Flirting, display the card's original printed amount.
        if (player.Creature.GetPower<FusionEssentialFlirtingPower>() is not null)
            return amount;

        return amount * 2;
    }

    internal static decimal AntiStompGain(CardModel? card, decimal baseAmount)
    {
        int amount = (int)baseAmount;
        var player = card?.Owner;
        if (amount <= 0 || player?.Creature is null || !ViridisSettings.IsFullHypeMode)
            return amount;

        int kaozi = HypeSystem.KaoziStacks(player);
        if (kaozi <= 0)
            return amount;

        // With Essential Flirting, display the card's original printed amount.
        if (player.Creature.GetPower<FusionEssentialFlirtingPower>() is not null)
            return amount;

        return amount * 2;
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
        if (card is HeavenlyMelody && card.Owner.Creature.GetPower<FusionNailongVoiceChangerPower>() is not null)
            PreviewValue = HypeGainPreview.AntiStompGain(card, BaseValue);
        else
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
        if (card is HeavenlyMelody && card.Owner.Creature.GetPower<FusionNailongVoiceChangerPower>() is not null)
            PreviewValue = HypeGainPreview.AntiStompGain(card, BaseValue);
        else
            PreviewValue = HypeGainPreview.KaoziGain(card, BaseValue);
    }
}

/// <summary>IntVar variant used by Mountain Climbing AntiStomp.</summary>
public sealed class AntiStompGainIntVar : IntVar
{
    public AntiStompGainIntVar(decimal amount) : base("AntiStomp", amount) { }

    public AntiStompGainIntVar(string name, decimal amount) : base(name, amount) { }

    public override void UpdateCardPreview(CardModel card, CardPreviewMode previewMode, Creature? target, bool runGlobalHooks)
    {
        base.UpdateCardPreview(card, previewMode, target, runGlobalHooks);
        if (card.Owner?.Creature is null)
            return;
        PreviewValue = HypeGainPreview.AntiStompGain(card, BaseValue);
    }
}
