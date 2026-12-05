using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Viridis.Characters;

namespace Viridis.Hype;

/// <summary>
/// 角色血条正上方的「反踩 (-7) ← 黑听 (0) → 考子 (+7)」四区段姿态进度条。
/// 紧贴 NHealthBar.HpBarContainer 正上方并与血条等宽等高（避免遮挡下方人物名与 Buff 栏）；
/// 仅在 -3.5、0、+3.5 显示三条刻度，悬停注释固定锚定在角色右侧。
/// </summary>
public static class PolarityBarUI
{
    private const float GapAboveHpBar = 6f;
    private const float FallbackWidth = 184f;
    private const float FallbackHeight = 15f;
    private const float TooltipWidth = 340f;
    private const float TooltipGapX = 22f;
    private const float TooltipCardGap = 10f;

    private static readonly Color TipBgColor = new(0.075f, 0.095f, 0.120f, 0.96f);
    private static readonly Color TipBorderColor = new("d8b35a");
    private static readonly Color TipTitleColor = new("f4d47a");
    private static readonly Color TipBodyColor = new("f2efe8");
    private static readonly Color TipOutlineColor = new(0.04f, 0.05f, 0.06f, 0.95f);

    // 384x36 track texture has 8px horizontal & 5px vertical glow margin around the 368x26 hexagonal body
    private const float TrackTexW = 384f;
    private const float TrackTexH = 36f;
    private const float TrackInnerW = 368f;
    private const float TrackInnerH = 26f;
    private const float TrackPadX = 8f;
    private const float TrackPadY = 5f;

    private const string UiArtRoot = "res://Viridis/images/ui";

    private static Texture2D? _trackHater;
    private static Texture2D? _trackLurking;
    private static Texture2D? _trackKaozi;
    private static Texture2D? _thumbAngry;
    private static Texture2D? _thumbCalm;
    private static Texture2D? _thumbHappy;

    private sealed class Holder
    {
        public required NCreatureStateDisplay Display;
        public required NHealthBar HealthBar;
        public NPowerContainer? PowerContainer;
        public required Player Player;
        public required Control Root;
        public required Control Hitbox;
        public required TextureRect Track;
        public required TextureRect Thumb;
        public VBoxContainer? TooltipBox;
        public float BarWidth = FallbackWidth;
        public float BarHeight = FallbackHeight;
        public float ThumbSize = 25f;
        public Tween? SlideTween;
        public bool IsHovered;
        public bool Initialized;
    }

    private static readonly Dictionary<ulong, Holder> _holdersByDisplay = new();
    private static readonly Dictionary<ulong, Holder> _holdersByHealthBar = new();

