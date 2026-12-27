using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Pools;
using Viridis.Powers;

namespace Viridis.Cards;

/// <summary>
/// 慢启动唱唱歌：2费-稀有-能力。
/// 基础：将10张感染随机加入抽牌堆与弃牌堆；每回合开始将2张状态牌变化为歌回124（优先手牌）。
/// 升级：打出本牌后立即额外触发一次变化。
/// </summary>
[RegisterCard(typeof(ViridisCardPool), StableEntryStem = "FusionSlowStartSong")]
public sealed class SlowStartSong : CultivateCard
{
    public SlowStartSong() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override IEnumerable<IHoverTip> CardSpecificHoverTips =>
    [
        HoverTipFactory.FromCard<Infection>(),
        HoverTipFactory.FromCard<HeavenlyMelody>()
    ];

    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var state = play.Player.Creature.CombatState;
        if (state is null)
            return;

        var rng = play.Player.RunState.Rng.CombatCardGeneration;
        var toDraw = new List<CardModel>();
        var toDiscard = new List<CardModel>();

        for (var i = 0; i < 10; i++)
        {
            var infection = state.CreateCard<Infection>(play.Player);
            if (rng.NextInt(2) == 0)
                toDraw.Add(infection);
            else
                toDiscard.Add(infection);
        }

        if (toDraw.Count > 0)
            await CardPileCmd.AddGeneratedCardsToCombat(toDraw, PileType.Draw, play.Player, CardPilePosition.Random);
        if (toDiscard.Count > 0)
            await CardPileCmd.AddGeneratedCardsToCombat(toDiscard, PileType.Discard, play.Player);

        var power = await PowerCmd.Apply<FusionSlowStartSongPower>(ctx, play.Player.Creature, 2m, play.Player.Creature, this);
        if (IsUpgraded && power is not null)
            await power.TransformStatusesAsync(ctx, play.Player, 2);
    }

    protected override void OnUpgrade()
    {
    }
}
