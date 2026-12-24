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
		int num = Math.Min(count, 10);
		float num2 = ((count <= 10) ? ((float)index) : ((float)index * 9f / (float)(count - 1)));
		int num3 = (int)num2;
		Vector2 vector = HandPosHelper.GetPosition(num, num3);
		float num4 = HandPosHelper.GetAngle(num, num3);
		if (num3 < num - 1 && num2 > (float)num3)
		{
			vector = vector.Lerp(HandPosHelper.GetPosition(num, num3 + 1), num2 - (float)num3);
			num4 = float.Lerp(num4, HandPosHelper.GetAngle(num, num3 + 1), num2 - (float)num3);
		}
		float x = HandPosHelper.GetScale(num).X;
		float num5 = ReadyExtraHand.RowScale(index, count, focused, x);
		if (count > 10 && !focused)
		{
			num5 *= Math.Max(0.6f, 10f / (float)count);
		}
		float x2 = vector.X * 0.96f + push * 0.76f;
		float num6 = ReadyExtraHand.RowY(0f, vector.Y, focused);
		if (!focused)
		{
			num6 += Math.Max(0f, 0.8f - x) * 135f;
		}
		num6 += LowerOffset;
		return new CultivateFanLayout(new Vector2(x2, num6), focused ? 0f : (num4 * 0.7f), num5);
	}

	internal static int TurnsUntilStart(int turnsLeft, bool afterTick)
	{
		return Math.Max(1, turnsLeft + (afterTick ? 1 : 0));
	}
}
