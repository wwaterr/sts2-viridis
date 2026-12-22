using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using Viridis.Cultivate;

namespace Viridis.Relics;

public abstract class GardeningRelic : RelicModel
{
    protected abstract bool EveryTurn { get; }

    // A later gold reward must not wrap a balance filled by Coin Stream.
    public override decimal ModifyGoldGained(Player player, decimal amount)
        => player == Owner ? Viridis.Powers.FusionCoinStreamPower.GoldWithinRange(player, amount) : amount;

    protected override IEnumerable<IHoverTip> ExtraHoverTips => [CultivateTips.Cultivate, CultivateTips.Harvest];

    public override RelicRarity Rarity => RelicRarity.Starter;

    private object? _lastCombat;
    private int _lastTurn;
    private object? _earlyDrawCombat;

    // Bellows upgrades the whole hand in AfterPlayerTurnStart on turn one.
    // Preserve the original late draw when Bellows is absent or inactive.
    public override async Task AfterPlayerTurnStartEarly(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner || player.PlayerCombatState is not { TurnNumber: 1 } ||
            player.Creature.CombatState is not { } combat || player.GetRelic<Bellows>() == null ||
            ReferenceEquals(_earlyDrawCombat, combat) || ReferenceEquals(_lastCombat, combat))
            return;

        _earlyDrawCombat = combat;
        try
        {
            await CardPileCmd.Draw(ctx, 1m, player);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] Early gardening draw failed: {e}");
        }
    }

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext ctx, Player player)
    {
        if (player != Owner || player.PlayerCombatState is not { } state ||
            player.Creature.CombatState is not { } combat)
            return;

        bool alreadyDrew = state.TurnNumber == 1 && ReferenceEquals(_earlyDrawCombat, combat);
        _earlyDrawCombat = null;
        if ((!EveryTurn && state.TurnNumber > 1) ||
            (ReferenceEquals(_lastCombat, combat) && _lastTurn == state.TurnNumber))
            return;

        _lastCombat = combat;
        _lastTurn = state.TurnNumber;
        try
        {
            if (!alreadyDrew)
                await CardPileCmd.Draw(ctx, 1m, player);
            await CultivateSystem.CultivateFromHand(ctx, player, this);
        }
        catch (Exception e)
        {
            Log.Error($"[Cultivate] Gardening turn failed: {e}");
        }
    }
}
