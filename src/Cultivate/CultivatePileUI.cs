#pragma warning disable CS8600, CS8602, CS8604
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Viridis.Cards;
using Viridis.Characters;

namespace Viridis.Cultivate;

public static class CultivatePileUI
{
	private sealed class GradientBorder : Control
	{
		public override void _Draw()
		{
			float x = Size.X;
			float y = Size.Y;
			Vector2[] corners = new Vector2[5]
			{
				new Vector2(0f, 0f),
				new Vector2(x, 0f),
				new Vector2(x, y),
				new Vector2(0f, y),
				new Vector2(0f, 0f)
			};
			for (int i = 0; i < 64; i++)
			{
				float num = (float)i / 64f;
				float t = (float)(i + 1) / 64f;
				Vector2 vector = PointOnPerimeter(corners, num);
				Vector2 to = PointOnPerimeter(corners, t);
				Color color = Color.FromHsv(num, 0.78f, 1f);
				DrawLine(vector, to, color, 2.5f, antialiased: true);
			}
		}

		private static Vector2 PointOnPerimeter(Vector2[] corners, float t)
		{
			float num = t * 4f;
			int num2 = Math.Min(3, (int)num);
			float weight = num - (float)num2;
			return corners[num2].Lerp(corners[num2 + 1], weight);
		}
	}

	private const string UiArtRoot = "res://Viridis/images/ui";

	private const string PlaceholderCardArt = "res://Viridis/images/ui/cultivate_fallback.ctex";

	private const float DrawerHeight = 168f;

	private const float TabWidth = 62f;

	private const float TabHeight = 108f;

	private const float TabY = 30f;

	private const float ShelfLeftX = 58f;

	private const float SlotWidth = 104f;

	private const float SlotHeight = 148f;

	private const float SlotGap = 10f;

	private const float ShelfPadLeft = 32f;

	private const float ShelfPadRight = 14f;

	private const float EmptyShelfWidth = 220f;

	private const float MaxShelfWidth = 516f;

	private static readonly Color InkColor = new Color("2f170d");

	private static readonly Color SpruceDark = new Color(0.067f, 0.18f, 0.169f, 0.94f);

	private static readonly Color ShelfBg = new Color(0.063f, 0.149f, 0.141f, 0.86f);

	private static readonly Color Parchment = new Color("edd6ae");

	private static readonly Color ParchmentDim = new Color("caa978");

	private static readonly Color GoldLight = new Color("f4d47a");

	private static readonly Color TerraDark = new Color("86341a");

	private static Texture2D? _pileIcon;

	private static Texture2D? _tabBg;

	private static Texture2D? _arrowRight;

	private static Texture2D? _arrowLeft;

	private static Texture2D? _timerIcon;

	private static Texture2D? _potBack;

	private static Texture2D? _potFront;

	private static Texture2D? _potPermBack;

	private static Texture2D? _potPermFront;

	private static Texture2D? _placeholderPortrait;

	private static Control? _root;

	private static Button? _tabButton;

	private static Label? _countLabel;

	private static Button? _chevronButton;

	private static TextureRect? _chevronIcon;

	private static Control? _drawerClip;

	private static Panel? _shelfPanel;

	private static ColorRect? _shelfLedge;

	private static ScrollContainer? _scroll;

	private static HBoxContainer? _potRow;

	private static Label? _emptyLabel;

	private static Tween? _drawerTween;

	private static Player? _player;

	private static bool _expanded;

	private static float _targetShelfWidth = 220f;

	public static void Attach(NCombatUi combatUi, Player player)
	{
		try
		{
			_player = player;
			if (_root != null && GodotObject.IsInstanceValid(_root))
			{
				ReadyHandUI.Attach(combatUi, player);
				Refresh(player);
			}
			else
			{
				BuildUi(combatUi);
				ReadyHandUI.Attach(combatUi, player);
				Refresh(player);
			}
		}
		catch (Exception value)
		{
			Log.Error($"[Cultivate] CultivatePileUI.Attach failed: {value}");
		}
	}

