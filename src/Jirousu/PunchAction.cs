using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace Viridis.Jirousu;

// Single-player runs also record every input. The game discovers INetAction
// implementations in mods. Only the turn is recorded, never Godot references.
public struct NetJirousuPunch : INetAction
{
    internal int Turn;
    public void Serialize(PacketWriter writer) => writer.WriteInt(Turn, 16);
    public void Deserialize(PacketReader reader) => Turn = reader.ReadInt(16);
    public GameAction ToGameAction(Player player) => new PunchAction(player, player.Creature.CombatState, Turn);
}

internal sealed class PunchAction(Player player, ICombatState? state, int turn) : GameAction
{
    private readonly CombatId? _combat = CombatManager.Instance.CurrentCombatId;

    internal PunchAction(Player player, ICombatState state) : this(player, state, player.PlayerCombatState!.TurnNumber) { }

    public override ulong OwnerId => player.NetId;
    public override GameActionType ActionType => GameActionType.CombatPlayPhaseOnly;
    public override INetAction ToNetAction() => new NetJirousuPunch { Turn = turn };

    internal static bool CanStart(Player player, ICombatState state)
    {
        var run = RunManager.Instance;
        var combat = CombatManager.Instance;
        return run.NetService?.Type == NetGameType.Singleplayer && !run.IsCleaningUp &&
            player.Character is ViridisCharacter && player.PlayerCombatState != null &&
            player.Creature.IsAlive && ReferenceEquals(state, player.Creature.CombatState) &&
            !combat.IsOverOrEnding && !combat.IsPaused && !combat.PlayerActionsDisabled &&
            !combat.IsPlayerReadyToEndTurn(player) && state.CurrentSide == CombatSide.Player &&
            run.ActionQueueSynchronizer.CombatState == ActionSynchronizerCombatState.PlayPhase;
    }

    private bool StillHere() =>
        state != null && CombatManager.Instance.IsCurrentLiveCombat(_combat) &&
        RunManager.Instance.NetService?.Type is NetGameType.Singleplayer or NetGameType.Replay &&
        !RunManager.Instance.IsCleaningUp && player.Character is ViridisCharacter &&
        ReferenceEquals(player.Creature.CombatState, state) && state.Players.Count == 1 &&
        player.Creature.IsAlive && player.PlayerCombatState?.TurnNumber == turn && state.CurrentSide == CombatSide.Player;

    // Killing a leader alone can make the engine auto-kill its minions.
    // Resolve those first to avoid duplicate death hooks in a mixed group.
    internal static Creature[] Targets(ICombatState combat) =>
        combat.Enemies.Where(c => c.IsAlive && c.Side == CombatSide.Enemy)
            .OrderByDescending(c => c.IsSecondaryEnemy).ToArray();

    protected override async Task ExecuteAction()
    {
        if (!StillHere() || CombatManager.Instance.IsEnding) return;
        var targets = Targets(state!);
        if (targets.Length == 0) return;

        using var fx = PunchFx.Start(player, targets);
        if (fx != null) await fx.AdvanceTo(PunchFx.Impact);
        // The room may have been abandoned during wind-up. Do not hit its replacement.
        if (!StillHere()) return;
        targets = Targets(state!);
        if (targets.Length == 0) return;

        fx?.Hit(targets);
        Log.Info($"[Viridis] Jirousu punch, turn {turn}, targets {targets.Length}, HP {string.Join(",", targets.Select(c => c.CurrentHp))}");
        // Bypass the damage pipeline entirely. The action executor checks for
        // victory and rewards once, after this action (including recovery) ends.
        await CreatureCmd.Kill(targets, force: true);
        if (fx != null) await fx.AdvanceTo(PunchFx.End);
    }
}
