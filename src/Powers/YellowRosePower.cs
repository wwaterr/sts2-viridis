using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Powers;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Powers;

/// <summary>黄刺玫：基础版每打出一张技能牌获得 1 点荆棘；升级版每打出一张任意牌获得 1 点荆棘。</summary>
public sealed class FusionYellowRosePower : ModPowerTemplate
{
    public int SkillStacks { get; set; }
    public int AnyCardStacks { get; set; }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    public override LocString Title => new("powers", "VIRIDIS_POWER_FUSION_YELLOW_ROSE_POWER.title");

    public override LocString Description
    {
        get
        {
            int skill = SkillStacks;
            int any = AnyCardStacks;
            if (skill == 0 && any == 0)
                skill = Amount;

            string key = skill > 0 && any > 0
                ? "VIRIDIS_POWER_FUSION_YELLOW_ROSE_POWER.bothDescription"
                : any > 0
                    ? "VIRIDIS_POWER_FUSION_YELLOW_ROSE_POWER.upgradedDescription"
                    : "VIRIDIS_POWER_FUSION_YELLOW_ROSE_POWER.description";
            var desc = new LocString("powers", key);
            desc.Add("SkillAmount", skill);
            desc.Add("AnyAmount", any);
            desc.Add("Amount", skill > 0 ? skill : any);
            return desc;
        }
    }

    public override PowerAssetProfile AssetProfile =>
        new("res://Viridis/images/powers/yellow_rose.ctex", "res://Viridis/images/powers/yellow_rose.ctex");

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Player != Owner.Player)
            return;

        int any = AnyCardStacks;
        int skill = SkillStacks;
        if (any == 0 && skill == 0)
            skill = Amount;

        int gain = any + (cardPlay.Card.Type == CardType.Skill ? skill : 0);
        if (gain > 0)
            await PowerCmd.Apply<ThornsPower>(choiceContext, Owner, gain, Owner, cardPlay.Card);
    }
}
