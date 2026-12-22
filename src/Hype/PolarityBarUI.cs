using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Viridis.Characters;

namespace Viridis.Hype;

/// <summary>
/// 角色血条正上方的「反踩 (-10) ← 0 → 考子 (+10)」四区段滑条。
/// 三条刻度线位于 -6 / 0 / +6，分别对应回撤点与中性点；±10 为溢流爆表点。
/// 紧贴 NHealthBar.HpBarContainer 正上方并与血条等宽等高；
/// 说明统一合入角色 Buff 悬停提示（Creature.HoverTips）。
/// </summary>
public static class PolarityBarUI
{
    private const float GapAboveHpBar = 6f;
    private const float FallbackWidth = 184f;
    private const float FallbackHeight = 15f;

    // 384x36 track texture has 8px horizontal & 5px vertical glow margin around the 368x26 hexagonal body
    private const float TrackTexW = 384f;
    private const float TrackTexH = 36f;
    private const float TrackInnerW = 368f;
    private const float TrackInnerH = 26f;
    private const float TrackPadX = 8f;
    private const float TrackPadY = 5f;
    private const float UsableTipPadRatio = 11f / TrackInnerW;

    private const string UiArtRoot = "res://Viridis/images/ui";

    private static Texture2D? _trackHater;
    private static Texture2D? _trackLurking;
    private static Texture2D? _trackKaozi;
    private static Texture2D? _thumbAngry;
    private static Texture2D? _thumbCalm;
    private static Texture2D? _thumbHappy;

    private static readonly Color KaoziTextColor = new("6be675");
    private static readonly Color AntiStompTextColor = new("ff5c5c");
    private static readonly Color CountOutlineColor = new("1e100a");

    private sealed class Holder
    {
        public required NCreatureStateDisplay Display;
        public required NHealthBar HealthBar;
        public required Player Player;
        public required Control Root;
        public required TextureRect Track;
        public required TextureRect Thumb;
        public required Label CountLabel;
        public float BarWidth = FallbackWidth;
        public float BarHeight = FallbackHeight;
        public float ThumbSize = 25f;
        public Tween? SlideTween;
        public bool Initialized;
    }

    private static readonly Dictionary<ulong, Holder> _holdersByDisplay = new();
    private static readonly Dictionary<ulong, Holder> _holdersByHealthBar = new();
    private static readonly Dictionary<Player, int> _pendingOverflow = new();

