using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Viridis.Cultivate;

/// <summary>
/// Non-interactive artwork only. A crop never owns an NCard, a holder, or a combat model.
/// The existing extra hand and selection flow still own every playable card.
/// </summary>
internal static partial class CultivateFanUI
{
    private const string TrimName = "ViridisHarvestTrim";
    private const string TextRoot = "VIRIDIS_CULTIVATE_FUSION_GROWING.";
    private static ImageTexture? _frame, _lock, _trim, _watch;
    private static readonly Dictionary<CardRarity, ImageTexture> RarityTags = new();
    private static Control? _layer;
    private static NCombatUi? _ui;
    private static ulong _nextClearance;
    private static Player? _player;
    private static Planting[] _slots = [];
    private static readonly Dictionary<Planting, Crop> Crops = new(ReferenceEqualityComparer.Instance);
    private static ulong _nextTick;
    private static bool _failed, _trimFailed;
    private const float RecedeDistance = 100f; // Matches NPlayerHand._disablePosition.Y
    private const double RecedeDurationMs = 200.0; // Matches NPlayerHand._enableDisableDuration (0.2s)
    private static readonly FieldInfo? HandIsDisabledField = AccessTools.Field(typeof(NPlayerHand), "_isDisabled");
    private static readonly FieldInfo? HandAnimEnableTweenField = AccessTools.Field(typeof(NPlayerHand), "_animEnableTween");
    private static readonly FieldInfo? HandAnimInTweenField = AccessTools.Field(typeof(NPlayerHand), "_animInTween");
    private static readonly FieldInfo? HandAnimOutTweenField = AccessTools.Field(typeof(NPlayerHand), "_animOutTween");
    private static bool _turnReceded;
    private static float _recedeOffset, _recedeFrom, _recedeTo;
    private static ulong _recedeStartMs;
    private static bool _handHoverActive;
    private static float _handHoverOffset, _handHoverFrom, _handHoverTo;
    private static ulong _handHoverStartMs;
    internal static IReadOnlyList<Planting> Slots => _slots;
    internal static float RecedeOffset => _recedeOffset;
    internal static bool IsReceded => _recedeTo > 0f || _recedeOffset > 0.5f;

    private sealed class Crop(Control face, Label title, Label timer, TextureRect clock)
    {
        internal Control Face { get; } = face;
        internal Label Title { get; } = title;
        internal Label Timer { get; } = timer;
        internal TextureRect Clock { get; } = clock;
        internal int LastTime = -1;
        internal bool Exact;
        internal Transform2D RestInverse;
        internal Rect2 Header;
        internal Tween? Slide;
        internal Control? Details;
        internal bool Recalculate;
        internal (decimal Block, decimal Damage) Stored;
    }

    private static ImageTexture Texture(ref ImageTexture? cache, string name)
    {
        if (GodotObject.IsInstanceValid(cache))
            return cache!;
        return cache = Rasterize(name, ReadSvg(name));
    }

