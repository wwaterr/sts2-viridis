using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using STS2RitsuLib.Scaffolding.Content;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using Viridis.Characters;
using Viridis.Config;
using MegaCrit.Sts2.Core.Localization;
using Viridis.Pools;
using Viridis.Powers;
using Viridis.Cultivate;

namespace Viridis.Cards;

/// <summary>小松绿卡牌基类：封装伤害 / 格挡 / 库数。</summary>
public abstract class CultivateCard : ModCardTemplate
{
    // 仅改变显示文字，原始标题与卡牌 ID 保持不变。
    public override string Title
    {
        get
        {
            if (this is not (MountainHedge or Mabaoer) || ViridisSettings.StreamerMode)
                return base.Title;

            var name = new LocString("cards", Id.Entry + ".alternateTitle").GetFormattedText();
            return IsUpgraded ? name + "+" : name;
        }
    }

    // 手动打出能力牌时使用游戏提供的表现入口。山绿篱已有 PowerUp。
    public override Task OnEnqueuePlayVfx(Creature? target)
    {
        if (Type == CardType.Power && this is not MountainHedge)
            ViridisMotion.Play(Owner, CreatureAnimator.castTrigger);

        return base.OnEnqueuePlayVfx(target);
    }

    // Fusion owns a complete art set. A and B may change their illustrations independently.
    internal static string PortraitFor(System.Type type) =>
        $"res://Viridis/images/cards/{System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(type.Name)}.ctex";

    public override CardAssetProfile AssetProfile =>
        new(PortraitPath: CultivateCard.PortraitFor(GetType()));

    protected CultivateCard(int cost, CardType type, CardRarity rarity, TargetType target)
        : base(cost, type, rarity, target)
    {
    }

    /// <summary>卡面是否显示“栽培”关键词；只给真正执行栽培的牌开启。</summary>
    protected virtual bool ShowsCultivateKeyword => false;

    /// <summary>卡面是否显示“生长”关键词；只给描述里带生长效果的牌开启。</summary>
    protected virtual bool ShowsGrowKeyword => false;

    public override IEnumerable<CardKeyword> CanonicalKeywords
    {
        get
        {
            var keywords = base.CanonicalKeywords.ToList();
            if (ShowsCultivateKeyword)
                keywords.Add(CultivateKeyword.Value);
            if (ShowsGrowKeyword)
                keywords.Add(GrowKeyword.Value);
            return keywords;
        }
    }

    // The generator routes individual overrides through CardSpecificHoverTips
    // so that even cards that replace the base list keep C's mechanic hints.
    protected sealed override IEnumerable<IHoverTip> AdditionalHoverTips =>
        CardSpecificHoverTips.Concat(FusionCardTips.For(this)).DistinctBy(tip => tip.Id);

    protected virtual IEnumerable<IHoverTip> CardSpecificHoverTips
    {
        get
        {
            var tips = (ShowsCultivateKeyword, ShowsGrowKeyword) switch
            {
                (true, _) => new List<IHoverTip> { CultivateTips.Harvest },
                (_, true) => new List<IHoverTip> { CultivateTips.Cultivate, CultivateTips.Harvest },
                _ => base.AdditionalHoverTips.ToList()
            };

            if (TargetedHarvestCardId is not null)
                tips.Add(CultivateTips.TargetedHarvest);

            return tips;
        }
    }

    /// <summary>这张牌被栽培时触发；默认无效果。</summary>
    public virtual Task OnCultivated(PlayerChoiceContext ctx, Player player) => Task.CompletedTask;

    /// <summary>定向收获：若非 null，则栽培此牌成熟时固定收获该 ModelId 对应的卡牌。</summary>
    public virtual ModelId? TargetedHarvestCardId => null;

    /// <summary>这张牌是否走“永久栽培”路径（不进入收获倒计时）。</summary>
    public virtual bool CultivatesPermanently => false;

    /// <summary>永久栽培时首次触发使用的格挡值。</summary>
    public virtual decimal PermanentBlockValue => 0m;

    /// <summary>永久栽培时首次触发使用的伤害值。</summary>
    public virtual decimal PermanentDamageValue => 0m;

    /// <summary>当前栽培区中的牌数。</summary>
    protected new static int Pile(CardPlay play) => CultivateSystem.PileCount(play.Player);

    // 自动打出时只在原目标失效后补选一次，伤害和后续减益始终指向同一个敌人。
    protected static Creature? ResolveEnemy(CardPlay play)
    {
        if (CanStillHit(play, play.Target))
            return play.Target;
        if (!play.IsAutoPlay || play.Player.Creature.CombatState?.HittableEnemies is not { Count: > 0 } enemies)
            return null;
        return play.Player.RunState.Rng.CombatTargets.NextItem(enemies);
    }

    protected static bool CanStillHit(CardPlay play, Creature? target) =>
        target is { IsAlive: true } && play.Player.Creature.CombatState?.Enemies.Contains(target) == true
            && target.IsHittable;

    protected async Task HitCalculatedEnemy(PlayerChoiceContext ctx, CardPlay play)
    {
        if (ResolveEnemy(play) is not { } target)
            return;
        await DamageCmd.Attack(DynamicVars.CalculatedDamage)
            .FromCard(this, play)
            .Targeting(target)
            .WithHitFx("vfx/vfx_attack_slash")
            .Execute(ctx);
    }

    protected async Task Hit(PlayerChoiceContext ctx, CardPlay play, Creature target, decimal amount, int hits = 1)
    {
        if (play.Card.TargetType == TargetType.AnyEnemy && !CanStillHit(play, target))
            return;
        await DamageCmd.Attack(amount).WithHitCount(hits)
            .FromCard(this, play).Targeting(target).Execute(ctx);
    }

    protected async Task HitAll(PlayerChoiceContext ctx, CardPlay play, decimal amount, int hits = 1)
    {
        if (CombatState is not { } combat)
            return;

        await DamageCmd.Attack(amount).WithHitCount(hits)
            .FromCard(this, play).TargetingAllOpponents(combat).Execute(ctx);
    }

    protected async Task Block(PlayerChoiceContext ctx, CardPlay play, decimal amount)
    {
        await CreatureCmd.GainBlock(play.Player.Creature, amount, BlockProps.card, play);
    }

    /// <summary>给目标施加能力（易伤 / 虚弱 / 力量等）。</summary>
    protected async Task Apply<T>(PlayerChoiceContext ctx, CardPlay play, Creature target, decimal amount)
        where T : PowerModel
    {
        if (play.Card.TargetType == TargetType.AnyEnemy && target != play.Player.Creature && !CanStillHit(play, target))
            return;
        await PowerCmd.Apply<T>(ctx, target, amount, play.Player.Creature, this);
    }

    /// <summary>给所有敌人施加能力。</summary>
    protected async Task ApplyAll<T>(PlayerChoiceContext ctx, CardPlay play, decimal amount)
        where T : PowerModel
    {
        var enemies = play.Player.Creature.CombatState?.HittableEnemies;
        if (enemies is null)
            return;

        foreach (var e in enemies.ToList())
            await Apply<T>(ctx, play, e, amount);
    }

    protected async Task Energy(PlayerChoiceContext ctx, CardPlay play, int amount)
    {
        var poppy = play.Player.Creature.GetPower<FusionBluePoppyPower>();
        await PlayerCmd.GainEnergy(poppy?.CardEnergy(play, amount) ?? amount, play.Player);
    }
}
