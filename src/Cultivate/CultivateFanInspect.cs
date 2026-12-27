using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace Viridis.Cultivate;

internal static partial class CultivateFanUI
{
    private static int _raised = -1;
    private static Vector2 _lastViewport;
    private static Rect2 _destination;
    private static readonly Rect2 CardBody = new(-149, -210, 298, 420);

    internal static bool IsUiBlocked(Node? node)
    {
        if (node is not null && GodotObject.IsInstanceValid(node) && node.IsInsideTree() && node.GetTree()?.Paused == true)
            return true;
        if (NCapstoneContainer.Instance is { InUse: true })
            return true;
        if (NModalContainer.Instance is { OpenModal: not null })
            return true;
        if (NOverlayStack.Instance is { ScreenCount: > 0 })
            return true;
        return false;
    }

    // Sample the existing controls, never take focus or a mouse event from the game.
    private static bool Busy(Control layer)
    {
        if (IsUiBlocked(layer)) return true;
        if (!layer.IsVisibleInTree() || Input.IsMouseButtonPressed(MouseButton.Left)
            || Input.IsMouseButtonPressed(MouseButton.Right)) return true;
        if (NPlayerHand.Instance is { } hand && (hand.InCardPlay || hand.CurrentMode != NPlayerHand.Mode.Play))
            return true;
        for (Node? node = layer.GetViewport().GuiGetHoveredControl(); node != null; node = node.GetParent())
            if (node is NHandCardHolder or BaseButton or ScrollContainer) return true;
        return false;
    }

    private static int InspectAt(Vector2 point)
    {
        // Retain the original picking geometry as the card lifts. Check the fan
        // from front to back so sweeping across two adjacent tabs switches once.
        for (int i = _slots.Length - 1; i >= 0; --i)
        {
            var plant = _slots[i];
            if (plant.IsReady || !Crops.TryGetValue(plant, out var item)) continue;
            var local = item.RestInverse * point;
            if (item.Header.HasPoint(local) || CardBody.HasPoint(local)) return i;
        }
        if (_raised >= 0 && Crops.TryGetValue(_slots[_raised], out var active))
        {
            var local = active.Face.GetTransform().AffineInverse() * point;
            if (_destination.HasPoint(point) || new Rect2(-151, -237, 302, 450).HasPoint(local)) return _raised;
        }
        return -1;
    }

    private static void UpdateInspection(Control layer, Vector2 viewport, bool suppress)
    {
        int target = suppress ? -1 : InspectAt(layer.GetLocalMousePosition());
        bool blocked = suppress || (target >= 0 && Busy(layer));
        if (blocked) target = -1;
        if (target == _raised && (target < 0 || viewport == _lastViewport))
        {
            if (target >= 0 && _slots[target] is { Permanent: true } permanent
                && Crops[permanent].Stored != (permanent.StoredBlock, permanent.StoredDamage))
                ShowDetails(Crops[permanent], permanent);
            return;
        }
        LowerInspection(immediate: false);
        if (target < 0) return;

        var plant = _slots[target];
        var crop = Crops[plant];
        _raised = target;
        _lastViewport = viewport;
        crop.Face.ZIndex = 12;
        ArrangeHeader(crop.Face, 0, 274, plant.Permanent, true);
        crop.LastTime = -1;
        ShowDetails(crop, plant);

        // Match the playable cards in this row, independent of lower hand size.
        var focus = CultivateFanLayout.At(target, _slots.Length, focused: true);
        float scale = Math.Min(focus.Scale, Math.Max(0.1f, Math.Min((viewport.Y - 24) / 447f, (viewport.X - 16) / 300f)));
        float limit = Math.Max(0, viewport.X / 2 - scale * 150 - 8);
        float x = Math.Clamp(focus.Offset.X, -limit, limit);
        float lift = Math.Min(-focus.Offset.Y, viewport.Y - scale * 236 - 12);
        // A fast pointer may reach the raised card before its tween completes.
        _destination = new Rect2(x - 150 * scale, -lift - 236 * scale, 300 * scale, 447 * scale);
        SlideTo(crop, new Vector2(x, -lift), Vector2.One * scale, 0, .15);
    }

    private static void LowerInspection(bool immediate)
    {
        int index = _raised;
        _raised = -1;
        if (index < 0 || !Crops.TryGetValue(_slots[index], out var crop)) return;
        var face = crop.Face;
        var start = (face.Position, face.Scale, face.Rotation);
        crop.Details?.Hide();
        Arrange(face, index);
        crop.LastTime = -1;
        if (immediate) return;
        var end = (face.Position, face.Scale, face.Rotation);
        (face.Position, face.Scale, face.Rotation) = start;
        // Keep the descending card above resting neighbours and below the new focus.
        face.ZIndex = 1;
        SlideTo(crop, end.Position, end.Scale, end.Rotation, .19);
        crop.Slide!.Finished += () => face.ZIndex = 0;
    }

    private static void SlideTo(Crop crop, Vector2 end, Vector2 scale, float angle, double duration)
    {
        crop.Slide?.Kill();
        var tween = crop.Slide = crop.Face.CreateTween().SetParallel()
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(crop.Face, "position", end, duration);
        tween.TweenProperty(crop.Face, "scale", scale, duration);
        tween.TweenProperty(crop.Face, "rotation", angle, duration);
    }

