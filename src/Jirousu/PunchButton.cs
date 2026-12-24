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
using Viridis.Cultivate;

namespace Viridis.Jirousu;

/// <summary>A small, mouse-only easter egg on the left edge of combat.</summary>
internal static class PunchButton
{
    private static Button? _button;

    internal static void Attach(NCombatUi ui, CombatState state, Player player)
    {
        Reset();
        if (player.Character is not ViridisCharacter || state.Players.Count != 1 ||
            RunManager.Instance.NetService?.Type != NetGameType.Singleplayer)
            return;

        try
        {
            var button = CreateBadge();
            _button = button;
            button.TooltipText = new LocString("card_keywords", "VIRIDIS_JIROUSU_PUNCH.tooltip").GetFormattedText();
            bool Ready()
            {
                var run = RunManager.Instance;
                return _button == button && ui.IsVisibleInTree() && PunchAction.CanStart(player, state)
                    && !run.ActionExecutor.IsPaused && !run.ActionExecutor.IsRunning && run.ActionQueueSet.IsEmpty
                    && ui.Hand is { CurrentMode: NPlayerHand.Mode.Play, InCardPlay: false }
                    && !ReadyHandUI.InCardPlay && !NTargetManager.Instance.IsInSelection
                    && NOverlayStack.Instance is not { ScreenCount: > 0 } && NModalContainer.Instance?.OpenModal == null
                    && LeafCompanion.For(player) != null;
            }
            void Refresh()
            {
                button.Disabled = !Ready();
                button.MouseFilter = button.Disabled ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
                button.Modulate = button.Disabled ? new Color("afa99991") : Colors.White;
            }
            button.Pressed += () =>
            {
                // Recheck on release, including clicks held across a turn change.
                if (!Ready()) return;
                button.Disabled = true;
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new PunchAction(player, state));
            };
            var clock = new Godot.Timer { WaitTime = .10, Autostart = true };
            clock.Timeout += Refresh;
            button.AddChild(clock);
            ui.AddChild(button);
            Refresh();
        }
        catch (Exception ex)
        {
            Reset();
            Log.Error($"[Viridis] Jirousu button unavailable: {ex}");
        }
    }

    internal static Button CreateBadge()
    {
        var button = new Button
        {
            Name = "ViridisJirousu", FocusMode = Control.FocusModeEnum.None,
            AnchorTop = .58f, AnchorBottom = .58f,
            OffsetLeft = 6, OffsetRight = 56, OffsetTop = 69, OffsetBottom = 119,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            Disabled = true, ZIndex = 12
        };
        void Rim(string state, string gold, string fill)
        {
            var box = new StyleBoxFlat
            {
                BgColor = new Color(fill), BorderColor = new Color(gold),
                ShadowColor = new Color("180d09a6"), ShadowSize = 3, ShadowOffset = new Vector2(0, 2),
                CornerDetail = 12
            };
            box.SetCornerRadiusAll(25);
            box.SetBorderWidthAll(2);
            box.SetContentMarginAll(0);
            button.AddThemeStyleboxOverride(state, box);
        }
        Rim("normal", "d1a75c", "2d3828");
        Rim("hover", "fff1a8", "697932");
        Rim("pressed", "ffd262", "8c502c");
        Rim("disabled", "968768", "2b3023");
        button.AddChild(new TextureRect
        {
            // Set sizing before assigning the atlas or Godot clamps the icon
            // to the 198px source region, even after the button is parented.
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new AtlasTexture { Atlas = PunchFx.Sheet(), Region = new Rect2(223, 4, 198, 174), FilterClip = true },
            Position = new Vector2(3, 4), Size = new Vector2(44, 39),
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        return button;
    }

    internal static void Reset()
    {
        if (GodotObject.IsInstanceValid(_button))
        {
            _button!.Hide();
            _button.QueueFree();
        }
        _button = null;
    }
}
