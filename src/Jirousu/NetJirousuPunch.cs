#pragma warning disable CS8600, CS8602, CS8604
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace Viridis.Jirousu;

public struct NetJirousuPunch : INetAction, IPacketSerializable
{
	internal int Turn;

	public void Serialize(PacketWriter writer)
	{
		writer.WriteInt(Turn, 16);
	}

	public void Deserialize(PacketReader reader)
	{
		Turn = reader.ReadInt(16);
	}

	public GameAction ToGameAction(Player player)
	{
		return new PunchAction(player, player.Creature.CombatState, Turn);
	}
}
