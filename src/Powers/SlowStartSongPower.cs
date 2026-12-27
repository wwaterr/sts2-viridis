using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Scaffolding.Content;
using MegaCrit.Sts2.Core.Models.Cards;
using Viridis.Cards;

namespace Viridis.Powers;

/// <summary>
/// 慢启动唱唱歌的能力：每个己方回合开始，把至多 Amount 张状态牌变化为歌回124（优先手牌）。
/// </summary>
public sealed class FusionSlowStartSongPower : ModPowerTemplate
{
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_SLOW_START_SONG_POWER.title");

    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_SLOW_START_SONG_POWER.description");

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/slow_start_song.ctex", "res://Viridis/images/powers/slow_start_song.ctex");

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player)
            return;

        await TransformStatusesAsync(choiceContext, player, Amount);
    }

    public async Task TransformStatusesAsync(PlayerChoiceContext choiceContext, Player player, int maxCount)
    {
        if (maxCount <= 0)
            return;

        var statuses = new List<CardModel>();
        CollectStatuses(PileType.Hand, player, statuses);
        CollectStatuses(PileType.Draw, player, statuses);
        CollectStatuses(PileType.Discard, player, statuses);

        if (statuses.Count == 0)
            return;

        var count = Math.Min(maxCount, statuses.Count);
        var transformations = new List<CardTransformation>();
        foreach (var original in statuses.Take(count))
        {
            var replacement = CombatState.CreateCard<HeavenlyMelody>(player);
            transformations.Add(new CardTransformation(original, replacement));
        }

        await CardCmd.Transform(transformations, null);
        Flash();
    }

    private static void CollectStatuses(PileType pileType, Player player, List<CardModel> output)
    {
        foreach (var card in pileType.GetPile(player).Cards)
        {
            if (card.Type == CardType.Status && card.IsTransformable)
                output.Add(card);
        }
    }
}