    private static string ReadSvg(string name)
    {
        using var stream = typeof(CultivateFanUI).Assembly.GetManifestResourceStream($"Viridis.{name}.svg")
            ?? throw new InvalidOperationException($"Missing {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ImageTexture Rasterize(string name, string svg)
    {
        using var image = new Image();
        if (image.LoadSvgFromString(svg) != Error.Ok)
            throw new InvalidOperationException($"Invalid {name}");
        image.FixAlphaEdges();
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // A single painted frame is shared by all crops. Only the plant tags vary by rarity.
    private static ImageTexture Planter()
    {
        if (GodotObject.IsInstanceValid(_frame))
            return _frame!;
        using var stream = typeof(CultivateFanUI).Assembly.GetManifestResourceStream("Viridis.CropFrame.png")
            ?? throw new InvalidOperationException("Missing crop frame");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        using var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok)
            throw new InvalidOperationException("Invalid crop frame");
        image.FixAlphaEdges();
        image.GenerateMipmaps();
        return _frame = ImageTexture.CreateFromImage(image);
    }

    private static ImageTexture RarityTag(CardRarity rarity)
    {
        if (RarityTags.TryGetValue(rarity, out var texture) && GodotObject.IsInstanceValid(texture))
            return texture;

        var (shadow, mid, light, glint) = rarity switch
        {
            CardRarity.Basic    => ("765138", "cf9a66", "edc691", "fff1c9"),
            CardRarity.Uncommon => ("265284", "50abe1", "8dd9ff", "dbfaff"),
            CardRarity.Rare     => ("9d5917", "efad35", "ffda65", "fff7ba"),
            CardRarity.Ancient  => ("5269a2", "84dba7", "96f5de", "fff6b4"),
            CardRarity.Curse    => ("623176", "ba83d6", "e0afec", "fff0ff"),
            CardRarity.Status   => ("813732", "d47864", "f4ac94", "ffe5c7"),
            CardRarity.Event    => ("672854", "dd83a1", "f9b7ca", "fff0ed"),
            CardRarity.Quest    => ("865322", "eca466", "ffcc9b", "fff3df"),
            CardRarity.Token    => ("295c4d", "76b493", "addeb4", "e9fbd1"),
            _                   => ("686e71", "a8b6bd", "cbd8d9", "f4f9f5")
        };
        string svg = ReadSvg("CropSeal");
        if (rarity == CardRarity.Ancient)
        {
            // Watercolour bands on the ancient plant tag.
            const string prism = """
                <linearGradient id="pearl" x1="0" y1="0" x2="1" y2=".15">
                  <stop stop-color="#8ed8bc"/><stop offset=".36" stop-color="#b6efc5"/>
                  <stop offset=".64" stop-color="#a0e2ed"/><stop offset="1" stop-color="#e6b2db"/>
                </linearGradient>
                """;
            svg = svg.Replace("<defs>", "<defs>" + prism).Replace("url(#paint)", "url(#pearl)");
        }
        svg = svg.Replace("#686e71", "#" + shadow).Replace("#a8b6bd", "#" + mid)
            .Replace("#cbd8d9", "#" + light).Replace("#f4f9f5", "#" + glint);
        return RarityTags[rarity] = Rasterize("CropSeal", svg);
    }

    // Attach to the disposable upper holder, never to its pooled NCard. Moving a
    // product to the normal hand or discard cannot take the trim along with it.
    internal static void MarkReady(NHandCardHolder holder)
    {
        if (_trimFailed || !GodotObject.IsInstanceValid(holder))
            return;
        try
        {
            if (holder.GetNodeOrNull<TextureRect>(TrimName) is not null)
                return;
            var trim = Picture(Texture(ref _trim, "HarvestTrim"), new(-162, -223), new(324, 446));
            trim.Name = TrimName;
            holder.AddChild(trim);
        }
        catch (Exception ex)
        {
            _trimFailed = true;
            Log.Warn($"[Cultivate] Skipping harvest trim: {ex.Message}");
        }
    }

    internal static void Sync(NCombatUi ui, Player player, IReadOnlyList<Planting> pending)
    {
        if (_failed || !GodotObject.IsInstanceValid(ui) || !ui.IsInsideTree())
            return;
        try
        {
            _player = player;
            _ui = ui;
            if (!_slots.SequenceEqual(pending, ReferenceEqualityComparer.Instance))
            {
                LowerInspection(immediate: true);
                _slots = pending.ToArray();
                CultivateFanLayout.RestDrop = MeasureClearance(ui);
                ReadyExtraHand.RefreshFan();
                foreach (var (plant, old) in Crops.ToArray())
                {
                    if (!plant.IsReady && _slots.Contains(plant))
                        continue;
                    old.Face.Hide();
                    old.Face.QueueFree();
                    Crops.Remove(plant);
                }
                for (int i = 0; i < _slots.Length; ++i)
                {
                    var plant = _slots[i];
                    if (plant.IsReady)
                        continue;
                    if (!Crops.TryGetValue(plant, out var crop))
                    {
                        if (_layer is null)
                        {
                            _layer = new Control { Name = "ViridisCropArt", MouseFilter = Control.MouseFilterEnum.Ignore };
                            ui.AddChild(_layer);
                            // Behind both real hands, including transparent edges of a tilted holder.
                            ui.MoveChild(_layer, 0);
                        }
                        crop = Build(plant);
                        Crops.Add(plant, crop);
                        _layer.AddChild(crop.Face);
                    }
                    Arrange(crop.Face, i);
                    crop.LastTime = -1; // Refit the text after a change in fan density.
                }
            }
            _nextTick = 0;
            Tick(false);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private static Crop Build(Planting plant)
    {
        var face = new Control { Name = "Growing", MouseFilter = Control.MouseFilterEnum.Ignore };
        var frame = new Panel
        {
            Position = new(-150, -211), Size = new(300, 422),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var style = new StyleBoxFlat
        {
            BgColor = new Color("24351f"),
            ShadowSize = 9, ShadowColor = new Color(0, 0, 0, 0.67f)
        };
        style.SetCornerRadiusAll(21);
        frame.AddThemeStyleboxOverride("panel", style);
        face.AddChild(frame);

        var source = ModelDb.GetByIdOrNull<CardModel>(plant.SourceId);
        Texture2D? art = null;
        try { art = source?.Portrait; }
        catch (Exception) { /* Some non-character cards have no standalone portrait. */ }
        art ??= GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_fallback.ctex");
        var portrait = Picture(art, new(-139, -142), new(278, 212));
        portrait.Name = "CropArt";
        portrait.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        portrait.ClipContents = true;
        portrait.Modulate = new Color(0.63f, 0.69f, 0.64f);
        face.AddChild(portrait);

        // Show what was planted, including special cards, never the future harvest tier.
        var rarity = plant.SourceRarity == CardRarity.None ? source?.Rarity ?? CardRarity.None : plant.SourceRarity;
        var border = Picture(Planter(), new(-150, -211), new(300, 422));
        border.Name = "BotanicalFrame";
        face.AddChild(border);
        var seal = Picture(RarityTag(rarity), Vector2.Zero, Vector2.One);
        seal.Name = "RaritySeal";
        face.AddChild(seal);
        var tier = Caption("291e16", 26);
        tier.Name = "SourceRarity";
        tier.AddThemeColorOverride("font_outline_color", new Color(1, 1, 0.87f, 0.46f));
        tier.AddThemeConstantOverride("outline_size", 2);
        tier.Text = rarity == CardRarity.None ? "—" :
            Enum.IsDefined(rarity) ? rarity.ToLocString().GetFormattedText() : rarity.ToString();
        face.AddChild(tier);

        string name = source is Cards.MountainHedge or Cards.Mabaoer
            ? source.Title + (plant.Upgraded ? "+" : "") : plant.Title;
        var title = Caption(plant.Upgraded ? "bffa80" : "fff5d7", 31);
        title.Name = "SourceName";
        title.Text = name;
        face.AddChild(title);
        var padlock = Picture(Texture(ref _lock, "CropLock"), Vector2.Zero, new(55, 60));
        padlock.Name = "LockMark";
        face.AddChild(padlock);

        var plate = Picture(Texture(ref _watch, "CropWatch"), Vector2.Zero, Vector2.One);
        plate.Name = "WatchPlate";
        face.AddChild(plate);
        var clock = Picture(GD.Load<Texture2D>("res://Viridis/images/ui/cultivate_timer_icon.ctex"),
            Vector2.Zero, new(31, 31));
        clock.Name = "Clock";
        face.AddChild(clock);
        var timer = Caption(plant.Permanent ? "ffde91" : "fff6cf", 29);
        timer.Name = "HarvestTime";
        face.AddChild(timer);
        return new Crop(face, title, timer, clock);
    }

    private static TextureRect Picture(Texture2D texture, Vector2 pos, Vector2 size) => new()
    {
        Position = pos, Size = size, Texture = texture,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.Scale,
        MouseFilter = Control.MouseFilterEnum.Ignore,
        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
    };

    private static Label Caption(string color, int fontSize)
    {
        var label = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        const string serif = "res://fonts/zhs/SourceHanSerifSC-Bold.otf";
        if (LocManager.Instance.Language == "zhs" && ResourceLoader.Exists(serif) && GD.Load<Font>(serif) is { } font)
            label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", new Color(color));
        label.AddThemeColorOverride("font_outline_color", new Color("091713"));
        label.AddThemeConstantOverride("outline_size", 6);
        return label;
    }

    private static float Fit(Label label, float width, int maxSize)
    {
        var font = label.GetThemeFont("font");
        float needed = font.GetStringSize(label.Text, fontSize: maxSize).X;
        int size = (int)Math.Clamp(maxSize * (width - 5) / Math.Max(1, needed), 16, maxSize);
        label.AddThemeFontSizeOverride("font_size", size);
        return font.GetStringSize(label.Text, fontSize: size).X;
    }

    // Keep suffixes such as "+2" when a long title hits the minimum font size.
    private static float FitLine(Label label, float width, float height, int maxSize)
    {
        float used = Fit(label, width, maxSize);
        label.Size = new Vector2(Math.Max(width, used + 4), height);
        label.Scale = new Vector2(width / label.Size.X, 1);
        return used;
    }

    private static void Arrange(Control face, int i)
    {
        int count = _slots.Length;
        var pose = CultivateFanLayout.At(i, count);
        var crop = Crops[_slots[i]];
        crop.Slide?.Kill();
        crop.Slide = null;
        face.Position = pose.Offset;
        face.RotationDegrees = pose.Angle;
        face.Scale = Vector2.One * pose.Scale;
        crop.RestInverse = face.GetTransform().AffineInverse();

        // Use only the exposed part of this card. A real card on either side
        // must draw and receive input above this passive preview.
        float left = -139, right = 139;
        if (i > 0 && _slots[i - 1].IsReady)
        {
            var prev = CultivateFanLayout.At(i - 1, count);
            left = Math.Max(left, (prev.Offset.X + 158 * prev.Scale - pose.Offset.X) / pose.Scale);
        }
        if (i + 1 < count)
        {
            var next = CultivateFanLayout.At(i + 1, count);
            right = Math.Min(right, (next.Offset.X - 158 * next.Scale - pose.Offset.X) / pose.Scale);
        }
        float mid = (left + right) * 0.5f;
        float width = Math.Clamp(right - left, 112f, 276f);
        crop.Header = new Rect2(mid - width / 2 - 3, -236, width + 6, 35);
        ArrangeHeader(face, mid, width, _slots[i].Permanent, false);
    }

    private static void ArrangeHeader(Control face, float mid, float width, bool permanent, bool raised)
    {
        var padlock = face.GetNode<TextureRect>("LockMark");
        var seal = face.GetNode<TextureRect>("RaritySeal");
        var tier = face.GetNode<Label>("SourceRarity");
        var name = face.GetNode<Label>("SourceName");
        var timer = face.GetNode<Label>("HarvestTime");
        var plate = face.GetNode<TextureRect>("WatchPlate");
        var clock = face.GetNode<TextureRect>("Clock");
        bool compact = width < 186;
        float lift = raised ? 0 : Math.Clamp(CultivateFanLayout.RestDrop * .32f, 0, 9);
        float lockWidth = compact ? 29f : 39f - lift;
        padlock.Size = new Vector2(lockWidth, lockWidth * 1.08f);
        float titleY = raised ? -187f : -188f - lift;
        padlock.Position = new Vector2(mid - width / 2 - 1, Math.Max(-192f, titleY + 1));
        // The upper right corner of the plank carries a sunflower. Reserve it
        // only where the neighbouring card hasn't already hidden that corner.
        float left = mid - width / 2;
        float right = Math.Min(mid + width / 2, 84f);
        float header = Math.Min(width + 6, 252f);
        float sealWidth = header * (tier.Text.Length > 3 ? .49f : .365f);
        float sealX = Math.Min(mid - header / 2, 115 - header);
        seal.Position = new Vector2(sealX, -236);
        seal.Size = new Vector2(sealWidth, 46);
        float tierWidth = sealWidth * .76f;
        tier.Position = new Vector2(sealX + sealWidth * .12f, -236);
        FitLine(tier, tierWidth, 45, 26);
        name.Position = new Vector2(left + lockWidth + 1, titleY);
        FitLine(name, Math.Max(52f, right - name.Position.X - 3), 41, 28);
        float band = header - sealWidth + 6;
        plate.Position = new Vector2(sealX + sealWidth - 6, -236);
        plate.Size = new Vector2(band, 46);
        clock.Visible = !compact && band >= 122 && tier.Text.Length <= 3 && !permanent;
        clock.Size = new Vector2(26, 26);
        float inset = band * .085f;
        float iconSpace = clock.Visible ? 27f : 0;
        timer.Position = new Vector2(plate.Position.X + inset + iconSpace, -235);
        timer.Scale = Vector2.One;
        timer.Size = new Vector2(band - 2 * inset - iconSpace, 43);
    }

    // Read only the combatants' existing HP controls. Camera transforms and
    // viewport stretching are removed before comparing them with the card fan.
    private static float MeasureClearance(NCombatUi ui)
    {
        if (_slots.Length == 0 || NCombatRoom.Instance is not { } room)
            return 0;
        float drop = 0;
        var size = ui.GetViewportRect().Size;
        var origin = new Vector2(size.X / 2, size.Y);
        var toUi = ui.GetGlobalTransformWithCanvas().AffineInverse();
        foreach (var enemy in room.CreatureNodes)
        {
            if (!GodotObject.IsInstanceValid(enemy) || enemy.Entity is not { IsEnemy: true, IsAlive: true }
                || !enemy.IsInsideTree()) continue;
            var display = enemy.GetNodeOrNull<Control>("%HealthBar");
            var hp = display?.GetNodeOrNull<NHealthBar>("%HealthBar")?.HpBarContainer
                ?? display?.GetNodeOrNull<Control>("%HpBarHitbox");
            if (hp == null || !GodotObject.IsInstanceValid(hp) || !hp.IsVisibleInTree()
                || hp.Size.X <= 0 || hp.Size.Y <= 0) continue;
            var rect = toUi * hp.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, hp.Size);
            rect.Position -= origin;
            if (rect.End.Y < -360) continue;
            drop = Math.Max(drop, CultivateFanLayout.Clearance(rect, _slots.Length));
        }
        return drop;
    }

    internal static void Tick(bool suppressHover)
    {
        if (_slots.Length == 0) return;
        try
        {
            ulong now = Time.GetTicksMsec();
            if (now < _nextTick && !(suppressHover && _raised >= 0)) return;
            _nextTick = now + 32;
            if (_raised < 0 && !suppressHover && now >= _nextClearance && GodotObject.IsInstanceValid(_ui) && _ui!.IsInsideTree())
            {
                _nextClearance = now + 200;
                float drop = MeasureClearance(_ui);
                if (Math.Abs(drop - CultivateFanLayout.RestDrop) >= 2)
                {
                    CultivateFanLayout.RestDrop = drop;
                    for (int i = 0; i < _slots.Length; i++)
                        if (Crops.TryGetValue(_slots[i], out var item))
                        {
                            Arrange(item.Face, i);
                            item.LastTime = -1;
                        }
                    ReadyExtraHand.RefreshFan();
                }
            }
            if (Crops.Count == 0 || _layer is null || !GodotObject.IsInstanceValid(_layer) || !_layer.IsInsideTree())
                return;
            var size = _layer.GetViewportRect().Size;
            _layer.Position = new Vector2(size.X / 2, size.Y + _recedeOffset);
            UpdateInspection(_layer, size, suppressHover);
            var combat = CombatManager.Instance;
            bool afterTick = _player?.Creature?.CombatState?.CurrentSide == CombatSide.Enemy
                || combat.EndingPlayerTurnPhaseOne || combat.EndingPlayerTurnPhaseTwo;
            int current = _player?.PlayerCombatState?.TurnNumber ?? 0;
            foreach (var (plant, crop) in Crops)
            {
                // Read mouse coordinates only. No Control in this layer receives input.
                var label = crop.Timer;
                bool exact = _raised >= 0 && ReferenceEquals(_slots[_raised], plant) && !plant.Permanent && current > 0;
                int time = plant.Permanent ? 0 : CultivateFanLayout.TurnsUntilStart(plant.TurnsLeft, afterTick);
                if (exact) time += current;
                if (time == crop.LastTime && crop.Exact == exact)
                    continue;
                string key = plant.Permanent ? "permanent" : exact ? "turn" : time == 1 ? "next" : "remaining";
                var loc = new LocString("card_keywords", TextRoot + key);
                loc.Add("Turns", time);
                string text = loc.GetFormattedText();
                label.Text = text;
                float available = label.Size.X * label.Scale.X;
                float used = FitLine(label, available, 43, 25);
                if (crop.Clock.Visible)
                    crop.Clock.Position = new Vector2(label.Position.X + Math.Max(0, available - used) / 2 - 27, -226);
                crop.LastTime = time;
                crop.Exact = exact;
            }
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private static void Fail(Exception ex)
    {
        // A missing portrait or a UI reload must never interrupt a player choice.
        Reset();
        _failed = true;
        ReadyExtraHand.RefreshFan();
        Log.Warn($"[Cultivate] Hiding crop previews for this combat: {ex}");
    }

    internal static float UpdateRecede(Player? player, Viewport? viewport)
    {
        bool hasCrops = _slots.Length > 0;
        var combat = CombatManager.Instance;
        var side = player?.Creature?.CombatState?.CurrentSide;
        if (side == CombatSide.Enemy
            || combat.EndingPlayerTurnPhaseOne
            || combat.EndingPlayerTurnPhaseTwo
            || combat.IsEnemyTurnStarted)
        {
            _turnReceded = true;
        }
        else if (side == CombatSide.Player && !combat.PlayerActionsDisabled)
        {
            _turnReceded = false;
        }

        bool creatureHovered = hasCrops && IsHoveringCreature(viewport);
        bool shouldRecede = hasCrops && (_turnReceded || creatureHovered);
        float target = shouldRecede ? RecedeDistance : 0f;
        if (MathF.Abs(target - _recedeTo) > 0.01f)
        {
            _recedeFrom = _recedeOffset;
            _recedeTo = target;
            _recedeStartMs = Time.GetTicksMsec();
            if (target > 0f && _raised >= 0)
                LowerInspection(immediate: false);
        }

        if (MathF.Abs(_recedeOffset - _recedeTo) > 0.01f)
        {
            double t = Math.Clamp((Time.GetTicksMsec() - _recedeStartMs) / RecedeDurationMs, 0.0, 1.0);
            float eased = 1f - MathF.Pow(1f - (float)t, 3f);
            _recedeOffset = t >= 1.0 ? _recedeTo : float.Lerp(_recedeFrom, _recedeTo, eased);
        }
        else
        {
            _recedeOffset = _recedeTo;
        }

        if (_layer is not null && GodotObject.IsInstanceValid(_layer) && _layer.IsInsideTree())
        {
            var size = _layer.GetViewportRect().Size;
            _layer.Position = new Vector2(size.X / 2, size.Y + _recedeOffset);
        }

        ReadyExtraHand.ApplyRecedeOffset(_recedeOffset);
        UpdateHandHoverRecede(creatureHovered && !_turnReceded);
        return _recedeOffset;
    }

    private static void UpdateHandHoverRecede(bool wantHandHover)
    {
        var hand = NPlayerHand.Instance;
        if (hand is null || !GodotObject.IsInstanceValid(hand) || !hand.IsInsideTree())
        {
            ResetHandHoverState();
            return;
        }

        // Never fight native AnimDisable (turn end / action execution) or combat AnimIn / AnimOut.
        bool nativeDisabled = HandIsDisabledField?.GetValue(hand) is true;
        bool inOutRunning = IsTweenRunning(HandAnimInTweenField?.GetValue(hand) as Tween)
            || IsTweenRunning(HandAnimOutTweenField?.GetValue(hand) as Tween);
        if (nativeDisabled || inOutRunning)
        {
            ResetHandHoverState();
            return;
        }

        bool blocked = hand.InCardPlay || ReadyHandUI.InCardPlay || hand.CurrentMode != NPlayerHand.Mode.Play;
        float target = wantHandHover && !blocked ? RecedeDistance : 0f;

        if (!_handHoverActive && target <= 0f)
            return;

        if (!_handHoverActive)
        {
            _handHoverActive = true;
            if (HandAnimEnableTweenField?.GetValue(hand) is Tween enableTween && GodotObject.IsInstanceValid(enableTween))
                enableTween.Kill();
            _handHoverOffset = hand.Position.Y;
            _handHoverFrom = _handHoverOffset;
            _handHoverTo = target;
            _handHoverStartMs = Time.GetTicksMsec();
        }
        else if (MathF.Abs(target - _handHoverTo) > 0.01f)
        {
            if (target > 0f && HandAnimEnableTweenField?.GetValue(hand) is Tween enableTween && GodotObject.IsInstanceValid(enableTween))
                enableTween.Kill();
            _handHoverFrom = _handHoverOffset;
            _handHoverTo = target;
            _handHoverStartMs = Time.GetTicksMsec();
        }

        if (MathF.Abs(_handHoverOffset - _handHoverTo) > 0.01f)
        {
            double t = Math.Clamp((Time.GetTicksMsec() - _handHoverStartMs) / RecedeDurationMs, 0.0, 1.0);
            float eased = 1f - MathF.Pow(1f - (float)t, 3f);
            _handHoverOffset = t >= 1.0 ? _handHoverTo : float.Lerp(_handHoverFrom, _handHoverTo, eased);
        }
        else
        {
            _handHoverOffset = _handHoverTo;
        }

        hand.Position = new Vector2(hand.Position.X, _handHoverOffset);
        if (_handHoverTo <= 0f && MathF.Abs(_handHoverOffset) < 0.01f)
        {
            hand.Position = new Vector2(hand.Position.X, 0f);
            ResetHandHoverState();
        }
    }

    private static bool IsTweenRunning(Tween? tween)
        => tween is not null && GodotObject.IsInstanceValid(tween) && tween.IsRunning();

    private static void ResetHandHoverState()
    {
        _handHoverActive = false;
        _handHoverOffset = 0f;
        _handHoverFrom = 0f;
        _handHoverTo = 0f;
        _handHoverStartMs = 0;
    }

    private static bool IsHoveringCreature(Viewport? viewport)
    {
        if (NCombatRoom.Instance is { } room)
        {
            foreach (var creature in room.CreatureNodes)
            {
                if (GodotObject.IsInstanceValid(creature) && creature.IsInsideTree() && creature.IsFocused)
                    return true;
            }
        }

        for (Node? node = viewport?.GuiGetHoveredControl(); node is not null; node = node.GetParent())
        {
            if (node is NCreature { IsInteractable: true })
                return true;
        }

        return false;
    }

    internal static void Reset()
    {
        _raised = -1;
        _nextTick = 0;
        _turnReceded = false;
        _recedeOffset = 0f;
        _recedeFrom = 0f;
        _recedeTo = 0f;
        _recedeStartMs = 0;
        ResetHandHoverState();
        if (GodotObject.IsInstanceValid(_layer))
        {
            _layer!.Hide();
            _layer.QueueFree();
        }
        _layer = null;
        _ui = null;
        _nextClearance = 0;
        CultivateFanLayout.RestDrop = 0;
        _player = null;
        _slots = [];
        Crops.Clear();
        _failed = _trimFailed = false;
    }
}
