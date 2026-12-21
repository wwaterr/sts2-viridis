using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.CardPools;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Cards;

// These non-playable previews are only used by the synchronized choose-a-card screen.
public abstract class ViewerOption : ModCardTemplate
{
    protected ViewerOption() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self, false) { }
    public override bool CanBeGeneratedInCombat => false;
    public override bool CanBeGeneratedByModifiers => false;
    public override CardAssetProfile AssetProfile => new(PortraitPath: CultivateCard.PortraitFor(GetType()));
    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) => Task.CompletedTask;
    protected override void OnUpgrade() { }
}

[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionViewerBlockOption")]
public sealed class ViewerBlockOption : ViewerOption { }

[RegisterCard(typeof(TokenCardPool), StableEntryStem = "FusionViewerVigorOption")]
public sealed class ViewerVigorOption : ViewerOption { }
