using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Viridis.Config;

namespace Viridis.Cultivate;

internal static partial class CultivateFanUI
{
    // Playing a card takes precedence over any creature focus left by the cursor.
    private static bool ShouldAvoid(Viewport? viewport, ViridisConfigData prefs)
    {
        if (ReadyHandUI.InCardPlay)
            return !prefs.CultivatePlayOverlapOnly || CoversPlayTarget(ReadyHandUI.HeldCard);
        if (NPlayerHand.Instance is { InCardPlay: true } hand)
            return !prefs.CultivatePlayOverlapOnly || CoversPlayTarget(HeldCard(hand));

        return HoveredCreature(viewport) is { } hovered
            && (!prefs.CultivateOverlapOnly || CoversTarget(hovered));
    }

    private static CardModel? HeldCard(NPlayerHand hand)
    {
        // NPlayerHand parents the play node directly when the card is pressed.
        for (int i = hand.GetChildCount() - 1; i >= 0; i--)
            if (hand.GetChild(i) is NCardPlay play && !play.IsQueuedForDeletion()
                && GodotObject.IsInstanceValid(play.Holder))
                return play.Holder.CardModel;
        return null;
    }

    // Test possible targets on press, before the cursor reaches any of them.
    private static bool CoversPlayTarget(CardModel? card)
    {
        if (card == null || NCombatRoom.Instance is not { } room) return false;
        foreach (var node in room.CreatureNodes)
        {
            if (!GodotObject.IsInstanceValid(node) || !node.IsInsideTree() || !node.IsVisibleInTree()
                || node.Entity is not { IsAlive: true } entity) continue;
            bool candidate = card.TargetType switch
            {
                TargetType.AnyEnemy or TargetType.AllEnemies or TargetType.RandomEnemy => entity.IsEnemy,
                TargetType.Self => ReferenceEquals(entity, card.Owner.Creature),
                TargetType.AnyAlly => entity.IsPlayer && !ReferenceEquals(entity, card.Owner.Creature),
                TargetType.AnyPlayer or TargetType.AllAllies => entity.IsPlayer,
                TargetType.Osty => ReferenceEquals(entity, card.Owner.Osty),
                _ => false
            };
            if (candidate && CoversTarget(node) && (!entity.IsEnemy || entity.IsHittable))
                return true;
        }
        return false;
    }

    private static NCreature? HoveredCreature(Viewport? viewport)
    {
        for (Node? node = viewport?.GuiGetHoveredControl(); node != null; node = node.GetParent())
            if (node is NCreature { IsInteractable: true } hovered)
                return hovered;

        if (NCombatRoom.Instance is { } room)
            foreach (var creature in room.CreatureNodes)
                if (GodotObject.IsInstanceValid(creature) && creature.IsInsideTree() && creature.IsFocused)
                    return creature;
        return null;
    }

    private static Control? HealthBar(NCreature creature)
    {
        var display = creature.GetNodeOrNull<Control>("%HealthBar");
        return display?.GetNodeOrNull<NHealthBar>("%HealthBar")?.HpBarContainer
            ?? display?.GetNodeOrNull<Control>("%HpBarHitbox");
    }

    private static bool CoversTarget(NCreature creature)
    {
        if (_ui is not { } ui || !GodotObject.IsInstanceValid(ui) || !ui.IsInsideTree()) return false;
        var toUi = ui.GetGlobalTransformWithCanvas().AffineInverse();
        var size = ui.GetViewportRect().Size;
        var origin = new Vector2(size.X / 2, size.Y);
        bool Covered(Control? part, float below = 0f)
        {
            if (part == null || !GodotObject.IsInstanceValid(part) || !part.IsVisibleInTree()
                || part.Size.X <= 0 || part.Size.Y <= 0) return false;
            var rect = toUi * part.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, part.Size);
            rect.Position -= origin;
            rect.Size += Vector2.Down * below;
            return CultivateFanLayout.IntersectsRow(rect, _slots.Length);
        }
        if (Covered(creature.Hitbox) || Covered(HealthBar(creature), 32f)) return true;

        // A long status row can wrap or extend beyond the sides of the health bar.
        var powers = creature.GetNodeOrNull<Control>("%HealthBar")?.GetNodeOrNull<Control>("%PowerContainer");
        if (powers != null && powers.IsVisibleInTree())
            for (int i = 0; i < powers.GetChildCount(); i++)
                if (powers.GetChild(i) is NPower icon && Covered(icon)) return true;
        return false;
    }
}
