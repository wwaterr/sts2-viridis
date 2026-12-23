using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;

namespace Viridis.Hype;

/// <summary>能量球右侧的同接与考子、反踩计数。</summary>
public static class HypeCounterUI
{
    private sealed record Counter(PanelContainer Panel, Label Label, StyleBoxFlat Style);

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
                Paint(_viewers, "cdeaa2", "121f0feb");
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
        var style = new StyleBoxFlat
        {
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7,
            ContentMarginLeft = 9, ContentMarginRight = 9,
            ContentMarginTop = 3, ContentMarginBottom = 3
        };
        panel.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", 20);
        label.AddThemeColorOverride("font_outline_color", new Color("0b0e0a"));
        label.AddThemeConstantOverride("outline_size", 3);
        panel.AddChild(label);
        stack.AddChild(panel);
        panel.MouseEntered += () => ShowTip(panel);
        panel.MouseExited += () => NHoverTipSet.Remove(panel);
        return new Counter(panel, label, style);
    }

    private static void Paint(Counter counter, string accent, string background)
    {
        counter.Style.BgColor = new Color(background);
        counter.Style.BorderColor = new Color(accent);
        counter.Label.AddThemeColorOverride("font_color", counter.Style.BorderColor);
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
        _viewers.Label.Text = $"{Title("VIEWER_COUNT")} {HypeSystem.GetAmount(player)}";
        _polarity.Label.Text = text;
        if (_sign == sign)
            return;

        var panel = _polarity.Panel;
        NHoverTipSet.Remove(panel);
        _sign = sign;
        panel.MouseFilter = sign == 0 ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
        if (sign > 0)
            Paint(_polarity, "ffdc55", "30230aed");
        else if (sign < 0)
            Paint(_polarity, "ff6868", "370f16ed");
        else
            Paint(_polarity, "91959980", "25282b80");
    }

    private static void ShowTip(Control owner)
    {
        try
        {
            CardKeyword keyword;
            if (owner == _viewers?.Panel)
                keyword = ViewerCountKeyword.Value;
            else if (_sign == 0)
                return;
            else
                keyword = _sign > 0 ? KaoziKeyword.Value : AntiStompKeyword.Value;
            NHoverTipSet.Remove(owner);
            var tipSet = NHoverTipSet.CreateAndShow(owner, HoverTipFactory.FromKeyword(keyword), HoverTipAlignment.Right);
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
