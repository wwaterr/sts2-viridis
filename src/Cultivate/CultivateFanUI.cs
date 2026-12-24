#pragma warning disable CS8600, CS8602, CS8604
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Viridis.Cards;

namespace Viridis.Cultivate;

internal static class CultivateFanUI
{
	private sealed class Crop(Control face, Label timer)
	{
		internal int LastTime = -1;

		internal bool Exact;

		internal Control Face { get; } = face;

		internal Label Timer { get; } = timer;
	}

	private const string TrimName = "ViridisHarvestTrim";

	private const string TextRoot = "VIRIDIS_CULTIVATE_FUSION_GROWING.";

	private static ImageTexture? _lock;

	private static ImageTexture? _trim;

	private static Control? _layer;

	private static Player? _player;

	private static Planting[] _slots = Array.Empty<Planting>();

	private static readonly Dictionary<Planting, Crop> Crops = new Dictionary<Planting, Crop>(ReferenceEqualityComparer.Instance);

	private static ulong _nextTick;

	private static bool _failed;

	private static bool _trimFailed;

	internal static IReadOnlyList<Planting> Slots => _slots;

	private static ImageTexture Texture(ref ImageTexture? cache, string name)
	{
		if (GodotObject.IsInstanceValid(cache))
		{
			return cache;
		}
		using Stream stream = typeof(CultivateFanUI).Assembly.GetManifestResourceStream("Viridis." + name + ".svg") ?? throw new InvalidOperationException("Missing " + name);
		using StreamReader streamReader = new StreamReader(stream);
		using Image image = new Image();
		if (image.LoadSvgFromString(streamReader.ReadToEnd()) != Error.Ok)
		{
			throw new InvalidOperationException("Invalid " + name);
		}
		image.FixAlphaEdges();
		image.GenerateMipmaps();
		return cache = ImageTexture.CreateFromImage(image);
	}

	internal static void MarkReady(NHandCardHolder holder)
	{
		if (_trimFailed || !GodotObject.IsInstanceValid(holder))
		{
			return;
		}
		try
		{
			if (holder.GetNodeOrNull<TextureRect>("ViridisHarvestTrim") == null)
			{
				TextureRect textureRect = Picture(Texture(ref _trim, "HarvestTrim"), new Vector2(-162f, -223f), new Vector2(324f, 446f));
				textureRect.Name = "ViridisHarvestTrim";
				holder.AddChild(textureRect, forceReadableName: false, Node.InternalMode.Disabled);
			}
		}
		catch (Exception ex)
		{
			_trimFailed = true;
			Log.Warn("[Cultivate] Skipping harvest trim: " + ex.Message);
		}
	}

	internal static void Sync(NCombatUi ui, Player player, IReadOnlyList<Planting> pending)
	{
		if (_failed || !GodotObject.IsInstanceValid(ui) || !ui.IsInsideTree())
		{
			return;
		}
		try
		{
			_player = player;
			if (!_slots.SequenceEqual(pending, ReferenceEqualityComparer.Instance))
			{
				_slots = pending.ToArray();
				ReadyExtraHand.RefreshFan();
				KeyValuePair<Planting, Crop>[] array = Crops.ToArray();
				for (int i = 0; i < array.Length; i++)
				{
					var (planting2, crop2) = array[i];
					if (planting2.IsReady || !Enumerable.Contains(_slots, planting2))
					{
						crop2.Face.Hide();
						crop2.Face.QueueFree();
						Crops.Remove(planting2);
					}
				}
				for (int j = 0; j < _slots.Length; j++)
				{
					Planting planting3 = _slots[j];
					if (planting3.IsReady)
					{
						continue;
					}
					if (!Crops.TryGetValue(planting3, out Crop value))
					{
						if (_layer == null)
						{
							_layer = new Control
							{
								Name = "ViridisCropArt",
								MouseFilter = Control.MouseFilterEnum.Ignore
							};
							ui.AddChild(_layer, forceReadableName: false, Node.InternalMode.Disabled);
							ui.MoveChild(_layer, 0);
						}
						value = Build(planting3);
						Crops.Add(planting3, value);
						_layer.AddChild(value.Face, forceReadableName: false, Node.InternalMode.Disabled);
					}
					Arrange(value.Face, j);
					value.LastTime = -1;
				}
			}
			_nextTick = 0uL;
			Tick(suppressHover: false);
		}
		catch (Exception ex)
		{
			Fail(ex);
		}
	}

