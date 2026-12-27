#pragma warning disable CS8600, CS8602, CS8604
using System;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;
using Viridis.Characters;
using Viridis.Config;
using Viridis.Cultivate;

namespace Viridis.Jirousu;

internal static class PunchButton
{
	private static Button? _button;

	internal static void Attach(NCombatUi ui, CombatState state, Player player)
	{
		Reset();
		if (!(player.Character is FusionViridisCharacter) || state.Players.Count != 1)
		{
			return;
		}
		INetGameService netService = RunManager.Instance.NetService;
		if (netService == null || netService.Type != NetGameType.Singleplayer)
		{
			return;
		}
		Button button;
		try
		{
			button = CreateBadge();
			_button = button;
			button.TooltipText = new LocString("card_keywords", "VIRIDIS_JIROUSU_PUNCH.tooltip").GetFormattedText();
			button.Pressed += () =>
			{
				if (Ready())
				{
					button.Disabled = true;
					RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new PunchAction(player, state));
				}
			};
			Godot.Timer timer = new Godot.Timer
			{
				WaitTime = 0.1,
				Autostart = true
			};
			timer.Timeout += Refresh;
			button.AddChild(timer, forceReadableName: false, Node.InternalMode.Disabled);
			ui.AddChild(button, forceReadableName: false, Node.InternalMode.Disabled);
			Refresh();
		}
		catch (Exception value)
		{
			Reset();
			Log.Error($"[Viridis] Jirousu button unavailable: {value}");
		}
		bool Ready()
		{
			RunManager instance = RunManager.Instance;
			if (_button == button && ViridisSettings.Preferences.JirousuEnabled && ui.IsVisibleInTree() && PunchAction.CanStart(player, state) && !instance.ActionExecutor.IsPaused && !instance.ActionExecutor.IsRunning && instance.ActionQueueSet.IsEmpty)
			{
				NPlayerHand hand = ui.Hand;
				if (hand != null && hand.CurrentMode == NPlayerHand.Mode.Play && !hand.InCardPlay && !ReadyHandUI.InCardPlay && !NTargetManager.Instance.IsInSelection)
				{
					NOverlayStack instance2 = NOverlayStack.Instance;
					if ((instance2 == null || instance2.ScreenCount <= 0) && NModalContainer.Instance?.OpenModal == null)
					{
						return LeafCompanion.For(player) != null;
					}
				}
			}
			return false;
		}
		void Refresh()
		{
			button.Visible = ViridisSettings.Preferences.JirousuEnabled;
			button.Disabled = !button.Visible || !Ready();
			button.MouseFilter = (Control.MouseFilterEnum)(button.Disabled ? 2 : 0);
			button.Modulate = (button.Disabled ? new Color("afa99991") : Colors.White);
		}
	}

	internal static Button CreateBadge()
	{
		Button button = new Button
		{
			Name = "ViridisJirousu",
			Visible = false,
			FocusMode = Control.FocusModeEnum.None,
			AnchorTop = 0.58f,
			AnchorBottom = 0.58f,
			OffsetLeft = 6f,
			OffsetRight = 56f,
			OffsetTop = 69f,
			OffsetBottom = 119f,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand,
			Disabled = true,
			ZIndex = 12
		};
		Rim("normal", "d1a75c", "2d3828");
		Rim("hover", "fff1a8", "697932");
		Rim("pressed", "ffd262", "8c502c");
		Rim("disabled", "968768", "2b3023");
		button.AddChild(new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			Texture = new AtlasTexture
			{
				Atlas = PunchFx.Sheet(),
				Region = new Rect2(223f, 4f, 198f, 174f),
				FilterClip = true
			},
			Position = new Vector2(3f, 4f),
			Size = new Vector2(44f, 39f),
			TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
			MouseFilter = Control.MouseFilterEnum.Ignore
		}, forceReadableName: false, Node.InternalMode.Disabled);
		return button;
		void Rim(string state, string gold, string fill)
		{
			StyleBoxFlat styleBoxFlat = new StyleBoxFlat
			{
				BgColor = new Color(fill),
				BorderColor = new Color(gold),
				ShadowColor = new Color("180d09a6"),
				ShadowSize = 3,
				ShadowOffset = new Vector2(0f, 2f),
				CornerDetail = 12
			};
			styleBoxFlat.SetCornerRadiusAll(25);
			styleBoxFlat.SetBorderWidthAll(2);
			styleBoxFlat.SetContentMarginAll(0f);
			button.AddThemeStyleboxOverride(state, styleBoxFlat);
		}
	}

	internal static void Reset()
	{
		if (GodotObject.IsInstanceValid(_button))
		{
			_button.Hide();
			_button.QueueFree();
		}
		_button = null;
	}
}
