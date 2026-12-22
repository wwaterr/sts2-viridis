using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Pools;

namespace Viridis.Cards;

/// <summary>
/// flos 模板仅供百科开关展示，隔离于普通卡池和随机生成。
/// 「歌回124」是独立的衍生牌。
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

public static class SongGachaCatalog
{
    public static IEnumerable<CardModel> AllCanonicalCards => [ModelDb.Card<SongRareRhapsody>()];
}

[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSongRareRhapsody")]
public sealed class SongRareRhapsody : SongPlaceholderCard
{
    public SongRareRhapsody() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }
}
