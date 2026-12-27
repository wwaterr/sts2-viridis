#pragma warning disable CS8600, CS8602, CS8604
using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace Viridis.Cultivate;

internal readonly record struct CultivateFanLayout(Vector2 Offset, float Angle, float Scale)
{
    // Lower the cultivation fan so fewer of its cards peek above the normal hand.
    private const float LowerOffset = 48f;

    // Raise a crowded fan gradually, without changing the one-to-four card layout.
    internal static float CrowdLift(int count) => Math.Clamp(count - 4, 0, 6) * 4f;

    // Clearance already moved the resting row down. Interpolate from there to
    // one endpoint, even if the pending list is rebuilt during the enemy turn.
    internal static float RecedeShift(float progress, float clearance, float distance)
        => Math.Clamp(progress, 0f, 1f) * Math.Max(0f, distance - clearance);

    // Only the resting fan moves when an enemy health bar crosses its top edge.
    internal static float RestDrop { get; set; }

	internal static CultivateFanLayout ForCard(IReadOnlyList<Planting> pending, CardModel? card, int index, int count, bool focused, CardModel? focus)
	{
		int num = -1;
		int num2 = -1;
		for (int i = 0; i < pending.Count; i++)
		{
			if (!pending[i].IsReady)
			{
				continue;
			}
			CardModel readyCard = pending[i].ReadyCard;
			if (readyCard != null)
			{
				if (readyCard == card)
				{
					num = i;
				}
				if (readyCard == focus)
				{
					num2 = i;
				}
			}
		}
		if (num < 0)
		{
			return At(index, count, focused);
		}
		int value = num - num2;
		float push = ((!((num2 < 0) | focused)) ? (Math.Sign(value) * Math.Max(0, 100 - 25 * Math.Abs(value))) : 0);
		return At(num, pending.Count, focused, push);
	}

    internal static CultivateFanLayout At(int index, int count, bool focused = false, float push = 0f)
    {
        // Above ten cards, interpolate the native ten-card fan instead of flattening it.
        int size = Math.Min(count, 10);
        float slot = count <= 10 ? index : index * 9f / (count - 1);
        int left = (int)slot;
        var point = HandPosHelper.GetPosition(size, left);
        float angle = HandPosHelper.GetAngle(size, left);
        if (left + 1 < size && slot > left)
        {
            point = point.Lerp(HandPosHelper.GetPosition(size, left + 1), slot - left);
            angle = float.Lerp(angle, HandPosHelper.GetAngle(size, left + 1), slot - left);
        }
        float normal = HandPosHelper.GetScale(size).X;
        float scale = ReadyExtraHand.RowScale(index, count, focused, normal);
        if (count > 10 && (!focused || ReadyExtraHand.IsCrowdedEdge(index, count)))
            scale *= Math.Max(0.6f, 10f / count);

        float x = point.X * 0.96f + push * 0.76f;
        float y = ReadyExtraHand.RowY(0f, point.Y, focused) + LowerOffset;
        if (!focused)
        {
            // Share the extra curvature between raising the centre and lowering the edges.
            float arc = HandPosHelper.GetPosition(size, 0).Y + 50f;
            y += Math.Max(0f, 0.8f - normal) * 135f + RestDrop - arc * 0.35f - CrowdLift(count);
        }
        return new CultivateFanLayout(new Vector2(x, y), focused ? 0f : angle * 0.85f, scale);
    }

    // Use the expanded pose, never the animated one. Otherwise a successful
    // avoidance would remove its own trigger and immediately reverse direction.
    internal static bool IntersectsRow(Rect2 rect, int count)
    {
        var centre = rect.GetCenter();
        var half = rect.Size * 0.5f;
        for (int i = 0; i < count; i++)
        {
            var pose = At(i, count);
            float radians = Mathf.DegToRad(pose.Angle);
            float cos = MathF.Cos(radians), sin = MathF.Sin(radians);
            // Include the timer above a growing card and the trim of a ready card.
            var delta = centre - pose.Offset - new Vector2(sin, -cos) * (12f * pose.Scale);
            if (TouchesCard(delta.X, delta.Y, half.X, half.Y, cos, sin, pose.Scale)) return true;
        }
        return false;
    }

    // Project both rectangles onto the screen axes and the tilted card axes.
    internal static bool TouchesCard(float x, float y, float halfX, float halfY, float cos, float sin, float scale)
    {
        float w = 150f * scale, h = 224f * scale;
        float c = Math.Abs(cos), s = Math.Abs(sin);
        return Math.Abs(x) < halfX + w * c + h * s && Math.Abs(y) < halfY + w * s + h * c
            && Math.Abs(x * cos + y * sin) < w + halfX * c + halfY * s
            && Math.Abs(y * cos - x * sin) < h + halfY * c + halfX * s;
    }

    // Measure the unshifted fan to avoid oscillating when the bar is stationary.
    internal static float Clearance(Rect2 bar, int count)
    {
        float drop = 0;
        for (int i = 0; i < count; i++)
        {
            var pose = At(i, count);
            float sine = Math.Abs(Mathf.Sin(Mathf.DegToRad(pose.Angle)));
            float halfWidth = (178 + sine * 240) * pose.Scale;
            if (pose.Offset.X + halfWidth < bar.Position.X || pose.Offset.X - halfWidth > bar.End.X)
                continue;
            float top = pose.Offset.Y - RestDrop - (240 + sine * 178) * pose.Scale;
            drop = Math.Max(drop, bar.End.Y + 10 - top);
        }
        // Leave the centre of the row at least 115px above the bottom edge.
        float maxDrop = -ReadyExtraHand.RowY(0, -50, false) - LowerOffset - 115f;
        return Math.Clamp(MathF.Ceiling(drop), 0, maxDrop);
    }

	internal static int TurnsUntilStart(int turnsLeft, bool afterTick)
	{
		return Math.Max(1, turnsLeft + (afterTick ? 1 : 0));
	}
}