    /// <summary>标记一次溢流爆表（isKaozi=true 冲顶 +10，false 冲顶 -10），下次刷新播放冲顶→回弹动画。</summary>
    public static void NotifyOverflow(Player? player, bool isKaozi)
    {
        if (player is null)
            return;
        _pendingOverflow[player] = isKaozi ? 1 : -1;
    }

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
                ZIndex = 3,
                CustomMinimumSize = Vector2.Zero
            };

            var track = new TextureRect
            {
                Name = "SegmentedTrack",
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                CustomMinimumSize = Vector2.Zero,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = _trackLurking
            };
            root.AddChild(track);

            var thumb = new TextureRect
            {
                Name = "MascotThumb",
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = Vector2.Zero,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 2,
                Texture = _thumbCalm
            };
            root.AddChild(thumb);

            var countLabel = new Label
            {
                Name = "PolarityCountLabel",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ZIndex = 1,
                Visible = false
            };
            countLabel.AddThemeColorOverride("font_outline_color", CountOutlineColor);
            countLabel.AddThemeConstantOverride("outline_size", 3);
            thumb.AddChild(countLabel);

            healthBar.AddChild(root);

            var holder = new Holder
            {
                Display = display,
                HealthBar = healthBar,
                Player = player,
                Root = root,
                Track = track,
                Thumb = thumb,
                CountLabel = countLabel
            };
            _holdersByDisplay[displayId] = holder;
            _holdersByHealthBar[hbId] = holder;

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
            if (GodotObject.IsInstanceValid(h.Root))
                h.Root.QueueFree();
        }
        _holdersByDisplay.Clear();
        _holdersByHealthBar.Clear();
        _pendingOverflow.Clear();
    }

    public static bool ShouldShow(Player player)
        => player.Character is ViridisCharacter
            || HypeSystem.KaoziStacks(player) > 0
            || HypeSystem.AntiStompStacks(player) > 0;

    /// <summary>生成当前考子/反踩层数的原生悬浮提示，供 Creature.HoverTips 与角色 Buff 一同展示。</summary>
    public static IEnumerable<IHoverTip> BuildHoverTips(Player player)
    {
        int kaozi = HypeSystem.KaoziStacks(player);
        int anti = HypeSystem.AntiStompStacks(player);
        var tips = new List<IHoverTip>();

        if (kaozi == 0 && anti == 0)
        {
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_FUSION_BAR_NEUTRAL.title"),
                TipLoc("VIRIDIS_POLARITY_FUSION_BAR_NEUTRAL.description"),
                null!));
            return tips;
        }

        if (kaozi > 0)
        {
            var title = TipLoc("VIRIDIS_POLARITY_FUSION_BAR_KAOZI.title");
            title.Add("Amount", kaozi);
            var desc = TipLoc("VIRIDIS_POLARITY_FUSION_BAR_KAOZI.description");
            desc.Add("Amount", kaozi);
            tips.Add(new HoverTip(title, desc, null!));
        }

        if (anti > 0)
        {
            var title = TipLoc("VIRIDIS_POLARITY_FUSION_BAR_ANTI_STOMP.title");
            title.Add("Amount", anti);
            var desc = TipLoc("VIRIDIS_POLARITY_FUSION_BAR_ANTI_STOMP.description");
            desc.Add("Amount", anti);
            desc.Add("HalfViewer", HypeSystem.FormatHalf(anti));
            tips.Add(new HoverTip(title, desc, null!));
        }

        return tips;
    }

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

        h.Root.Position = new Vector2(barX, barY);
        h.Root.Size = new Vector2(barW, barH);

        float sx = barW / TrackInnerW;
        float sy = barH / TrackInnerH;
        h.Track.Position = new Vector2(-TrackPadX * sx, -TrackPadY * sy);
        h.Track.Size = new Vector2(TrackTexW * sx, TrackTexH * sy);

        h.Thumb.Size = new Vector2(h.ThumbSize, h.ThumbSize);
        h.Thumb.PivotOffset = new Vector2(h.ThumbSize * 0.5f, h.ThumbSize * 0.5f);

        int fontSize = Mathf.Clamp(Mathf.RoundToInt(h.ThumbSize * 0.62f), 14, 22);
        float labelW = Math.Max(36f, h.ThumbSize * 1.6f);
        float labelH = fontSize + 4f;
        h.CountLabel.AddThemeFontSizeOverride("font_size", fontSize);
        h.CountLabel.Position = new Vector2((h.ThumbSize - labelW) * 0.5f, -labelH + 2f);
        h.CountLabel.Size = new Vector2(labelW, labelH);
    }

    private static float ValueToLocalX(Holder h, float value)
    {
        float clamped = Math.Clamp(value, -HypeSystem.OverflowThreshold, HypeSystem.OverflowThreshold);
        float t = (clamped + HypeSystem.OverflowThreshold) / (HypeSystem.OverflowThreshold * 2f);
        float usablePad = h.BarWidth * UsableTipPadRatio;
        float usableW = Math.Max(1f, h.BarWidth - usablePad * 2f);
        return usablePad + t * usableW;
    }

    private static void UpdateThumbPosition(Holder h, bool animate)
    {
        int net = HypeSystem.NetPolarity(h.Player);
        float targetX = ValueToLocalX(h, net) - h.ThumbSize * 0.5f;
        float targetY = h.BarHeight * 0.5f - h.ThumbSize * 0.56f;

        int overflowDir = 0;
        if (_pendingOverflow.TryGetValue(h.Player, out int dir))
        {
            overflowDir = dir;
            _pendingOverflow.Remove(h.Player);
        }

        if (animate && h.Root.IsInsideTree())
        {
            if (h.SlideTween is not null && GodotObject.IsInstanceValid(h.SlideTween))
                h.SlideTween.Kill();

            h.Thumb.Position = new Vector2(h.Thumb.Position.X, targetY);
            h.Thumb.Scale = Vector2.One;
            h.SlideTween = h.Root.CreateTween();

            if (overflowDir != 0)
            {
                float edgeX = ValueToLocalX(h, overflowDir * HypeSystem.OverflowThreshold) - h.ThumbSize * 0.5f;
                var surge = h.SlideTween.SetParallel(true);
                surge.TweenProperty(h.Thumb, "position:x", edgeX, 0.09f)
                    .SetTrans(Tween.TransitionType.Cubic)
                    .SetEase(Tween.EaseType.Out);
                surge.TweenProperty(h.Thumb, "scale", new Vector2(1.20f, 1.20f), 0.09f)
                    .SetTrans(Tween.TransitionType.Cubic)
                    .SetEase(Tween.EaseType.Out);

                var rebound = h.SlideTween.Chain().SetParallel(true);
                rebound.TweenProperty(h.Thumb, "position:x", targetX, 0.18f)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.Out);
                rebound.TweenProperty(h.Thumb, "scale", Vector2.One, 0.18f)
                    .SetTrans(Tween.TransitionType.Cubic)
                    .SetEase(Tween.EaseType.Out);
            }
            else
            {
                h.SlideTween
                    .TweenProperty(h.Thumb, "position:x", targetX, 0.16f)
                    .SetTrans(Tween.TransitionType.Cubic)
                    .SetEase(Tween.EaseType.Out);
            }
        }
        else
        {
            h.Thumb.Scale = Vector2.One;
            h.Thumb.Position = new Vector2(targetX, targetY);
        }
    }

    private static void UpdateHolder(Holder h, bool animate)
    {
        int kaozi = HypeSystem.KaoziStacks(h.Player);
        int anti = HypeSystem.AntiStompStacks(h.Player);
        int net = HypeSystem.NetPolarity(h.Player);

        if (net > 0)
        {
            h.CountLabel.Text = net.ToString();
            h.CountLabel.AddThemeColorOverride("font_color", KaoziTextColor);
            h.CountLabel.Visible = true;
        }
        else if (net < 0)
        {
            h.CountLabel.Text = Math.Abs(net).ToString();
            h.CountLabel.AddThemeColorOverride("font_color", AntiStompTextColor);
            h.CountLabel.Visible = true;
        }
        else
        {
            h.CountLabel.Visible = false;
        }

        if (anti >= HypeSystem.ReboundPoint)
        {
            h.Track.Texture = _trackHater;
            h.Thumb.Texture = _thumbAngry;
        }
        else if (kaozi >= HypeSystem.ReboundPoint)
        {
            h.Track.Texture = _trackKaozi;
            h.Thumb.Texture = _thumbHappy;
        }
        else
        {
            h.Track.Texture = _trackLurking;
            h.Thumb.Texture = _thumbCalm;
        }

        UpdateThumbPosition(h, animate);
        h.Initialized = true;
    }

    private static LocString TipLoc(string key) => new("card_keywords", key);
}
