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
/// 角色血条正上方的「反踩 (-7) ← 黑听 (0) → 考子 (+7)」四区段姿态进度条。
/// 紧贴 NHealthBar.HpBarContainer 正上方并与血条等宽等高；
/// 姿态与考子/反踩注释统一合入角色 Buff 悬停提示（Creature.HoverTips），
/// 移入角色/血条/进度条任意位置均可自然显示。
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
        public required Player Player;
        public required Control Root;
        public required TextureRect Track;
        public required TextureRect Thumb;
        public float BarWidth = FallbackWidth;
        public float BarHeight = FallbackHeight;
        public float ThumbSize = 25f;
        public Tween? SlideTween;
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
                _holdersByHealthBar[hbId] = existing;
                ApplyLayout(existing);
                UpdateHolder(existing, animate: false);
                return;
            }

            EnsureTextures();

            // MouseFilter.Ignore lets character & HP-bar hover hitbox receive pointer events seamlessly
            var root = new Control
            {
                Name = "ViridisPolarityBar",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ClipContents = false,
                ZIndex = 3
            };
            root.CustomMinimumSize = Vector2.Zero;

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
                Player = player,
                Root = root,
                Track = track,
                Thumb = thumb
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
    }

    public static bool ShouldShow(Player player)
        => player.Character is ViridisCharacter
            || HypeSystem.KaoziStacks(player) > 0
            || HypeSystem.AntiStompStacks(player) > 0;

    /// <summary>生成当前姿态与考子/反踩层数的原生悬浮提示，供 Creature.HoverTips 与角色 Buff 一同展示。</summary>
    public static IEnumerable<IHoverTip> BuildHoverTips(Player player)
    {
        int kaozi = HypeSystem.KaoziStacks(player);
        int anti = HypeSystem.AntiStompStacks(player);
        int net = HypeSystem.NetPolarity(player);
        var stance = HypeSystem.GetStance(player);
        bool calatheaLurking = stance == PolarityStance.Lurking && HypeSystem.HasCalathea(player);

        var tips = new List<IHoverTip>();

        if (net == 0)
        {
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_BAR_LURKING_CALM.title"),
                TipLoc("VIRIDIS_POLARITY_BAR_LURKING_CALM.description"),
                null!));
        }
        else if (stance == PolarityStance.Kaozi)
        {
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.title"),
                TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.description"),
                null!));

            var kaoziTitle = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.title");
            kaoziTitle.Add("Amount", kaozi);
            var kaoziDesc = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.description");
            kaoziDesc.Add("Amount", kaozi);
            tips.Add(new HoverTip(kaoziTitle, kaoziDesc, null!));
        }
        else if (stance == PolarityStance.Hater)
        {
            var haterDesc = TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.description");
            haterDesc.Add("Amount", anti * HypeSystem.HaterStanceHitViewerPerStack);
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.title"),
                haterDesc,
                null!));

            var antiTitle = TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.title");
            antiTitle.Add("Amount", anti);
            var antiDesc = TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.description");
            antiDesc.Add("Amount", anti * HypeSystem.AntiStompVigorPerStack);
            tips.Add(new HoverTip(
                antiTitle,
                antiDesc,
                null!));
        }
        else if (net > 0)
        {
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.title"),
                TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.description"),
                null!));

            int shownKaozi = calatheaLurking ? Math.Max(4, kaozi) : kaozi;
            var kaoziTitle = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.title");
            kaoziTitle.Add("Amount", shownKaozi);
            var kaoziDesc = TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_LEVEL.description");
            kaoziDesc.Add("Amount", shownKaozi);
            tips.Add(new HoverTip(kaoziTitle, kaoziDesc, null!));
        }
        else
        {
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.title"),
                TipLoc("VIRIDIS_POLARITY_BAR_LURKING_STANCE.description"),
                null!));

            var antiTitle = TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.title");
            antiTitle.Add("Amount", anti);
            var antiDesc = TipLoc("VIRIDIS_POLARITY_BAR_ANTI_STOMP_LEVEL.description");
            antiDesc.Add("Amount", anti * HypeSystem.AntiStompVigorPerStack);
            tips.Add(new HoverTip(
                antiTitle,
                antiDesc,
                null!));
        }

        // 看着像某种竹芋：处于黑听姿态时，视为同时处于lv4考子姿态和lv4黑子姿态
        if (calatheaLurking)
        {
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.title"),
                TipLoc("VIRIDIS_POLARITY_BAR_KAOZI_STANCE.description"),
                null!));

            var haterDesc = TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.description");
            haterDesc.Add("Amount", HypeSystem.EffectiveAntiStompLevel(player) * HypeSystem.HaterStanceHitViewerPerStack);
            tips.Add(new HoverTip(
                TipLoc("VIRIDIS_POLARITY_BAR_HATER_STANCE.title"),
                haterDesc,
                null!));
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

        // Position & size root to match HpBarContainer exactly, right ABOVE it
        h.Root.Position = new Vector2(barX, barY);
        h.Root.Size = new Vector2(barW, barH);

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
    }

    private static LocString TipLoc(string key) => new("card_keywords", key);
}