    public static void Attach(
        NCreatureStateDisplay display,
        NHealthBar? healthBar,
        NPowerContainer? powerContainer,
        Creature? creature)
    {
        try
        {
            if (healthBar is null || creature?.IsPlayer != true || creature.Player is not { } player)
                return;

            if (!ShouldShow(player))
                return;

            ulong displayId = display.GetInstanceId();
            ulong hbId = healthBar.GetInstanceId();

            if (_holdersByDisplay.TryGetValue(displayId, out var existing) && GodotObject.IsInstanceValid(existing.Root))
            {
                existing.Player = player;
                existing.PowerContainer = powerContainer ?? existing.PowerContainer;
                _holdersByHealthBar[hbId] = existing;
                ApplyLayout(existing);
                UpdateHolder(existing, animate: false);
                return;
            }

            EnsureTextures();

            var root = new Control
            {
                Name = "ViridisPolarityBar",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ClipContents = false,
                ZIndex = 3
            };
            root.CustomMinimumSize = Vector2.Zero;

            // Generous hover hitbox covering both the bar and the protruding mascot pointer
            var hitbox = new Control
            {
                Name = "HoverHitbox",
                MouseFilter = Control.MouseFilterEnum.Stop,
                ZIndex = 4
            };
            root.AddChild(hitbox);

            // IMPORTANT: Set ExpandMode = IgnoreSize BEFORE assigning Texture or Size,
            // otherwise Godot 4 clamps Size to the texture's raw pixel dimensions!
            var track = new TextureRect
            {
                Name = "SegmentedTrack",
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                CustomMinimumSize = Vector2.Zero,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            track.Texture = _trackLurking;
            root.AddChild(track);

            var thumb = new TextureRect
            {
                Name = "MascotThumb",
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = Vector2.Zero,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 2
            };
            thumb.Texture = _thumbCalm;
            root.AddChild(thumb);

            // Mount inside NHealthBar so coordinates match HpBarContainer 1:1
            healthBar.AddChild(root);

            var holder = new Holder
            {
                Display = display,
                HealthBar = healthBar,
                PowerContainer = powerContainer,
                Player = player,
                Root = root,
                Hitbox = hitbox,
                Track = track,
                Thumb = thumb
            };
            _holdersByDisplay[displayId] = holder;
            _holdersByHealthBar[hbId] = holder;

            hitbox.MouseEntered += () =>
            {
                holder.IsHovered = true;
                ShowTip(holder);
            };
            hitbox.MouseExited += () =>
            {
                holder.IsHovered = false;
                HideTip(holder);
            };
            root.TreeExiting += () => HideTip(holder);

            if (healthBar.HpBarContainer is { } hpBox && GodotObject.IsInstanceValid(hpBox))
            {
                hpBox.ItemRectChanged += () =>
                {
                    if (!GodotObject.IsInstanceValid(holder.Root))
                        return;
                    ApplyLayout(holder);
                    UpdateThumbPosition(holder, animate: false);
                };
            }

            ApplyLayout(holder);
            UpdateHolder(holder, animate: false);
        }
        catch (Exception e)
        {
            Log.Error($"[Hype] PolarityBarUI.Attach failed: {e}");
        }
    }

    public static void Reposition(
        NCreatureStateDisplay display,
        NHealthBar? healthBar,
        NPowerContainer? powerContainer = null)
    {
        if (healthBar is null)
            return;

        if (!_holdersByDisplay.TryGetValue(display.GetInstanceId(), out var h) || !GodotObject.IsInstanceValid(h.Root))
            return;

        if (powerContainer is not null)
            h.PowerContainer = powerContainer;

        ApplyLayout(h);
        UpdateThumbPosition(h, animate: false);
    }

    public static void RepositionForHealthBar(NHealthBar healthBar)
    {
        if (!_holdersByHealthBar.TryGetValue(healthBar.GetInstanceId(), out var h) || !GodotObject.IsInstanceValid(h.Root))
            return;

        ApplyLayout(h);
        UpdateThumbPosition(h, animate: false);
    }

    public static void Refresh(Player? player)
    {
        if (player is null)
            return;

        foreach (var kv in _holdersByDisplay.ToList())
        {
            if (!GodotObject.IsInstanceValid(kv.Value.Root))
            {
                _holdersByDisplay.Remove(kv.Key);
                continue;
            }

            if (ReferenceEquals(kv.Value.Player, player))
            {
                ApplyLayout(kv.Value);
                UpdateHolder(kv.Value, animate: kv.Value.Initialized);
            }
        }
    }

    public static void Reset()
    {
        foreach (var h in _holdersByDisplay.Values)
        {
            HideTip(h);
            if (GodotObject.IsInstanceValid(h.Root))
                h.Root.QueueFree();
        }
        _holdersByDisplay.Clear();
        _holdersByHealthBar.Clear();
    }

    private static bool ShouldShow(Player player)
        => player.Character is ViridisCharacter
            || HypeSystem.KaoziStacks(player) > 0
            || HypeSystem.AntiStompStacks(player) > 0;

    private static void EnsureTextures()
    {
        _trackHater ??= GD.Load<Texture2D>($"{UiArtRoot}/polarity_track_hater.ctex");
        _trackLurking ??= GD.Load<Texture2D>($"{UiArtRoot}/polarity_track_lurking.ctex");
        _trackKaozi ??= GD.Load<Texture2D>($"{UiArtRoot}/polarity_track_kaozi.ctex");
        _thumbAngry ??= GD.Load<Texture2D>($"{UiArtRoot}/polarity_thumb_angry.ctex");
        _thumbCalm ??= GD.Load<Texture2D>($"{UiArtRoot}/polarity_thumb_calm.ctex");
        _thumbHappy ??= GD.Load<Texture2D>($"{UiArtRoot}/polarity_thumb_happy.ctex");
    }

    private static void ApplyLayout(Holder h)
    {
        var hpBox = h.HealthBar.HpBarContainer;
        float barX;
        float barY;
        float barW;
        float barH;

        if (hpBox is not null && GodotObject.IsInstanceValid(hpBox) && hpBox.Size.X > 10f && hpBox.Size.Y > 4f)
        {
            Vector2 hpLocalPos = ReferenceEquals(hpBox.GetParent(), h.HealthBar)
                ? hpBox.Position
                : (h.HealthBar.IsInsideTree() && hpBox.IsInsideTree()
                    ? h.HealthBar.GetGlobalTransformWithCanvas().AffineInverse() * hpBox.GlobalPosition
                    : hpBox.Position);

            barX = hpLocalPos.X;
            barW = hpBox.Size.X;
            barH = hpBox.Size.Y;
            barY = hpLocalPos.Y - barH - GapAboveHpBar;
        }
        else
        {
            barW = h.HealthBar.Size.X > 10f ? h.HealthBar.Size.X : FallbackWidth;
            barH = h.HealthBar.Size.Y > 4f ? h.HealthBar.Size.Y : FallbackHeight;
            barX = 0f;
            barY = -barH - GapAboveHpBar;
        }

        h.BarWidth = barW;
        h.BarHeight = barH;
        h.ThumbSize = MathF.Round(Math.Clamp(barH * 1.68f, 20f, 34f));

        // Position & size root to match HpBarContainer exactly, right ABOVE it
        h.Root.Position = new Vector2(barX, barY);
        h.Root.Size = new Vector2(barW, barH);

        // Generous hover hitbox covering the full bar + pointer protrusion
        float hitPadY = Math.Max(6f, (h.ThumbSize - barH) * 0.5f + 4f);
        h.Hitbox.Position = new Vector2(-4f, -hitPadY);
        h.Hitbox.Size = new Vector2(barW + 8f, barH + hitPadY * 2f);

        // Scale the 384x36 track texture so its 368x26 inner hexagonal body aligns pixel-for-pixel with (barW, barH)
        float sx = barW / TrackInnerW;
        float sy = barH / TrackInnerH;
        h.Track.Position = new Vector2(-TrackPadX * sx, -TrackPadY * sy);
        h.Track.Size = new Vector2(TrackTexW * sx, TrackTexH * sy);

        // Size pointer proportionally to bar height
        h.Thumb.Size = new Vector2(h.ThumbSize, h.ThumbSize);
    }

    private static float ValueToLocalX(Holder h, float value)
    {
        float clamped = Math.Clamp(value, -HypeSystem.MaxPolarityStacks, HypeSystem.MaxPolarityStacks);
        float t = (clamped + HypeSystem.MaxPolarityStacks) / (HypeSystem.MaxPolarityStacks * 2f);
        float usablePad = h.BarHeight * 0.42f;
        float usableW = Math.Max(1f, h.BarWidth - usablePad * 2f);
        return usablePad + t * usableW;
    }

    private static void UpdateThumbPosition(Holder h, bool animate)
    {
        int net = HypeSystem.NetPolarity(h.Player);
        float targetX = ValueToLocalX(h, net) - h.ThumbSize * 0.5f;
        float targetY = h.BarHeight * 0.5f - h.ThumbSize * 0.56f;

        if (animate && h.Root.IsInsideTree())
        {
            if (h.SlideTween is not null && GodotObject.IsInstanceValid(h.SlideTween))
                h.SlideTween.Kill();

            h.Thumb.Position = new Vector2(h.Thumb.Position.X, targetY);
            h.SlideTween = h.Root.CreateTween();
            h.SlideTween
                .TweenProperty(h.Thumb, "position:x", targetX, 0.16f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }
        else
        {
            h.Thumb.Position = new Vector2(targetX, targetY);
        }
    }

    private static void UpdateHolder(Holder h, bool animate)
    {
        var stance = HypeSystem.GetStance(h.Player);

        switch (stance)
        {
            case PolarityStance.Hater:
                h.Track.Texture = _trackHater;
                h.Thumb.Texture = _thumbAngry;
                break;

            case PolarityStance.Kaozi:
                h.Track.Texture = _trackKaozi;
                h.Thumb.Texture = _thumbHappy;
                break;

            default:
                h.Track.Texture = _trackLurking;
                h.Thumb.Texture = _thumbCalm;
                break;
        }

        UpdateThumbPosition(h, animate);
        h.Initialized = true;

        if (h.IsHovered)
            ShowTip(h);
    }

    private static void HideTip(Holder h)
    {
        if (h.TooltipBox is not null && GodotObject.IsInstanceValid(h.TooltipBox))
            h.TooltipBox.QueueFree();
        h.TooltipBox = null;
    }

    private static void ShowTip(Holder h)
    {
        try
        {
            HideTip(h);
            if (!h.Root.IsInsideTree())
                return;

            int kaozi = HypeSystem.KaoziStacks(h.Player);
            int anti = HypeSystem.AntiStompStacks(h.Player);
            int net = HypeSystem.NetPolarity(h.Player);
            var stance = HypeSystem.GetStance(h.Player);

            var entries = new List<(string Title, string Body)>();

            if (net == 0)
            {
                entries.Add((
                    TipLoc("VIRIDIS_POLARITY_BAR_LURKING_CALM.title").GetFormattedText(),
                    TipLoc("VIRIDIS_POLARITY_BAR_LURKING_CALM.description").GetFormattedText()));
            }
            else if (stance == PolarityStance.Kaozi)
            {
                entries.Add((
                    TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.title").GetFormattedText(),
                    TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.description").GetFormattedText()));

                var kaoziTitle = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.title");
                kaoziTitle.Add("Amount", kaozi);
                var kaoziDesc = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.description");
                kaoziDesc.Add("Amount", kaozi);
                entries.Add((kaoziTitle.GetFormattedText(), kaoziDesc.GetFormattedText()));
            }
            else if (stance == PolarityStance.Hater)
            {
                var haterDesc = TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.description");
                haterDesc.Add("Amount", anti);
                entries.Add((
                    TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.title").GetFormattedText(),
                    haterDesc.GetFormattedText()));

                var antiTitle = TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.title");
                antiTitle.Add("Amount", anti);
                entries.Add((
                    antiTitle.GetFormattedText(),
                    TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.description").GetFormattedText()));
            }
            else if (net > 0)
            {
                entries.Add((
                    TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.title").GetFormattedText(),
                    TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.description").GetFormattedText()));

                var kaoziTitle = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.title");
                kaoziTitle.Add("Amount", kaozi);
                var kaoziDesc = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.description");
                kaoziDesc.Add("Amount", kaozi);
                entries.Add((kaoziTitle.GetFormattedText(), kaoziDesc.GetFormattedText()));
            }
            else
            {
                entries.Add((
                    TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.title").GetFormattedText(),
                    TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.description").GetFormattedText()));

                var antiTitle = TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.title");
                antiTitle.Add("Amount", anti);
                entries.Add((
                    antiTitle.GetFormattedText(),
                    TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.description").GetFormattedText()));
            }

            // 看着像某种竹芋：处于黑听时，悬浮提示同时补充考子姿态与黑子姿态
            if (stance == PolarityStance.Lurking && HypeSystem.HasCalathea(h.Player))
            {
                entries.Add((
                    TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.title").GetFormattedText(),
                    TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.description").GetFormattedText()));

                var haterDesc = TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.description");
                haterDesc.Add("Amount", anti);
                entries.Add((
                    TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.title").GetFormattedText(),
                    haterDesc.GetFormattedText()));
            }

            // Mount on NCombatUi (or SceneTree Root) so text size & wrapping inherit full UI scale and are never cramped
            var host = FindCombatUi(h.Root.GetTree()) ?? (Node?)h.Root.GetTree()?.Root;
            if (host is null)
                return;

            var box = new VBoxContainer
            {
                Name = "ViridisPolarityTooltip",
                CustomMinimumSize = new Vector2(TooltipWidth, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 100
            };
            box.AddThemeConstantOverride("separation", (int)TooltipCardGap);

            foreach (var (title, body) in entries)
                box.AddChild(BuildTooltipCard(title, body));

            host.AddChild(box);
            h.TooltipBox = box;

            // Position cleanly on the RIGHT side of the character (at character lower-torso height)
            var rootRect = h.Root.GetGlobalRect();
            var vpSize = h.Root.GetViewportRect().Size;
            float estHeight = entries.Count * 108f;
            float tipX = rootRect.Position.X + rootRect.Size.X + TooltipGapX;
            if (tipX + TooltipWidth > vpSize.X - 20f)
                tipX = Math.Max(20f, rootRect.Position.X - TooltipWidth - TooltipGapX);
            float tipY = Math.Clamp(rootRect.Position.Y - estHeight * 0.72f, 36f, Math.Max(36f, vpSize.Y - estHeight - 36f));

            box.GlobalPosition = new Vector2(tipX, tipY);
        }
        catch (Exception e)
        {
            Log.Error($"[Hype] PolarityBarUI.ShowTip failed: {e.Message}");
        }
    }

    private static PanelContainer BuildTooltipCard(string title, string body)
    {
        var style = new StyleBoxFlat
        {
            BgColor = TipBgColor,
            BorderColor = TipBorderColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ShadowColor = new Color(0f, 0f, 0f, 0.55f),
            ShadowSize = 8
        };

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(TooltipWidth, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        panel.AddThemeStyleboxOverride("panel", style);

        var margin = new MarginContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        margin.AddThemeConstantOverride("margin_left", 16);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_right", 16);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        panel.AddChild(margin);

        var col = new VBoxContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        col.AddThemeConstantOverride("separation", 6);
        margin.AddChild(col);

        var titleLbl = new Label
        {
            Text = title,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleLbl.AddThemeFontSizeOverride("font_size", 21);
        titleLbl.AddThemeColorOverride("font_color", TipTitleColor);
        titleLbl.AddThemeColorOverride("font_outline_color", TipOutlineColor);
        titleLbl.AddThemeConstantOverride("outline_size", 3);
        col.AddChild(titleLbl);

        var bodyLbl = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(TooltipWidth - 36f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Text = FormatBbcode(body)
        };
        bodyLbl.AddThemeFontSizeOverride("normal_font_size", 17);
        bodyLbl.AddThemeColorOverride("default_color", TipBodyColor);
        bodyLbl.AddThemeColorOverride("font_outline_color", TipOutlineColor);
        bodyLbl.AddThemeConstantOverride("outline_size", 2);
        col.AddChild(bodyLbl);

        return panel;
    }

    private static string FormatBbcode(string raw)
        => raw
            .Replace("[gold]", "[color=#f4d47a]", StringComparison.Ordinal)
            .Replace("[/gold]", "[/color]", StringComparison.Ordinal);

    private static Node? FindCombatUi(SceneTree? tree)
    {
        if (tree is null)
            return null;

        var hand = NPlayerHand.Instance;
        Node? cursor = hand;
        while (cursor is not null)
        {
            if (cursor is NCombatUi ui)
                return ui;
            cursor = cursor.GetParent();
        }

        return null;
    }

    private static LocString TipLoc(string key) => new("card_keywords", key);
}
