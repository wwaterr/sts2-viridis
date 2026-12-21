using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;

namespace ViridisCombat;

/// <summary>
/// 编译进三份内容程序集。每位玩家每场战斗只使用一个同接计数器和一套本地面板。
/// 依据角色与牌组作决定，不依赖客户端选人界面的最后一次选择。
/// </summary>
internal static class CombatVariant
{
    private const string Main = "ViridisMain";
    private const string Alternate = "ViridisB";
    private const string Fusion = "ViridisC";
    private static readonly Assembly ThisAssembly = typeof(CombatVariant).Assembly;
    private static readonly string? ThisName = ThisAssembly.GetName().Name;
    private static readonly ConditionalWeakTable<PlayerCombatState, string> Owners = new();

    internal static bool OwnsModel(AbstractModel model) => model.GetType().Assembly == ThisAssembly;

    internal static bool IsAlternate(AbstractModel model)
        => model.GetType().Assembly.GetName().Name is Alternate or Fusion;

    internal static bool Owns(Player player)
    {
        if (player.PlayerCombatState is not { } state)
            return false;
        if (!Owners.TryGetValue(state, out var owner))
        {
            owner = Resolve(player);
            Owners.Add(state, owner);
        }
        return owner == ThisName;
    }

    private static string Resolve(Player player)
    {
        // 角色优先。其他角色通过变牌、遗物等获得小松绿内容时，按初始牌组选择。
        var models = player.Deck.Cards.Cast<AbstractModel>()
            .Concat(player.Relics)
            .Concat(player.Potions)
            .Prepend(player.Character);
        foreach (var model in models)
        {
            var name = model.GetType().Assembly.GetName().Name;
            if (name is Main or Alternate or Fusion)
                return name;
        }

        // 无相关牌的队友仍可能在战斗中通过 B 版「绿友会」获得收获牌。
        return player.Creature.CombatState?.Players.Any(p => IsAlternate(p.Character)) == true
            ? Alternate
            : Main;
    }
}
