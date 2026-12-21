using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace Viridis.Selection;

/// <summary>One row of choices per open single-player menu. No run state lives here.</summary>
internal sealed class DeckSwitch
{
    private readonly NCharacterSelectScreen _screen;
    private readonly NCharacterSelectButton _slot;
    private readonly CharacterModel _main;
    private readonly NodePath _originalUp;
    private readonly HBoxContainer _row;
    private readonly (Button Button, CharacterModel Character)[] _choices;
    private bool _switching;

    internal DeckSwitch(NCharacterSelectScreen screen, NCharacterSelectButton slot,
        CharacterModel main, CharacterModel alternate, CharacterModel fusion)
    {
        _screen = screen;
        _slot = slot;
        _main = main;
        _originalUp = slot.FocusNeighborTop;

        // Align with the left edge of InfoPanel/VBoxContainer, one row above its title.
        // Keep the row outside the panel's slide tween and the portrait strip's clipping area.
        _row = new HBoxContainer
        {
            Name = "ViridisDeckSwitch",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -677, OffsetRight = -121, OffsetTop = -280, OffsetBottom = -226
        };
        _row.AddThemeConstantOverride("separation", 8);
        bool zh = LocManager.Instance?.Language?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true;
        var font = screen.GetNodeOrNull<RichTextLabel>("InfoPanel/VBoxContainer/Relic/Name/RichTextLabel")
            ?.GetThemeFont("normal_font");
        _choices =
        [
            (MakeButton("MainDeck", zh ? "A · 栽培" : "A · Cultivate", font,
                zh ? "初始牌组 11 张。栽培卡牌，通过收获积累收益。"
                   : "11 starting cards. Grow your garden and gain bonuses with each harvest."), main),
            (MakeButton("BDeck", zh ? "B · 姿态" : "B · Stances", font,
                zh ? "初始牌组 12 张，含「周表」。考子与反踩相互抵消，切换姿态。"
                   : "12 starting cards, including Weekly Schedule. Balance opposing stacks to switch stances."), alternate),
            (MakeButton("CDeck", zh ? "C · 融合" : "C · Fusion", font,
                zh ? "初始牌组 12 张，含「周表」。考子姿态收获加同接，黑子姿态枯萎加临时力量。"
                   : "12 starting cards, including Weekly Schedule. Harvest in Kaozi Stance to gain Viewers. Wither in Hater Stance for temporary Strength."), fusion)
        ];

        foreach (var choice in _choices)
            _row.AddChild(choice.Button);
        screen.AddChild(_row);
        screen.MoveChild(_row, screen.GetNode<Control>("InfoPanel").GetIndex() + 1);
        for (int i = 0; i < _choices.Length; i++)
            Connect(i);
    }

    private void Connect(int index)
    {
        var (button, character) = _choices[index];
        button.FocusNeighborLeft = _choices[Math.Max(index - 1, 0)].Button.GetPath();
        button.FocusNeighborRight = _choices[Math.Min(index + 1, _choices.Length - 1)].Button.GetPath();
        button.FocusNeighborTop = button.GetPath();
        button.FocusNeighborBottom = _slot.GetPath();
        button.Pressed += () => Choose(character);
        // Like the native portraits, directional navigation selects on focus. The game's
        // controller confirm action remains reserved for embarking with the chosen deck.
        button.FocusEntered += () =>
        {
            if (NControllerManager.Instance?.IsUsingDirectionalNavigation == true)
                Choose(character);
        };
    }

    internal void Refresh(NCharacterSelectButton selected)
    {
        if (selected != _slot || _slot.IsLocked || _screen.Lobby?.NetService.Type != NetGameType.Singleplayer)
        {
            Hide();
            return;
        }
        foreach (var (button, character) in _choices)
        {
            bool active = _slot.Character.Id == character.Id;
            button.SetPressedNoSignal(active);
            if (active)
                _slot.FocusNeighborTop = button.GetPath();
        }
        _row.Show();
    }

    private void Choose(CharacterModel target)
    {
        if (_switching || !_row.IsVisibleInTree() || !_slot.IsEnabled || !_slot.IsSelected
            || _screen.Lobby?.NetService.Type != NetGameType.Singleplayer || _screen.Lobby.LocalPlayer.isReady)
            return;
        var previous = _slot.Character;
        if (target.Id == previous.Id)
        {
            Refresh(_slot);
            return;
        }

        _switching = true;
        try
        {
            Reselect(target);
            Log.Info($"[Viridis] Singleplayer deck changed to {_screen.Lobby.LocalPlayer.character.Id}.");
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] Could not select {target.Id}; restoring {previous.Id}: {ex}");
            try
            {
                Reselect(previous);
            }
            catch (Exception restoreError)
            {
                Hide();
                Log.Error($"[Viridis] Could not restore character selection: {restoreError}");
            }
        }
        finally
        {
            _switching = false;
        }
    }

    private void Reselect(CharacterModel character)
    {
        SingleplayerSelector.Bind(_screen, _slot, character);
        _slot.Deselect(); // Select() ignores an already selected portrait.
        _slot.Select();
        if (_screen.Lobby.LocalPlayer.character.Id != character.Id)
            throw new InvalidOperationException("The lobby did not accept the new character.");
    }

    internal void Hide()
    {
        _row.Hide();
        _slot.FocusNeighborTop = _originalUp;
    }

    internal void Detach()
    {
        Hide();
        _screen.RemoveChild(_row);
        _row.QueueFree();
        if (_slot.Character.Id != _main.Id)
            SingleplayerSelector.Bind(_screen, _slot, _main);
    }

    private static Button MakeButton(string name, string title, Font? font, string hint)
    {
        var button = new Button
        {
            Name = name,
            Text = title,
            TooltipText = hint,
            ToggleMode = true,
            FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        if (font != null)
            button.AddThemeFontOverride("font", font);
        button.AddThemeFontSizeOverride("font_size", 23);
        button.AddThemeColorOverride("font_color", new Color("ebe6ce"));
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_focus_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", new Color("ffe8a5"));
        button.AddThemeColorOverride("font_hover_pressed_color", new Color("fff4cc"));
        button.AddThemeColorOverride("font_outline_color", new Color("101913ae"));
        button.AddThemeConstantOverride("outline_size", 3);
        button.AddThemeStyleboxOverride("normal", Frame("11231ff2", "778b7a", 1));
        button.AddThemeStyleboxOverride("hover", Frame("26473efc", "dacb96", 2));
        button.AddThemeStyleboxOverride("pressed", Frame("19604e", "ecc36c", 2));
        button.AddThemeStyleboxOverride("hover_pressed", Frame("20715a", "ffda86", 2));
        var focus = Frame("00000000", "fff4cc", 2);
        focus.ExpandMarginLeft = focus.ExpandMarginTop = focus.ExpandMarginRight = focus.ExpandMarginBottom = 3;
        button.AddThemeStyleboxOverride("focus", focus);
        return button;
    }

    private static StyleBoxFlat Frame(string fill, string edge, int width)
    {
        var frame = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(edge) };
        frame.SetBorderWidthAll(width);
        frame.SetCornerRadiusAll(9);
        return frame;
    }
}