	private static void EnsureAttached()
	{
		try
		{
			if (_root != null && GodotObject.IsInstanceValid(_root))
			{
				return;
			}
			SceneTree sceneTree = NPlayerHand.Instance?.GetTree();
			if (sceneTree == null)
			{
				return;
			}
			NCombatUi nCombatUi = FindCombatUi(sceneTree);
			if (nCombatUi != null)
			{
				BuildUi(nCombatUi);
				if (_player != null)
				{
					ReadyHandUI.Attach(nCombatUi, _player);
				}
			}
		}
		catch (Exception value)
		{
			Log.Error($"[Cultivate] CultivatePileUI.EnsureAttached failed: {value}");
		}
	}

	private static void BuildUi(NCombatUi combatUi)
	{
		EnsureTextures();
		_expanded = false;
		Control control = new Control
		{
			Name = "ViridisCultivateDrawer",
			AnchorLeft = 0f,
			AnchorRight = 0f,
			AnchorTop = 0.58f,
			AnchorBottom = 0.58f,
			OffsetLeft = 0f,
			OffsetTop = -84f,
			OffsetRight = 606f,
			OffsetBottom = 84f,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ZIndex = 12
		};
		Control control2 = new Control
		{
			Name = "DrawerClip",
			Position = new Vector2(58f, 0f),
			Size = new Vector2(0f, 168f),
			ClipContents = true,
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Scale = new Vector2(1.5f, 1.5f),
			PivotOffset = new Vector2(0f, 84f)
		};
		control.AddChild(control2, forceReadableName: false, Node.InternalMode.Disabled);
		StyleBoxFlat stylebox = new StyleBoxFlat
		{
			BgColor = ShelfBg,
			BorderColor = ParchmentDim,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderWidthLeft = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ShadowColor = new Color(0f, 0f, 0f, 0.45f),
			ShadowSize = 6
		};
		Panel panel = new Panel
		{
			Name = "ShelfPanel",
			Position = Vector2.Zero,
			Size = new Vector2(220f, 168f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		panel.AddThemeStyleboxOverride("panel", stylebox);
		control2.AddChild(panel, forceReadableName: false, Node.InternalMode.Disabled);
		ColorRect colorRect = new ColorRect
		{
			Name = "ShelfLedge",
			Position = new Vector2(6f, 152f),
			Size = new Vector2(206f, 10f),
			Color = new Color(TerraDark.R, TerraDark.G, TerraDark.B, 0.85f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		panel.AddChild(colorRect, forceReadableName: false, Node.InternalMode.Disabled);
		ScrollContainer scrollContainer = new ScrollContainer
		{
			Name = "PotScroll",
			Position = new Vector2(32f, 8f),
			Size = new Vector2(174f, 152f),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
			VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
			MouseFilter = Control.MouseFilterEnum.Pass
		};
		panel.AddChild(scrollContainer, forceReadableName: false, Node.InternalMode.Disabled);
		HBoxContainer hBoxContainer = new HBoxContainer
		{
			Name = "PotRow",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		hBoxContainer.AddThemeConstantOverride("separation", 10);
		scrollContainer.AddChild(hBoxContainer, forceReadableName: false, Node.InternalMode.Disabled);
		Label label = new Label
		{
			Name = "EmptyLabel",
			Text = new LocString("card_keywords", "VIRIDIS_CULTIVATE_FUSION_PILE.empty").GetFormattedText(),
			Position = new Vector2(32f, 0f),
			Size = new Vector2(174f, 154f),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Visible = true
		};
		label.AddThemeFontSizeOverride("font_size", 15);
		label.AddThemeColorOverride("font_color", Parchment);
		label.AddThemeColorOverride("font_outline_color", InkColor);
		label.AddThemeConstantOverride("outline_size", 2);
		panel.AddChild(label, forceReadableName: false, Node.InternalMode.Disabled);
		Button tabButton = CreateInvisibleButton("TabButton", new Vector2(0f, 30f), new Vector2(62f, 108f));
		tabButton.ZIndex = 2;
		control.AddChild(tabButton, forceReadableName: false, Node.InternalMode.Disabled);
		TextureRect node = CreateTextureRect("TabBg", _tabBg, Vector2.Zero, new Vector2(62f, 108f), TextureRect.StretchModeEnum.Scale);
		tabButton.AddChild(node, forceReadableName: false, Node.InternalMode.Disabled);
		TextureRect node2 = CreateTextureRect("PileIcon", _pileIcon, new Vector2(8f, 14f), new Vector2(40f, 40f), TextureRect.StretchModeEnum.KeepAspectCentered);
		tabButton.AddChild(node2, forceReadableName: false, Node.InternalMode.Disabled);
		StyleBoxFlat stylebox2 = new StyleBoxFlat
		{
			BgColor = SpruceDark,
			BorderColor = GoldLight,
			BorderWidthLeft = 1,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 6,
			CornerRadiusTopRight = 6,
			CornerRadiusBottomLeft = 6,
			CornerRadiusBottomRight = 6,
			ContentMarginLeft = 5f,
			ContentMarginRight = 5f,
			ContentMarginTop = 0f,
			ContentMarginBottom = 0f
		};
		PanelContainer panelContainer = new PanelContainer
		{
			Name = "CountBadge",
			Position = new Vector2(13f, 62f),
			CustomMinimumSize = new Vector2(30f, 22f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		panelContainer.AddThemeStyleboxOverride("panel", stylebox2);
		Label label2 = new Label
		{
			Text = "0",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		label2.AddThemeFontSizeOverride("font_size", 14);
		label2.AddThemeColorOverride("font_color", Parchment);
		label2.AddThemeColorOverride("font_outline_color", InkColor);
		label2.AddThemeConstantOverride("outline_size", 2);
		panelContainer.AddChild(label2, forceReadableName: false, Node.InternalMode.Disabled);
		tabButton.AddChild(panelContainer, forceReadableName: false, Node.InternalMode.Disabled);
		Button button = CreateInvisibleButton("ChevronButton", new Vector2(60f, 66f), new Vector2(28f, 36f));
		button.ZIndex = 3;
		control.AddChild(button, forceReadableName: false, Node.InternalMode.Disabled);
		TextureRect textureRect = CreateTextureRect("ChevronIcon", _arrowRight, new Vector2(3f, 7f), new Vector2(22f, 22f), TextureRect.StretchModeEnum.KeepAspectCentered);
		button.AddChild(textureRect, forceReadableName: false, Node.InternalMode.Disabled);
		tabButton.Pressed += ToggleDrawer;
		button.Pressed += ToggleDrawer;
		tabButton.MouseEntered += () =>
		{
			ShowTabTips(tabButton);
		};
		tabButton.MouseExited += () =>
		{
			NHoverTipSet.Remove(tabButton);
		};
		combatUi.AddChild(control, forceReadableName: false, Node.InternalMode.Disabled);
		_root = control;
		_tabButton = tabButton;
		_countLabel = label2;
		_chevronButton = button;
		_chevronIcon = textureRect;
		_drawerClip = control2;
		_shelfPanel = panel;
		_shelfLedge = colorRect;
		_scroll = scrollContainer;
		_potRow = hBoxContainer;
		_emptyLabel = label;
	}

	public static void Refresh(Player? player)
	{
		if (_player == null || (player != null && player != _player))
		{
			return;
		}
		try
		{
			EnsureAttached();
			if (_root == null || !GodotObject.IsInstanceValid(_root))
			{
				return;
			}
			Player player2 = player ?? _player;
			List<Planting> list = player2?.Creature?.GetPower<FusionCultivateFieldPower>()?.Pending ?? new List<Planting>();
			bool flag = player2?.Character is FusionViridisCharacter || list.Count > 0;
			_root.Visible = flag;
			if (flag)
			{
				if (_countLabel != null && GodotObject.IsInstanceValid(_countLabel))
				{
					_countLabel.Text = list.Count.ToString();
				}
				List<Planting> list2 = list.Where((Planting p) => !p.IsReady).ToList();
				bool hasReadyCards = list.Any((Planting p) => p.IsReady && p.ReadyCard != null);
				ReadyHandUI.Refresh(player2);
				RebuildPots(player2, list2, hasReadyCards);
				UpdateShelfWidth(list2.Count, _expanded);
			}
		}
		catch (Exception value)
		{
			Log.Error($"[Cultivate] CultivatePileUI.Refresh failed: {value}");
		}
	}

	public static void MarkPendingPlay(Planting planting)
	{
		ReadyHandUI.MarkPendingPlay(planting);
	}

	public static void ReleasePendingPlay(Planting planting)
	{
		ReadyHandUI.ReleasePendingPlay(planting);
	}

	public static void CancelActivePlay()
	{
		ReadyHandUI.CancelActivePlay();
	}

	private static void RebuildPots(Player? player, List<Planting> pending, bool hasReadyCards = false)
	{
		if (_potRow == null || !GodotObject.IsInstanceValid(_potRow))
		{
			return;
		}
		foreach (Node child in _potRow.GetChildren())
		{
			if (child is Control owner)
			{
				NHoverTipSet.Remove(owner);
			}
			child.QueueFree();
		}
		if (_emptyLabel != null && GodotObject.IsInstanceValid(_emptyLabel))
		{
			_emptyLabel.Visible = pending.Count == 0;
			_emptyLabel.Text = new LocString("card_keywords", hasReadyCards ? "VIRIDIS_CULTIVATE_FUSION_PILE.all_ready" : "VIRIDIS_CULTIVATE_FUSION_PILE.empty").GetFormattedText();
		}
		if (_scroll != null && GodotObject.IsInstanceValid(_scroll))
		{
			_scroll.Visible = pending.Count > 0;
		}
		foreach (Planting item in pending)
		{
			_potRow.AddChild(BuildPotSlot(player, item), forceReadableName: false, Node.InternalMode.Disabled);
		}
	}

	private static Control BuildPotSlot(Player? player, Planting p)
	{
		Control slot = new Control
		{
			Name = "PotSlot",
			CustomMinimumSize = new Vector2(104f, 148f),
			Size = new Vector2(104f, 148f),
			MouseFilter = Control.MouseFilterEnum.Stop,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		StyleBoxFlat stylebox = new StyleBoxFlat
		{
			BgColor = SpruceDark,
			BorderColor = (p.Permanent ? GoldLight : Parchment),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomLeft = 10,
			CornerRadiusBottomRight = 10
		};
		Panel panel = new Panel
		{
			Position = new Vector2(25f, 0f),
			Size = new Vector2(54f, 24f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		panel.AddThemeStyleboxOverride("panel", stylebox);
		slot.AddChild(panel, forceReadableName: false, Node.InternalMode.Disabled);
		if (p.Permanent)
		{
			Label label = new Label
			{
				Text = "∞",
				Position = Vector2.Zero,
				Size = new Vector2(54f, 24f),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			label.AddThemeFontSizeOverride("font_size", 16);
			label.AddThemeColorOverride("font_color", GoldLight);
			label.AddThemeColorOverride("font_outline_color", InkColor);
			label.AddThemeConstantOverride("outline_size", 2);
			panel.AddChild(label, forceReadableName: false, Node.InternalMode.Disabled);
		}
		else
		{
			TextureRect node = CreateTextureRect("TimerIcon", _timerIcon, new Vector2(6f, 3f), new Vector2(18f, 18f), TextureRect.StretchModeEnum.KeepAspectCentered);
			panel.AddChild(node, forceReadableName: false, Node.InternalMode.Disabled);
			Label label2 = new Label
			{
				Text = Math.Max(0, p.TurnsLeft).ToString(),
				Position = new Vector2(24f, 0f),
				Size = new Vector2(28f, 24f),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			label2.AddThemeFontSizeOverride("font_size", 14);
			label2.AddThemeColorOverride("font_color", Parchment);
			label2.AddThemeColorOverride("font_outline_color", InkColor);
			label2.AddThemeConstantOverride("outline_size", 2);
			panel.AddChild(label2, forceReadableName: false, Node.InternalMode.Disabled);
		}
		Texture2D texture = (p.Permanent ? _potPermBack : _potBack);
		TextureRect node2 = CreateTextureRect("PotBack", texture, new Vector2(0f, 76f), new Vector2(104f, 68f), TextureRect.StretchModeEnum.Scale);
		slot.AddChild(node2, forceReadableName: false, Node.InternalMode.Disabled);
		CardModel canonical = ModelDb.GetByIdOrNull<CardModel>(p.SourceId);
		Control node3 = BuildMiniCardNode(canonical, p);
		slot.AddChild(node3, forceReadableName: false, Node.InternalMode.Disabled);
		Texture2D texture2 = (p.Permanent ? _potPermFront : _potFront);
		TextureRect textureRect = CreateTextureRect("PotFront", texture2, new Vector2(0f, 76f), new Vector2(104f, 68f), TextureRect.StretchModeEnum.Scale);
		textureRect.ZIndex = 2;
		slot.AddChild(textureRect, forceReadableName: false, Node.InternalMode.Disabled);
		slot.MouseEntered += () =>
		{
			ShowPotTip(slot, player, canonical, p);
		};
		slot.MouseExited += () =>
		{
			NHoverTipSet.Remove(slot);
		};
		return slot;
	}

	private static Control BuildMiniCardNode(CardModel? canonical, Planting p)
	{
		(Color Hi, Color Lo) tuple = RarityPalette(p.SourceRarity);
		Color item = tuple.Hi;
		Color item2 = tuple.Lo;
		Panel panel = new Panel
		{
			Name = "MiniCard",
			Position = new Vector2(14f, 28f),
			Size = new Vector2(76f, 86f),
			ClipContents = false,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ZIndex = 1
		};
		StyleBoxFlat stylebox = new StyleBoxFlat
		{
			BgColor = item2,
			BorderColor = item,
			BorderWidthLeft = ((p.SourceRarity != CardRarity.Ancient) ? 2 : 0),
			BorderWidthTop = ((p.SourceRarity != CardRarity.Ancient) ? 2 : 0),
			BorderWidthRight = ((p.SourceRarity != CardRarity.Ancient) ? 2 : 0),
			BorderWidthBottom = ((p.SourceRarity != CardRarity.Ancient) ? 2 : 0),
			CornerRadiusTopLeft = 7,
			CornerRadiusTopRight = 7,
			CornerRadiusBottomLeft = 5,
			CornerRadiusBottomRight = 5
		};
		panel.AddThemeStyleboxOverride("panel", stylebox);
		Texture2D texture2D = null;
		try
		{
			texture2D = canonical?.Portrait;
			if (texture2D == null && !string.IsNullOrEmpty(canonical?.PortraitPath))
			{
				texture2D = GD.Load<Texture2D>(canonical.PortraitPath);
			}
		}
		catch
		{
			texture2D = null;
		}
		if (texture2D == null)
		{
			texture2D = _placeholderPortrait;
		}
		TextureRect textureRect = CreateTextureRect("Portrait", texture2D, new Vector2(5f, 18f), new Vector2(66f, 62f), TextureRect.StretchModeEnum.KeepAspectCovered);
		textureRect.ClipContents = true;
		panel.AddChild(textureRect, forceReadableName: false, Node.InternalMode.Disabled);
		ColorRect node = new ColorRect
		{
			Position = new Vector2(3f, 3f),
			Size = new Vector2(70f, 15f),
			Color = SpruceDark,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		panel.AddChild(node, forceReadableName: false, Node.InternalMode.Disabled);
		Label label = new Label();
		bool flag = ((canonical is MountainHedge || canonical is Mabaoer) ? true : false);
		label.Text = (flag ? (canonical.Title + (p.Upgraded ? "+" : "")) : p.Title);
		label.Position = new Vector2(4f, 2f);
		label.Size = new Vector2(102f, 24f);
		label.Scale = new Vector2(2f / 3f, 2f / 3f);
		label.HorizontalAlignment = HorizontalAlignment.Center;
		label.VerticalAlignment = VerticalAlignment.Center;
		label.ClipText = true;
		label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		label.MouseFilter = Control.MouseFilterEnum.Ignore;
		Label label2 = label;
		label2.AddThemeFontSizeOverride("font_size", 15);
		label2.AddThemeColorOverride("font_color", p.Upgraded ? new Color("9ff584") : Parchment);
		label2.AddThemeColorOverride("font_outline_color", InkColor);
		label2.AddThemeConstantOverride("outline_size", 3);
		panel.AddChild(label2, forceReadableName: false, Node.InternalMode.Disabled);
		if (p.SourceRarity == CardRarity.Ancient)
		{
			panel.AddChild(new GradientBorder
			{
				Position = Vector2.Zero,
				Size = new Vector2(76f, 86f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			}, forceReadableName: false, Node.InternalMode.Disabled);
		}
		return panel;
	}

	private static (Color Hi, Color Lo) RarityPalette(CardRarity rarity)
	{
		return rarity switch
		{
			CardRarity.Uncommon => (Hi: new Color("58b2d4"), Lo: new Color("2a5f78")),
			CardRarity.Rare => (Hi: new Color("e8bc4c"), Lo: new Color("8c621b")),
			CardRarity.Ancient => (Hi: new Color("9ee07e"), Lo: new Color("356b3e")),
			CardRarity.Curse => (Hi: new Color("a874cc"), Lo: new Color("4d2863")),
			CardRarity.Status => (Hi: new Color("9aa3ad"), Lo: new Color("4c535c")),
			_ => (Hi: new Color("b6bcc2"), Lo: new Color("535a61")),
		};
	}

	private static void UpdateShelfWidth(int potCount, bool animate)
	{
		if (_drawerClip != null && _shelfPanel != null && _shelfLedge != null && _scroll != null)
		{
			_targetShelfWidth = Math.Clamp((potCount <= 0) ? 220f : (32f + (float)potCount * 104f + (float)Math.Max(0, potCount - 1) * 10f + 14f), 220f, 516f);
			_shelfPanel.Size = new Vector2(_targetShelfWidth, 168f);
			_shelfLedge.Size = new Vector2(_targetShelfWidth - 14f, 10f);
			_scroll.Size = new Vector2(_targetShelfWidth - 32f - 14f, 152f);
			if (_emptyLabel != null && GodotObject.IsInstanceValid(_emptyLabel))
			{
				_emptyLabel.Size = new Vector2(_targetShelfWidth - 32f - 14f, 154f);
			}
			if (_expanded)
			{
				AnimateDrawerWidth(_targetShelfWidth, animate);
			}
		}
	}

	private static void ToggleDrawer()
	{
		if (_drawerClip != null && GodotObject.IsInstanceValid(_drawerClip))
		{
			_expanded = !_expanded;
			if (_tabButton != null && GodotObject.IsInstanceValid(_tabButton))
			{
				NHoverTipSet.Remove(_tabButton);
			}
			if (_chevronIcon != null && GodotObject.IsInstanceValid(_chevronIcon))
			{
				_chevronIcon.Texture = (_expanded ? _arrowLeft : _arrowRight);
			}
			if (_expanded)
			{
				_drawerClip.Visible = true;
				AnimateDrawerWidth(_targetShelfWidth, animate: true);
			}
			else
			{
				AnimateDrawerWidth(0f, animate: true, hideOnFinish: true);
			}
		}
	}

	private static void AnimateDrawerWidth(float targetW, bool animate, bool hideOnFinish = false)
	{
		if (_drawerClip == null || !GodotObject.IsInstanceValid(_drawerClip))
		{
			return;
		}
		if (_drawerTween != null && GodotObject.IsInstanceValid(_drawerTween))
		{
			_drawerTween.Kill();
		}
		if (!animate || !_drawerClip.IsInsideTree())
		{
			_drawerClip.Size = new Vector2(targetW, 168f);
			if (hideOnFinish)
			{
				_drawerClip.Visible = false;
			}
			return;
		}
		_drawerTween = _drawerClip.CreateTween();
		_drawerTween.TweenProperty(_drawerClip, "size:x", targetW, 0.20000000298023224).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		if (!hideOnFinish)
		{
			return;
		}
		_drawerTween.TweenCallback(Callable.From(() =>
		{
			if (_drawerClip != null && GodotObject.IsInstanceValid(_drawerClip) && !_expanded)
			{
				_drawerClip.Visible = false;
			}
		}));
	}

	private static void ShowTabTips(Control owner)
	{
		try
		{
			if (!_expanded)
			{
				NHoverTipSet.Remove(owner);
				NHoverTipSet.CreateAndShow(owner, new IHoverTip[2]
				{
					CultivateTips.Cultivate,
					CultivateTips.Harvest
				}, HoverTipAlignment.Right);
			}
		}
		catch (Exception ex)
		{
			Log.Error("[Cultivate] ShowTabTips failed: " + ex.Message);
		}
	}

	private static void ShowPotTip(Control slot, Player? player, CardModel? canonical, Planting p)
	{
		try
		{
			if (canonical != null && player != null)
			{
				CardModel cardModel = player.RunState.CreateCard(canonical, player);
				if (p.Upgraded && cardModel.IsUpgradable)
				{
					cardModel.UpgradeInternal();
					cardModel.FinalizeUpgradeInternal();
				}
				NHoverTipSet.Remove(slot);
				NHoverTipSet nHoverTipSet = NHoverTipSet.CreateAndShow(slot, HoverTipFactory.FromCard(cardModel, p.Upgraded), HoverTipAlignment.Right);
				if (nHoverTipSet != null && slot.IsInsideTree())
				{
					nHoverTipSet.SetAlignment(slot.GetGlobalRect(), HoverTipAlignment.Right);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("[Cultivate] ShowPotTip failed: " + ex.Message);
		}
	}

	private static Button CreateInvisibleButton(string name, Vector2 pos, Vector2 size)
	{
		StyleBoxEmpty stylebox = new StyleBoxEmpty();
		Button button = new Button();
		button.Name = name;
		button.Flat = true;
		button.Text = "";
		button.Position = pos;
		button.Size = size;
		button.CustomMinimumSize = size;
		button.FocusMode = Control.FocusModeEnum.None;
		button.MouseFilter = Control.MouseFilterEnum.Stop;
		button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
		button.AddThemeStyleboxOverride("normal", stylebox);
		button.AddThemeStyleboxOverride("hover", stylebox);
		button.AddThemeStyleboxOverride("pressed", stylebox);
		button.AddThemeStyleboxOverride("focus", stylebox);
		return button;
	}

	private static TextureRect CreateTextureRect(string name, Texture2D? texture, Vector2 pos, Vector2 size, TextureRect.StretchModeEnum stretchMode)
	{
		return new TextureRect
		{
			Name = name,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = stretchMode,
			CustomMinimumSize = Vector2.Zero,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Texture = texture,
			Position = pos,
			Size = size
		};
	}

	private static void EnsureTextures()
	{
		if (_pileIcon == null)
		{
			_pileIcon = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_pile.ctex");
		}
		if (_tabBg == null)
		{
			_tabBg = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_tab_bg.ctex");
		}
		if (_arrowRight == null)
		{
			_arrowRight = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_arrow_right.ctex");
		}
		if (_arrowLeft == null)
		{
			_arrowLeft = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_arrow_left.ctex");
		}
		if (_timerIcon == null)
		{
			_timerIcon = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_timer_icon.ctex");
		}
		if (_potBack == null)
		{
			_potBack = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_pot_back.ctex");
		}
		if (_potFront == null)
		{
			_potFront = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_pot_front.ctex");
		}
		if (_potPermBack == null)
		{
			_potPermBack = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_pot_perm_back.ctex");
		}
		if (_potPermFront == null)
		{
			_potPermFront = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_pot_perm_front.ctex");
		}
		if (_placeholderPortrait == null)
		{
			_placeholderPortrait = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_fallback.ctex");
		}
	}

	private static NCombatUi? FindCombatUi(SceneTree tree)
	{
		for (Node node = NPlayerHand.Instance; node != null; node = node.GetParent())
		{
			if (node is NCombatUi result)
			{
				return result;
			}
		}
		foreach (Node item in tree.Root.FindChildren("*", "", recursive: true, owned: false))
		{
			if (item is NCombatUi result2)
			{
				return result2;
			}
		}
		return null;
	}

	public static void Reset()
	{
		try
		{
			ReadyHandUI.Reset();
			if (_root != null && GodotObject.IsInstanceValid(_root))
			{
				_root.Visible = false;
				_root.QueueFree();
			}
			if (_drawerTween != null && GodotObject.IsInstanceValid(_drawerTween))
			{
				_drawerTween.Kill();
			}
			if (_tabButton != null && GodotObject.IsInstanceValid(_tabButton))
			{
				NHoverTipSet.Remove(_tabButton);
			}
			if (_potRow == null || !GodotObject.IsInstanceValid(_potRow))
			{
				return;
			}
			foreach (Node child in _potRow.GetChildren())
			{
				if (child is Control owner)
				{
					NHoverTipSet.Remove(owner);
				}
			}
		}
		catch
		{
		}
		finally
		{
			_root = null;
			_tabButton = null;
			_countLabel = null;
			_chevronButton = null;
			_chevronIcon = null;
			_drawerClip = null;
			_shelfPanel = null;
			_shelfLedge = null;
			_scroll = null;
			_potRow = null;
			_emptyLabel = null;
			_drawerTween = null;
			_player = null;
			_expanded = false;
		}
	}
}
