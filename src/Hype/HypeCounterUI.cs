using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Viridis.Config;

namespace Viridis.Hype;

/// <summary>能量球右侧的同接与考子、反踩计数。</summary>
public static class HypeCounterUI
{
    private sealed record Counter(PanelContainer Panel, TextureRect Icon, Label Label);

    private static VBoxContainer? _stack;
    private static Counter? _viewers;
    private static Counter? _polarity;
    private static Player? _player;
    private static int _sign;

    public static void Attach(NCombatUi ui, Player player)
    {
        try
        {
            var container = ui.EnergyCounterContainer;
            if (container is null)
                return;

            if (_stack is null || !GodotObject.IsInstanceValid(_stack) || _stack.GetParent() != container)
            {
                Reset();
                var stack = new VBoxContainer
                {
                    Name = "ViridisCounters",
                    Visible = false,
                    Position = new Vector2(116, 42),
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                stack.AddThemeConstantOverride("separation", 5);
                _stack = stack;
                _viewers = AddCounter(stack, "Viewers");
                _polarity = AddCounter(stack, "Polarity");
                Paint(_viewers, ViridisKeywordIcons.ViewerCount, "viewer_count", "e2f7ba", "173f34");
                container.AddChild(stack);
            }
            _player = player;
            Refresh(player);
        }
        catch (Exception e)
        {
            Log.Error($"[Hype] create counter UI failed: {e}");
        }
    }

    private static Counter AddCounter(VBoxContainer stack, string name)
    {
        var panel = new PanelContainer
        {
            Name = name,
            CustomMinimumSize = new Vector2(104, 40),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        var row = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        row.AddThemeConstantOverride("separation", 3);
        var icon = new TextureRect
        {
            Name = "KeywordIcon",
            CustomMinimumSize = new Vector2(28, 28),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        var label = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        const string serif = "res://fonts/zhs/SourceHanSerifSC-Bold.otf";
        if (LocManager.Instance.Language == "zhs" && ResourceLoader.Exists(serif) && GD.Load<Font>(serif) is { } font)
            label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", 19);
        label.AddThemeColorOverride("font_outline_color", new Color("140f0c"));
        label.AddThemeConstantOverride("outline_size", 3);
        row.AddChild(icon);
        row.AddChild(label);
        panel.AddChild(row);
        stack.AddChild(panel);
        panel.MouseEntered += () => ShowTip(panel);
        panel.MouseExited += () => NHoverTipSet.Remove(panel);
        return new Counter(panel, icon, label);
    }

    // Only the frame stretches for long translations and high counts.
    private static void Paint(Counter counter, string icon, string plate, string accent, string background)
    {
        counter.Icon.Texture = ViridisKeywordIcons.Load(icon);
        counter.Icon.Visible = counter.Icon.Texture is not null;

        StyleBox style;
        if (ViridisKeywordIcons.Load($"res://Viridis/images/ui/status_{plate}.ctex") is { } border)
        {
            style = new StyleBoxTexture
            {
                Texture = border,
                TextureMarginLeft = 12, TextureMarginRight = 12,
                TextureMarginTop = 9, TextureMarginBottom = 9
            };
        }
        else
        {
            style = new StyleBoxFlat
            {
                BgColor = new Color(background), BorderColor = new Color(accent),
                BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
                CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7,
                CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7
            };
        }
        style.ContentMarginLeft = 7;
        style.ContentMarginRight = 8;
        style.ContentMarginTop = style.ContentMarginBottom = 5;
        counter.Panel.AddThemeStyleboxOverride("panel", style);
        counter.Label.AddThemeColorOverride("font_color", new Color(accent));
    }

    private static void SetText(Counter counter, string text)
    {
        if (counter.Label.Text == text)
            return;
        counter.Label.Text = text;
        // Keep the full number and allow the panel to grow for unusually long totals.
        int size = text.Length > 10 ? 16 : text.Length > 7 ? 17 : 19;
        counter.Label.AddThemeFontSizeOverride("font_size", size);
    }

    internal static (int Sign, string Text) Status(int kaozi, int anti, string yellow, string red)
    {
        int net = Math.Max(0, kaozi) - Math.Max(0, anti);
        if (net == 0)
            return (0, string.Empty);
        var title = net > 0 ? yellow : red;
        return (Math.Sign(net), $"{title} {Math.Abs(net)}");
    }

    private static string Title(string keyword)
        => new LocString("card_keywords", $"VIRIDIS_KEYWORD_FUSION_{keyword}.title").GetFormattedText();

    public static void Refresh(Player? player)
    {
        if (!ReferenceEquals(player, _player) || _stack is null || !GodotObject.IsInstanceValid(_stack)
            || _viewers is null || _polarity is null)
            return;

        HypeCardPreview.RefreshIfPolarityChanged(player);

        var (sign, text) = Status(HypeSystem.KaoziStacks(player), HypeSystem.AntiStompStacks(player),
            Title("KAOZI"), Title("ANTI_STOMP"));
        _stack.Visible = sign != 0 || HypeSystem.ShouldShow(player);
        SetText(_viewers, $"{Title("VIEWER_COUNT")} {HypeSystem.GetAmount(player)}");
        SetText(_polarity, text);
        if (_sign == sign)
            return;

        var panel = _polarity.Panel;
        NHoverTipSet.Remove(panel);
        _sign = sign;
        panel.MouseFilter = sign == 0 ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        panel.Visible = sign != 0;
        if (sign > 0)
            Paint(_polarity, ViridisKeywordIcons.Kaozi, "kaozi", "ffe68d", "4b331e");
        else if (sign < 0)
            Paint(_polarity, ViridisKeywordIcons.AntiStomp, "anti_stomp", "ffa18a", "4e1d29");
    }

    private static void ShowTip(Control owner)
    {
        try
        {
            IHoverTip tip;
            if (owner == _viewers?.Panel)
                tip = HoverTipFactory.FromKeyword(ViewerCountKeyword.Value);
            else if (_sign == 0)
                return;
            else
            {
                string kw = _sign > 0 ? "KAOZI" : "ANTI_STOMP";
                string descKey = ViridisSettings.IsFullHypeMode
                    ? $"VIRIDIS_KEYWORD_FUSION_{kw}.description"
                    : $"VIRIDIS_KEYWORD_FUSION_{kw}.simpleDescription";
                string iconPath = _sign > 0 ? ViridisKeywordIcons.Kaozi : ViridisKeywordIcons.AntiStomp;
                tip = new HoverTip(
                    new LocString("card_keywords", $"VIRIDIS_KEYWORD_FUSION_{kw}.title"),
                    new LocString("card_keywords", descKey),
                    ViridisKeywordIcons.Load(iconPath));
            }
            NHoverTipSet.Remove(owner);
            var tipSet = NHoverTipSet.CreateAndShow(owner, tip, HoverTipAlignment.Right);
            if (tipSet is not null && owner.IsInsideTree())
                tipSet.SetAlignment(owner.GetGlobalRect(), HoverTipAlignment.Right);
        }
        catch (Exception e)
        {
            Log.Error($"[Hype] show counter tip failed: {e}");
        }
    }

    public static void Reset()
    {
        try
        {
            if (_stack is not null && GodotObject.IsInstanceValid(_stack))
            {
                if (_viewers is not null && GodotObject.IsInstanceValid(_viewers.Panel))
                    NHoverTipSet.Remove(_viewers.Panel);
                if (_polarity is not null && GodotObject.IsInstanceValid(_polarity.Panel))
                    NHoverTipSet.Remove(_polarity.Panel);
                _stack.QueueFree();
            }
        }
        finally
        {
            _stack = null;
            _viewers = _polarity = null;
            _player = null;
            _sign = int.MinValue;
            HypeCardPreview.Reset();
        }
    }
}
