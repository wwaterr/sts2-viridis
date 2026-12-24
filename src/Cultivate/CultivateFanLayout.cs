using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace Viridis.Cultivate;

/// <summary>Only the upper fan uses these coordinates. The origin is the bottom centre of the hand.</summary>
internal readonly record struct CultivateFanLayout(Vector2 Offset, float Angle, float Scale)
{
    // Shared with the selection previews so a ready card keeps its slot.
    internal static float RestDrop { get; set; }

    // Pending order survives ripening. Extra-hand order is arrival order and can be different.
    // Never use a model ID here: two copies may have different costs, targets or upgrade levels.
    internal static CultivateFanLayout ForCard(IReadOnlyList<Planting> pending, CardModel? card,
        int index, int count, bool focused, CardModel? focus)
    {
        int slot = -1, hovered = -1;
        for (int i = 0; i < pending.Count; i++)
        {
            if (!pending[i].IsReady || pending[i].ReadyCard is not { } product)
                continue;
            if (ReferenceEquals(product, card)) slot = i;
            if (ReferenceEquals(product, focus)) hovered = i;
        }
        // Arrival/cancel may precede the visual snapshot by one frame.
        if (slot < 0)
            return At(index, count, focused);
        int distance = slot - hovered;
        float push = hovered < 0 || focused ? 0 : Math.Sign(distance) * Math.Max(0, 100 - 25 * Math.Abs(distance));
        return At(slot, pending.Count, focused, push);
    }

    internal static CultivateFanLayout At(int index, int count, bool focused = false, float push = 0)
    {
        // The native position and angle tables end at ten. Interpolate over the last
        // fan for excess crops, without passing the combined hand size to the game.
        int n = Math.Min(count, 10);
        float slot = count <= 10 ? index : index * 9f / (count - 1);
        int left = (int)slot;
        var pos = HandPosHelper.GetPosition(n, left);
        float angle = HandPosHelper.GetAngle(n, left);
        if (left < n - 1 && slot > left)
        {
            pos = pos.Lerp(HandPosHelper.GetPosition(n, left + 1), slot - left);
            angle = float.Lerp(angle, HandPosHelper.GetAngle(n, left + 1), slot - left);
        }
        float nativeScale = HandPosHelper.GetScale(n).X;
        float scale = ReadyExtraHand.RowScale(index, count, focused, nativeScale);
        // Give locks and timers space while keeping the upper fan inside the normal hand.
        // At high density shrink the previews, never the player's hand.
        if (count > 10 && !focused)
            scale *= Math.Max(0.60f, 10f / count);
        float x = pos.X * 0.96f + push * 0.76f;
        float y = ReadyExtraHand.RowY(0f, pos.Y, focused);
        // Follow the curve when the native hand shrinks, but keep the top
        // strip accessible if excess crops are scaled down even further.
        if (!focused)
        {
            y += Math.Max(0f, 0.8f - nativeScale) * 85f;
            y -= Math.Max(0f, 0.51f - scale) * 165f;
            y += RestDrop;
        }
        return new(new Vector2(x, y), focused ? 0 : angle * 0.7f, scale);
    }

    // Both rectangles use hand-local coordinates, with the origin at bottom centre.
    // Measure the undisturbed pose every time so the fan never chases its own offset.
    internal static float Clearance(Rect2 bar, int count)
    {
        float drop = 0;
        for (int i = 0; i < count; ++i)
        {
            var pose = At(i, count);
            float sine = Math.Abs(Mathf.Sin(Mathf.DegToRad(pose.Angle)));
            // Include the lock, the ready card's cost orb and the rotated corners.
            float halfWidth = (178 + sine * 240) * pose.Scale;
            if (pose.Offset.X + halfWidth < bar.Position.X || pose.Offset.X - halfWidth > bar.End.X)
                continue;
            float top = pose.Offset.Y - RestDrop - (240 + sine * 178) * pose.Scale;
            drop = Math.Max(drop, bar.End.Y + 10 - top);
        }
        // Keep a usable strip above the front hand even on a very low encounter.
        return Math.Min(MathF.Ceiling(drop), 50f);
    }

    // A natural tick happens at turn end. Zero remains locked until a real product
    // exists. During the enemy turn the next player start is still one turn away.
    internal static int TurnsUntilStart(int turnsLeft, bool afterTick)
        => Math.Max(1, turnsLeft + (afterTick ? 1 : 0));
}
