using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using Viridis.Characters;

namespace Viridis.Jirousu;

/// <summary>All coordinates are local to the combat VFX layer, including the bird's live takeoff point.</summary>
internal sealed class PunchFx : IDisposable
{
    internal const float Impact = .94f, End = 1.34f;
    private static ImageTexture? _sheet;
    private readonly LeafCompanion _bird;
    private readonly Node2D _root;
    private readonly Sprite2D _actor, _glow;
    private readonly Line2D _ring;
    private readonly Polygon2D _shadow;
    private readonly Sprite2D[] _flecks = new Sprite2D[18];
    private readonly Vector2 _origin, _land, _target;
    private readonly float _scale, _facing;
    private float _time;
    private bool _inForm;

    // Anchors are local to each sprite region. Follow the striking right fist,
    // leaving the opposite hand tucked against the chest throughout the hit.
    private readonly record struct Pose(Rect2 Region, Vector2 Pivot, float Size, Vector2 RightFist);
    private static readonly Pose[] Poses =
    [
        new(new(0, 0, 600, 639), new(324, 624), 1f, new(184, 357)),
        new(new(640, 0, 614, 639), new(275, 604), 1f, new(104, 358)),
        new(new(0, 640, 605, 614), new(277, 560), 1.01f, new(232, 263)),
        new(new(610, 640, 644, 614), new(320, 559), 1.065f, new(632, 217))
    ];

