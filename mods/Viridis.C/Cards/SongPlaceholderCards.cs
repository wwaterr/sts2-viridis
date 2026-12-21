using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Pools;

namespace Viridis.Cards;

/// <summary>
/// 「乐曲」卡包占位牌基类：0 费消耗技能牌，复用占位卡面。
/// 通过不列入 card_pools.json，将其限定在「乐曲盲盒」事件中获取。
/// </summary>
public abstract class SongPlaceholderCard : PlaceholderArtCard
{
    protected SongPlaceholderCard(int cost, CardType type, CardRarity rarity, TargetType target)
        : base(cost, type, rarity, target)
    {
    }

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };

    public override bool CanBeGeneratedInCombat => false;

    public override bool CanBeGeneratedByModifiers => false;

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) => Task.CompletedTask;

    protected override void OnUpgrade()
    {
    }
}

/// <summary>乐曲卡包牌池索引：按稀有度分组提供 7 张普通、6 张罕见、5 张稀有乐曲牌。</summary>
public static class SongGachaCatalog
{
    public static IEnumerable<CardModel> AllCanonicalCards =>
        CommonCards.Concat(UncommonCards).Concat(RareCards).Select(static f => f());
    public static IReadOnlyList<Func<CardModel>> CommonCards { get; } =
    [
        ModelDb.Card<SongCommonPrelude>,
        ModelDb.Card<SongCommonBreeze>,
        ModelDb.Card<SongCommonHum>,
        ModelDb.Card<SongCommonChime>,
        ModelDb.Card<SongCommonEcho>,
        ModelDb.Card<SongCommonPulse>,
        ModelDb.Card<SongCommonWhisper>
    ];

    public static IReadOnlyList<Func<CardModel>> UncommonCards { get; } =
    [
        ModelDb.Card<SongUncommonBallad>,
        ModelDb.Card<SongUncommonNocturne>,
        ModelDb.Card<SongUncommonWaltz>,
        ModelDb.Card<SongUncommonChorus>,
        ModelDb.Card<SongUncommonSerenade>,
        ModelDb.Card<SongUncommonSonata>
    ];

    public static IReadOnlyList<Func<CardModel>> RareCards { get; } =
    [
        ModelDb.Card<SongRareOverture>,
        ModelDb.Card<SongRareRhapsody>,
        ModelDb.Card<SongRareSymphony>,
        ModelDb.Card<SongRareConcerto>,
        ModelDb.Card<SongRareEncore>
    ];
}

// =========================================================================
// 普通乐曲（7 张）
// =========================================================================

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongCommonPrelude")]
public sealed class SongCommonPrelude : SongPlaceholderCard
{
    public SongCommonPrelude() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongCommonBreeze")]
public sealed class SongCommonBreeze : SongPlaceholderCard
{
    public SongCommonBreeze() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongCommonHum")]
public sealed class SongCommonHum : SongPlaceholderCard
{
    public SongCommonHum() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongCommonChime")]
public sealed class SongCommonChime : SongPlaceholderCard
{
    public SongCommonChime() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongCommonEcho")]
public sealed class SongCommonEcho : SongPlaceholderCard
{
    public SongCommonEcho() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongCommonPulse")]
public sealed class SongCommonPulse : SongPlaceholderCard
{
    public SongCommonPulse() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongCommonWhisper")]
public sealed class SongCommonWhisper : SongPlaceholderCard
{
    public SongCommonWhisper() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }
}

// =========================================================================
// 罕见乐曲（6 张）
// =========================================================================

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongUncommonBallad")]
public sealed class SongUncommonBallad : SongPlaceholderCard
{
    public SongUncommonBallad() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongUncommonNocturne")]
public sealed class SongUncommonNocturne : SongPlaceholderCard
{
    public SongUncommonNocturne() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongUncommonWaltz")]
public sealed class SongUncommonWaltz : SongPlaceholderCard
{
    public SongUncommonWaltz() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongUncommonChorus")]
public sealed class SongUncommonChorus : SongPlaceholderCard
{
    public SongUncommonChorus() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongUncommonSerenade")]
public sealed class SongUncommonSerenade : SongPlaceholderCard
{
    public SongUncommonSerenade() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongUncommonSonata")]
public sealed class SongUncommonSonata : SongPlaceholderCard
{
    public SongUncommonSonata() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }
}

// =========================================================================
// 稀有乐曲（5 张）
// =========================================================================

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongRareOverture")]
public sealed class SongRareOverture : SongPlaceholderCard
{
    public SongRareOverture() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongRareRhapsody")]
public sealed class SongRareRhapsody : SongPlaceholderCard
{
    public SongRareRhapsody() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongRareSymphony")]
public sealed class SongRareSymphony : SongPlaceholderCard
{
    public SongRareSymphony() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongRareConcerto")]
public sealed class SongRareConcerto : SongPlaceholderCard
{
    public SongRareConcerto() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongRareEncore")]
public sealed class SongRareEncore : SongPlaceholderCard
{
    public SongRareEncore() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }
}
