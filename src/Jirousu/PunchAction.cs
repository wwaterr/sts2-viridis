#pragma warning disable CS8600, CS8602, CS8604
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using Viridis.Characters;

namespace Viridis.Jirousu;

internal sealed class PunchAction(Player player, ICombatState? state, int turn) : GameAction
{
	private readonly CombatId? _combat = CombatManager.Instance.CurrentCombatId;

	public override ulong OwnerId => player.NetId;

	public override GameActionType ActionType => GameActionType.CombatPlayPhaseOnly;

	internal PunchAction(Player player, ICombatState state)
		: this(player, state, player.PlayerCombatState.TurnNumber)
	{
	}

	public override INetAction ToNetAction()
	{
		return new NetJirousuPunch
		{
			Turn = turn
		};
	}

	internal static bool CanStart(Player player, ICombatState state)
	{
		RunManager instance = RunManager.Instance;
		CombatManager instance2 = CombatManager.Instance;
		INetGameService netService = instance.NetService;
		if (netService != null && netService.Type == NetGameType.Singleplayer && !instance.IsCleaningUp && player.Character is FusionViridisCharacter && player.PlayerCombatState != null && player.Creature.IsAlive && state == player.Creature.CombatState && !instance2.IsOverOrEnding && !instance2.IsPaused && !instance2.PlayerActionsDisabled && !instance2.IsPlayerReadyToEndTurn(player) && state.CurrentSide == CombatSide.Player)
		{
			return instance.ActionQueueSynchronizer.CombatState == ActionSynchronizerCombatState.PlayPhase;
		}
		return false;
	}

	private bool StillHere()
	{
		bool flag = state != null && CombatManager.Instance.IsCurrentLiveCombat(_combat);
		if (flag)
		{
			bool flag2;
			switch (RunManager.Instance.NetService?.Type)
			{
			case NetGameType.Singleplayer:
			case NetGameType.Replay:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2;
		}
		if (flag && !RunManager.Instance.IsCleaningUp && player.Character is FusionViridisCharacter && player.Creature.CombatState == state && state.Players.Count == 1 && player.Creature.IsAlive && player.PlayerCombatState?.TurnNumber == turn)
		{
			return state.CurrentSide == CombatSide.Player;
		}
		return false;
	}

	internal static Creature[] Targets(ICombatState combat)
	{
		return (from c in combat.Enemies
			where c.IsAlive && c.Side == CombatSide.Enemy
			orderby c.IsSecondaryEnemy descending
			select c).ToArray();
	}

	protected override async Task ExecuteAction()
	{
		if (!StillHere() || CombatManager.Instance.IsEnding)
		{
			return;
		}
		Creature[] array = Targets(state);
		if (array.Length == 0)
		{
			return;
		}
		using PunchFx fx = PunchFx.Start(player, array);
		if (fx != null)
		{
			await fx.AdvanceTo(0.94f);
		}
		if (!StillHere())
		{
			return;
		}
		array = Targets(state);
		if (array.Length != 0)
		{
			fx?.Hit(array);
			Log.Info($"[Viridis] Jirousu punch, turn {turn}, targets {array.Length}, HP {string.Join(",", array.Select((Creature c) => c.CurrentHp))}");
			await CreatureCmd.Kill(array, force: true);
			if (fx != null)
			{
				await fx.AdvanceTo(1.34f);
			}
		}
	}
}