    internal static ImageTexture Sheet()
    {
        if (GodotObject.IsInstanceValid(_sheet)) return _sheet!;
        using var stream = typeof(PunchFx).Assembly.GetManifestResourceStream("Viridis.Jirousu.png")
            ?? throw new InvalidOperationException("Missing Jirousu art");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        using var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok || image.GetSize() != new Vector2I(1254, 1254))
            throw new InvalidOperationException("Unexpected Jirousu sprite atlas");
        image.FixAlphaEdges();
        image.GenerateMipmaps();
        return _sheet = ImageTexture.CreateFromImage(image);
    }

    internal static PunchFx? Start(Player player, Creature[] targets)
    {
        var room = NCombatRoom.Instance;
        if (room?.CombatVfxContainer is not { } container || room.GetCreatureNode(player.Creature) is not { } hero ||
            LeafCompanion.For(player) is not { } bird) return null;
        var enemy = targets.Select(c => room.GetCreatureNode(c)).Where(n => n != null)
            .MinBy(n => n!.VfxSpawnPosition.DistanceSquaredTo(hero.VfxSpawnPosition));
        if (enemy == null) return null;

        var layer = new Node2D { Name = "ViridisPunch" };
        container.AddChild(layer);
        try
        {
            Vector2 foot = layer.ToLocal(hero.GetBottomOfHitbox());
            float height = Mathf.Clamp(foot.Y - layer.ToLocal(hero.GetTopOfHitbox()).Y, 215, 345);
            return new PunchFx(layer, bird, foot, layer.ToLocal(enemy.VfxSpawnPosition), height);
        }
        catch (Exception e)
        {
            layer.QueueFree();
            Log.Warn($"[Viridis] Jirousu visuals unavailable: {e}");
            return null;
        }
    }

    private PunchFx(Node2D layer, LeafCompanion bird, Vector2 foot, Vector2 target, float height)
    {
        _root = layer;
        _bird = bird;
        _origin = layer.ToLocal(bird.FootPosition) + Vector2.Up * 20;
        _target = target;
        _facing = target.X >= foot.X ? 1 : -1;
        _scale = height / 615f;
        float distance = Math.Abs(target.X - foot.X);
        _land = foot + Vector2.Right * (_facing * Math.Min(height * .76f, distance * .34f));
        var circle = Enumerable.Range(0, 64).Select(i => Vector2.FromAngle(i * MathF.Tau / 64)).ToArray();
        _shadow = new Polygon2D { Polygon = circle, Color = new Color("160e0670") };
        layer.AddChild(_shadow);
        _glow = Mark(3);
        _ring = new Line2D { Points = circle, Closed = true, Antialiased = true };
        layer.AddChild(_ring);
        _actor = new Sprite2D
        {
            Texture = Sheet(), RegionEnabled = true, RegionFilterClipEnabled = true, Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
        };
        layer.AddChild(_actor);
        for (int i = 0; i < _flecks.Length; i++) _flecks[i] = Mark(i % 3 == 0 ? 2 : 0);
        Sample(0);
    }

    private Sprite2D Mark(int frame)
    {
        var sprite = new Sprite2D
        {
            Texture = LeafPollen.Atlas(), Hframes = 4, Vframes = 4, Frame = frame,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
        };
        _root.AddChild(sprite);
        return sprite;
    }

    internal async Task AdvanceTo(float stop)
    {
        if (!GodotObject.IsInstanceValid(_root) || !_root.IsInsideTree()) return;
        var tree = _root.GetTree();
        while (_time < stop && GodotObject.IsInstanceValid(_root) && _root.IsInsideTree())
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(_root) || !_root.IsInsideTree()) return;
            if (tree.Paused) continue;
            _time = Math.Min(stop, _time + Mathf.Clamp((float)_root.GetProcessDeltaTime(), .001f, .05f));
            Sample(_time);
        }
    }

    private static float Ease(float t) => Mathf.SmoothStep(0, 1, Mathf.Clamp(t, 0, 1));

    private void Sample(float t)
    {
        // Flash at the bird itself, then land, brace, accelerate and hit.
        if (t >= .095f && !_inForm)
        {
            _bird.SetTransformed(true);
            _inForm = true;
        }
        float reveal = Ease((t - .07f) / .24f);
        float rush = Mathf.Clamp((t - .71f) / (Impact - .71f), 0, 1);
        float fade = Ease((t - 1.13f) / (End - 1.13f));
        int key = t < .49f ? 0 : t < .71f ? 1 : t < .886f ? 2 : 3;
        var pose = Poses[key];
        var strike = Poses[3];
        var hitFoot = _target - (strike.RightFist - strike.Pivot) * new Vector2(_facing, 1) * (strike.Size * _scale);
        Vector2 pos = _origin.Lerp(_land, reveal);
        pos.Y -= 72 * MathF.Sin(reveal * MathF.PI);
        if (t >= .49f)
        {
            Vector2 brace = _land - Vector2.Right * (_facing * 26 * Ease((t - .49f) / .22f));
            pos = brace.Lerp(hitFoot, rush * rush * (2 - rush));
            pos.Y -= 32 * MathF.Sin(rush * MathF.PI);
        }
        _actor.RegionRect = pose.Region;
        _actor.Offset = -pose.Pivot;
        _actor.Position = pos;
        _actor.Scale = new Vector2(_facing, 1) * (pose.Size * _scale * (.14f + .86f * reveal));
        _actor.Modulate = new Color(1, 1, 1, Ease((t - .07f) / .07f) * (1 - fade));
        float ground = Ease((t - .18f) / .13f) * (1 - fade) * (1 - .55f * MathF.Sin(rush * MathF.PI));
        _shadow.Position = new Vector2(pos.X, Mathf.Lerp(_land.Y, hitFoot.Y, rush) - 3);
        _shadow.Scale = new Vector2(key == 3 ? 319 : 222, 24) * (_scale * ground);
        _shadow.Visible = ground > .01f;

        if (t < .49f)
            Burst(_origin, t / .49f, 165, new Color("e3ff85"));
        else if (t < Impact)
            Charge(pos + (pose.RightFist - pose.Pivot) * _actor.Scale, t, rush);
        else
            Burst(_target, (t - Impact) / (End - Impact), 213, new Color("ffda68"));
    }

    private void Burst(Vector2 center, float u, float radius, Color color)
    {
        float a = 1 - u;
        _ring.Position = _glow.Position = center;
        float extent = 12 + (1 - a * a) * radius;
        _ring.Scale = Vector2.One * extent;
        _ring.Width = (2 + 7 * a) / extent;
        _glow.Scale = Vector2.One * (2.8f + u);
        _glow.Modulate = new Color(color, a * a);
        _ring.Modulate = new Color(color, a * a);
        for (int i = 0; i < _flecks.Length; i++)
        {
            var s = _flecks[i];
            float angle = i * 2.4f;
            s.Position = center + Vector2.FromAngle(angle) * (radius * (1 - a * a) * (.62f + i % 5 * .10f))
                + Vector2.Down * (u * u * 48);
            s.Rotation = angle + 4 * u;
            s.Scale = Vector2.One * (.13f + .17f * a);
            s.Modulate = new Color(i % 3 == 0 ? Colors.White : color, 1 - u * u);
        }
    }

    private void Charge(Vector2 fist, float t, float rush)
    {
        float power = Ease((t - .49f) / .22f);
        _glow.Position = _ring.Position = fist;
        _glow.Scale = Vector2.One * (power * 1.7f);
        float radius = 54 - power * 39;
        _ring.Scale = Vector2.One * radius;
        _ring.Width = 2 / radius;
        _glow.Modulate = new Color("ffdf75", power);
        _ring.Modulate = new Color("fbeea4", (1 - rush) * power);
        // Keep speed streaks in the wake so neither forearm is obscured.
        var windUp = Poses[1];
        var trail = _actor.Position + (windUp.RightFist - windUp.Pivot) * new Vector2(_facing, 1) * _scale;
        for (int i = 0; i < _flecks.Length; i++)
        {
            var s = _flecks[i];
            Vector2 ray = Vector2.FromAngle(i * 2.4f + power);
            s.Position = trail + ray * (90 * (1 - power) + 16)
                + new Vector2(-_facing * rush * (50 + i % 6 * 45), rush * (i - 9) * 9);
            s.Rotation = ray.Angle() * (1 - rush) + .3f;
            s.Scale = new Vector2(.11f + .56f * rush, .13f - .06f * rush);
            s.Modulate = new Color(i % 3 == 0 ? "fff3bd" : "b2e661", power);
        }
    }

    internal void Hit(Creature[] targets)
    {
        try
        {
            VfxCmd.PlayOnCreatureCenters(targets, VfxCmd.heavyBluntPath);
            NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short);
            SfxCmd.PlayDamage(targets[0].Monster, targets[0].CurrentHp);
        }
        catch (Exception e) { Log.Warn($"[Viridis] Jirousu impact: {e.Message}"); }
    }

    public void Dispose()
    {
        _bird.SetTransformed(false);
        if (GodotObject.IsInstanceValid(_root)) _root.QueueFree();
    }
}