	private static Crop Build(Planting plant)
	{
		Control control = new Control
		{
			Name = "Growing",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		Panel panel = new Panel
		{
			Position = new Vector2(-150f, -211f),
			Size = new Vector2(300f, 422f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		StyleBoxFlat styleBoxFlat = new StyleBoxFlat
		{
			BgColor = new Color("152b28"),
			BorderColor = new Color(plant.Permanent ? "9c915a" : "70816f"),
			ShadowSize = 8,
			ShadowColor = new Color(0f, 0f, 0f, 0.55f)
		};
		styleBoxFlat.SetBorderWidthAll(5);
		styleBoxFlat.SetCornerRadiusAll(21);
		panel.AddThemeStyleboxOverride("panel", styleBoxFlat);
		control.AddChild(panel, forceReadableName: false, Node.InternalMode.Disabled);
		CardModel byIdOrNull = ModelDb.GetByIdOrNull<CardModel>(plant.SourceId);
		Texture2D texture2D = null;
		try
		{
			texture2D = byIdOrNull?.Portrait;
		}
		catch (Exception)
		{
		}
		if (texture2D == null)
		{
			texture2D = GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_fallback.ctex");
		}
		TextureRect textureRect = Picture(texture2D, new Vector2(-138f, -142f), new Vector2(276f, 332f));
		textureRect.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
		textureRect.ClipContents = true;
		textureRect.Modulate = new Color(0.43f, 0.49f, 0.46f);
		control.AddChild(textureRect, forceReadableName: false, Node.InternalMode.Disabled);
		bool flag = ((byIdOrNull is MountainHedge || byIdOrNull is Mabaoer) ? true : false);
		string text = (flag ? (byIdOrNull.Title + (plant.Upgraded ? "+" : "")) : plant.Title);
		Label label = Caption(plant.Upgraded ? "bcda98" : "d2d9c7", 23);
		label.Name = "SourceName";
		label.Text = text;
		control.AddChild(label, forceReadableName: false, Node.InternalMode.Disabled);
		TextureRect textureRect2 = Picture(Texture(ref _lock, "CropLock"), Vector2.Zero, new Vector2(56f, 60f));
		textureRect2.Name = "LockMark";
		control.AddChild(textureRect2, forceReadableName: false, Node.InternalMode.Disabled);
		Label label2 = Caption(plant.Permanent ? "ffde91" : "f6ffdb", 32);
		label2.Name = "HarvestTime";
		control.AddChild(label2, forceReadableName: false, Node.InternalMode.Disabled);
		return new Crop(control, label2);
	}

	private static TextureRect Picture(Texture2D texture, Vector2 pos, Vector2 size)
	{
		return new TextureRect
		{
			Position = pos,
			Size = size,
			Texture = texture,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
		};
	}

	private static Label Caption(string color, int fontSize)
	{
		Label label = new Label();
		label.HorizontalAlignment = HorizontalAlignment.Center;
		label.VerticalAlignment = VerticalAlignment.Center;
		label.ClipText = true;
		label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		label.MouseFilter = Control.MouseFilterEnum.Ignore;
		label.AddThemeFontSizeOverride("font_size", fontSize);
		label.AddThemeColorOverride("font_color", new Color(color));
		label.AddThemeColorOverride("font_outline_color", new Color("091713"));
		label.AddThemeConstantOverride("outline_size", 6);
		return label;
	}

	private static void Arrange(Control face, int i)
	{
		int num = _slots.Length;
		CultivateFanLayout cultivateFanLayout = CultivateFanLayout.At(i, num);
		face.Position = cultivateFanLayout.Offset;
		face.RotationDegrees = cultivateFanLayout.Angle;
		face.Scale = Vector2.One * cultivateFanLayout.Scale;
		float num2 = -139f;
		float num3 = 139f;
		if (i > 0 && _slots[i - 1].IsReady)
		{
			CultivateFanLayout cultivateFanLayout2 = CultivateFanLayout.At(i - 1, num);
			num2 = Math.Max(num2, (cultivateFanLayout2.Offset.X + 158f * cultivateFanLayout2.Scale - cultivateFanLayout.Offset.X) / cultivateFanLayout.Scale);
		}
		if (i + 1 < num)
		{
			CultivateFanLayout cultivateFanLayout3 = CultivateFanLayout.At(i + 1, num);
			num3 = Math.Min(num3, (cultivateFanLayout3.Offset.X - 158f * cultivateFanLayout3.Scale - cultivateFanLayout.Offset.X) / cultivateFanLayout.Scale);
		}
		float num4 = (num2 + num3) * 0.5f;
		float num5 = Math.Clamp(num3 - num2, 112f, 276f);
		TextureRect node = face.GetNode<TextureRect>("LockMark");
		Label node2 = face.GetNode<Label>("SourceName");
		Label node3 = face.GetNode<Label>("HarvestTime");
		node.Position = new Vector2(num4 - num5 / 2f - 4f, -244f);
		node2.Position = new Vector2(num4 - num5 / 2f, -185f);
		node2.Size = new Vector2(num5, 43f);
		node3.Position = new Vector2(num4 - num5 / 2f, -127f);
		node3.Size = new Vector2(num5, 54f);
	}

	internal static void Tick(bool suppressHover)
	{
		if (Crops.Count == 0 || _layer == null || !GodotObject.IsInstanceValid(_layer) || !_layer.IsInsideTree())
		{
			return;
		}
		try
		{
			ulong ticksMsec = Time.GetTicksMsec();
			if (ticksMsec < _nextTick)
			{
				return;
			}
			_nextTick = ticksMsec + 65;
			Vector2 size = _layer.GetViewportRect().Size;
			_layer.Position = new Vector2(size.X / 2f, size.Y);
			CombatManager instance = CombatManager.Instance;
			Player? player = _player;
			bool afterTick = (player != null && player.Creature?.CombatState?.CurrentSide == CombatSide.Enemy) || instance.EndingPlayerTurnPhaseOne || instance.EndingPlayerTurnPhaseTwo;
			int valueOrDefault = (_player?.PlayerCombatState?.TurnNumber).GetValueOrDefault();
			foreach (var (planting2, crop2) in Crops)
			{
				Label timer = crop2.Timer;
				bool flag = !suppressHover && !planting2.Permanent && valueOrDefault > 0 && new Rect2(timer.Position.X, -244f, timer.Size.X, 211f).HasPoint(crop2.Face.GetLocalMousePosition());
				int num = ((!planting2.Permanent) ? CultivateFanLayout.TurnsUntilStart(planting2.TurnsLeft, afterTick) : 0);
				if (flag)
				{
					num += valueOrDefault;
				}
				if (num != crop2.LastTime || crop2.Exact != flag)
				{
					string text;
					if (planting2.Permanent)
					{
						text = "permanent";
					}
					else if (flag)
					{
						text = "turn";
					}
					else
					{
						text = ((num == 1) ? "next" : "remaining");
					}
					LocString locString = new LocString("card_keywords", "VIRIDIS_CULTIVATE_FUSION_GROWING." + text);
					locString.Add("Turns", num);
					string text2 = (timer.Text = locString.GetFormattedText());
					float x = timer.GetThemeFont("font").GetStringSize(text2, HorizontalAlignment.Left, -1f, 32, TextServer.JustificationFlag.Kashida | TextServer.JustificationFlag.WordBound, TextServer.Direction.Auto, TextServer.Orientation.Horizontal).X;
					timer.AddThemeFontSizeOverride("font_size", (int)Math.Clamp(32f * (timer.Size.X - 6f) / Math.Max(1f, x), 16f, 32f));
					crop2.LastTime = num;
					crop2.Exact = flag;
				}
			}
		}
		catch (Exception ex)
		{
			Fail(ex);
		}
	}

	private static void Fail(Exception ex)
	{
		Reset();
		_failed = true;
		ReadyExtraHand.RefreshFan();
		Log.Warn($"[Cultivate] Hiding crop previews for this combat: {ex}");
	}

	internal static void Reset()
	{
		if (GodotObject.IsInstanceValid(_layer))
		{
			_layer.Hide();
			_layer.QueueFree();
		}
		_layer = null;
		_player = null;
		_slots = Array.Empty<Planting>();
		Crops.Clear();
		_failed = (_trimFailed = false);
	}
}