    // Format a detached copy at the planted upgrade level, then keep only the
    // rendered text. Nothing is added to a pile, a run, or a combat registry.
    private static (string Cost, string Type, string Body, bool Dynamic) ReadCard(Planting plant, CardModel source)
    {
        var copy = source.ToMutable();
        // Use the branch's own polarity-aware preview variables on the detached card.
        bool calculated = copy.DynamicVars.Values.Any(v => v is CalculatedDamageVar or CalculatedBlockVar
            or Hype.KaoziGainVar or Hype.AntiStompGainVar or Hype.KaoziGainIntVar or Hype.AntiStompGainIntVar);
        if (calculated && _player != null) copy.Owner = _player;
        int levels = Math.Max(plant.UpgradeLevel, plant.Upgraded ? 1 : 0);
        for (int i = 0; i < levels && copy.IsUpgradable; ++i)
        {
            copy.UpgradeInternal(silent: true);
            copy.FinalizeUpgradeInternal();
        }
        if (plant.Permanent && copy is Cards.SmallPine)
        {
            copy.DynamicVars.Block.BaseValue = plant.StoredBlock;
            copy.DynamicVars.Damage.BaseValue = plant.StoredDamage;
        }
        if (calculated && _player != null)
            copy.UpdateDynamicVarPreview(CardPreviewMode.Normal, null, copy.DynamicVars);
        int amount = copy.EnergyCost.GetWithModifiers(CostModifiers.None);
        string cost = copy.EnergyCost.CostsX ? "X" : amount < 0 ? "" : amount.ToString();
        string text = copy.GetDescriptionForPile(PileType.None)
            .Replace("[img]res://images/packed/sprite_fonts/viridis_energy_icon.png[/img]",
                "[img=22x22]res://Viridis/images/ui/energy_icon_small.ctex[/img]");
        return (cost, copy.Type.ToLocString().GetFormattedText(), text, calculated || plant.Permanent);
    }

    private static void ShowDetails(Crop crop, Planting plant)
    {
        crop.Stored = (plant.StoredBlock, plant.StoredDamage);
        crop.Details?.Show();
        if (crop.Details != null && !crop.Recalculate) return;
        try
        {
            var source = ModelDb.GetByIdOrNull<CardModel>(plant.SourceId);
            if (source == null) return;
            var (cost, type, text, recalculate) = ReadCard(plant, source);
            crop.Recalculate = recalculate;
            if (crop.Details is { } cached)
            {
                FitBody(cached.GetNode<MegaRichTextLabel>("Description"), text);
                return;
            }
            var detail = new Control { Name = "Inspection", MouseFilter = Control.MouseFilterEnum.Ignore };
            crop.Details = detail;
            crop.Face.AddChild(detail);
            if (cost.Length != 0)
            {
                var energy = Picture(GD.Load<Texture2D>("res://Viridis/images/ui/energy_icon_small.ctex"),
                    new(-154, -143), new(63, 63));
                detail.AddChild(energy);
                var number = Caption("fffbea", 33);
                number.Name = "Energy";
                number.Text = cost;
                number.Position = energy.Position + new Vector2(0, -2);
                number.Size = energy.Size;
                detail.AddChild(number);
            }

            // The painted pot lip carries the type, with the dark glaze below for rules text.
            var kind = Caption("fff4cf", 23);
            kind.AddThemeColorOverride("font_outline_color", new Color("612811"));
            kind.AddThemeConstantOverride("outline_size", 4);
            kind.Position = new(-82, -2);
            kind.Size = new(164, 41);
            kind.Text = type;
            Fit(kind, 164, 23);
            detail.AddChild(kind);

            var body = new MegaRichTextLabel
            {
                Name = "Description", Position = new(-128, 44), Size = new(256, 145),
                AutoSizeEnabled = false, BbcodeEnabled = true, ScrollActive = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore,
                VerticalAlignment = VerticalAlignment.Center
            };
            body.AddThemeFontOverride("normal_font", crop.Title.GetThemeFont("font"));
            body.AddThemeColorOverride("default_color", new Color("fff5df"));
            body.AddThemeColorOverride("font_outline_color", new Color("061811"));
            body.AddThemeConstantOverride("outline_size", 3);
            body.AddThemeConstantOverride("line_separation", 0);
            detail.AddChild(body);
            FitBody(body, text);
        }
        catch (Exception ex)
        {
            // A third-party card may require unavailable combat data for its text.
            // Keep the enlarged portrait, name and countdown even in that case.
            Log.Warn($"[Cultivate] Card description unavailable for {plant.SourceId}: {ex.Message}");
        }
    }

    private static void FitBody(MegaRichTextLabel body, string text)
    {
        body.SetTextAutoSize("[center]" + text + "[/center]");
        for (int font = 23; font >= 11; --font)
        {
            body.AddThemeFontSizeOverride("normal_font_size", font);
            if (body.GetContentHeight() <= body.Size.Y) break;
        }
    }
}
