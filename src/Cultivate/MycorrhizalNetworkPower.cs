using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using Viridis.Cards;

namespace Viridis.Cultivate;

public sealed class FusionMycorrhizalNetworkPower : CultivatePowerBase
{
    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_MYCORRHIZAL_NETWORK_POWER.title");
    public override LocString Description => new("powers", "VIRIDIS_POWER_FUSION_MYCORRHIZAL_NETWORK_POWER.description");
    public override PowerStackType StackType => PowerStackType.Counter;

    // 等栽培区完成本回合生长、成熟及老农形态的额外产出。
    public override Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (Owner.Player != player || Owner.GetPower<FusionCultivateFieldPower>() is not { } field)
            return Task.CompletedTask;

        if (UpgradeRandom(player, field.Pending, Amount) > 0)
        {
            Flash();
            if (LocalContext.IsMe(player))
            {
                CultivatePileUI.Refresh(player);
                ReadyExtraHand.RefreshCardPreviews(player);
            }
        }
        return Task.CompletedTask;
    }

    internal static int UpgradeRandom(Player player, IEnumerable<Planting> plants, int count)
    {
        if (count <= 0)
            return 0;
        var choices = plants.Where(CanUpgrade).ToList();
        if (choices.Count <= count)
        {
            foreach (var plant in choices)
                UpgradeOne(player, plant);
            return choices.Count;
        }
        for (int i = 0; i < count; i++)
        {
            int index = player.RunState.Rng.CombatCardSelection.NextInt(choices.Count);
            var plant = choices[index];
            choices.RemoveAt(index);
            UpgradeOne(player, plant);
        }
        return count;
    }

    private static int Level(Planting p) => Math.Max(p.UpgradeLevel, p.Upgraded ? 1 : 0);

    private static bool CanUpgrade(Planting p)
    {
        if (p.IsReady)
            return p.ReadyCard?.IsUpgradable == true;
        if (p.Permanent)
            return p.Card?.IsUpgradable == true;
        return ModelDb.GetByIdOrNull<CardModel>(p.SourceId) is { } source && Level(p) < source.MaxUpgradeLevel;
    }

    private static void UpgradeOne(Player player, Planting p)
    {
        CardModel card;
        if (p.IsReady || p.Permanent)
        {
            // 已生成的牌保留原实例、费用修正和附魔。
            card = (p.IsReady ? p.ReadyCard : p.Card)!;
            CardCmd.Upgrade(card, CardPreviewStyle.None);
            if (p.Permanent && card is CultivateCard permanent)
            {
                p.StoredBlock = permanent.PermanentBlockValue;
                p.StoredDamage = permanent.PermanentDamageValue;
            }
        }
        else
        {
            // 生长中的材料只存有等级。用独立模型计算升级后的牌名和稀有度，不向战斗添加牌。
            card = ModelDb.GetByIdOrNull<CardModel>(p.SourceId)!.ToMutable();
            card.Owner = player;
            int goal = Level(p) + 1;
            for (int i = 0; i < goal; i++)
            {
                card.UpgradeInternal(silent: true);
                card.FinalizeUpgradeInternal();
            }
            if (p.SourceRarity != card.Rarity)
            {
                p.SourceRarity = card.Rarity;
                p.TargetRarity = CultivateSystem.TargetRarity(card.Rarity);
            }
        }

        p.UpgradeLevel = card.CurrentUpgradeLevel;
        p.Upgraded = card.IsUpgraded;
        p.Title = card.Title;
    }
}
