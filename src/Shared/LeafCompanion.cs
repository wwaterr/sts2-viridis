using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using System.Runtime.CompilerServices;
using Viridis.Hype;

namespace Viridis.Characters;

/// <summary>
/// One visual-only leaf chick per combat body. Its position and Spine tracks all
/// advance from the same native skeleton clock, independent of the actor's queued
/// gestures and track changes. Coordinates below use the unscaled combat art.
/// </summary>
internal sealed class LeafCompanion
{
    private const string ScenePath = "res://Viridis/characters/viridis/companion/companion.tscn";
    private const string NodeName = "ViridisLeafCompanion";
    private const float Cycle = 900f;
    internal const float Magnification = 1.40f;
    private static readonly Vector2 Origin = new(320, 604);
    private static readonly StringName Clock = new("get_time");
    private static readonly StringName TrackTime = new("set_track_time");
    private static readonly StringName TimeScale = new("set_time_scale");
    private static readonly StringName Tick = new("update_skeleton");
    private static readonly ConditionalWeakTable<Creature, WeakReference<LeafCompanion>> Active = new();

    private readonly Creature _owner;
    private readonly Node2D _body, _layer, _chick;
    private readonly Polygon2D _shadow;
    private readonly LeafPollen _pollen;
    private readonly GodotObject _skeleton, _state, _turn;
    private GodotObject? _wings;
    private float _lastTime, _phase, _clock, _age, _returnTime, _checkIn;
    private float _cheer, _nod, _dive, _startle, _tempo = 1f, _tilt, _lift;
    private string _motion = "", _face = "", _mood = "";
    private Flight _flight;
    private Flight _afterPass;
    private Pose _pose, _from;
    private bool _right, _transformed;

    private enum Flight { Free, Strike, Brace, Reach, Hurt, Tired, Down }
    private readonly record struct Pose(float X, float Y, float Look, float Size, float Bank, bool Back);
    private readonly record struct Key(float Time, float X, float Y, float Look, float Size, float Bank);

    // X and Y are the foot anchor, not the centre. The facing track rotates the
    // beak through a frontal view as the bird changes direction. Bank in degrees.
    private static readonly Key[] Loop =
    [
        new(0,   469, 252, .18f, 1.00f,  1),
        new(36,  485, 241, .23f, 1.02f,  4),
        new(76,  473, 260, .09f,  .98f, -3),
        new(105, 450, 253, .04f,  .95f, -4),
        new(137, 380, 283, .02f,  .89f, -8),
        new(168, 250, 273, .04f,  .86f,  2),
        new(198, 174, 233, .09f,  .93f,  6),
        new(218, 151, 225, .46f,  .97f,  1),
        new(238, 148, 238, .81f,  .99f, -4),
        new(268, 121, 280, .56f, 1.00f, -2),
        new(298, 101, 355, .24f, 1.00f, -8),
        new(336, 119, 445, .80f, 1.01f,  5),
        new(361, 122, 501, .70f, 1.01f,  0),
        new(381, 116, 575, .21f, 1.00f,  4),
        new(390, 115, 604, .18f, 1.00f,  0),
        new(419, 115, 604, .10f, 1.00f,  0),
        new(453, 115, 604, .07f, 1.00f,  0),
        new(469, 115, 604, .47f, 1.00f,  0),
        new(482, 115, 604, .92f, 1.00f,  0),
        new(534, 115, 604, .85f, 1.00f,  0),
        new(570, 115, 604, .93f, 1.00f,  0),
        new(582, 118, 560, .97f, 1.02f, -9),
        new(614, 140, 477, .97f, 1.04f, -7),
        // Keep the taller crown below the fingertips as it crosses the knees.
        new(643, 190, 483, .95f, 1.05f, -2),
        new(680, 295, 493, .96f, 1.06f,  0),
        new(716, 415, 502, .94f, 1.06f,  2),
        new(752, 498, 506, .89f, 1.05f, -7),
        new(784, 522, 375, .81f, 1.04f, -9),
        new(811, 520, 298, .54f, 1.02f, -5),
        new(845, 487, 265, .21f, 1.00f,  4),
        new(874, 461, 244, .12f,  .99f, -2),
        new(Cycle,469,252, .18f, 1.00f,  1)
    ];

    internal static LeafCompanion? Attach(GodotObject sprite, Creature owner)
    {
        if (sprite is not Node2D body || owner.Player is null || body.GetParent() == null)
            return null;
        if (Active.TryGetValue(owner, out var previous) &&
            previous.TryGetTarget(out var existing) && GodotObject.IsInstanceValid(existing._chick) &&
            existing._body == body)
            return existing;

        var art = GD.Load<PackedScene>(ScenePath);
        if (art is null) return null;
        var companion = new LeafCompanion(body, owner, art);
        Active.AddOrUpdate(owner, new(companion));
        return companion;
    }

    // Guard against a power changing before the room exists, after its visual
    // was released, or on a non-Viridis player who borrowed a Viridis card.
    internal static LeafCompanion? For(Player player)
    {
        return player.Creature is { } owner && Active.TryGetValue(owner, out var weak)
            && weak.TryGetTarget(out var bird) && GodotObject.IsInstanceValid(bird._chick)
            && bird._chick.IsInsideTree() && bird._flight != Flight.Down ? bird : null;
    }

    internal static void Refresh(Player player) { if (For(player) is { } bird) bird._checkIn = 0f; }
    internal static void Nod(Player player) { if (For(player) is { } bird) bird._nod = .48f; }
    internal static void Dive(Player player) { if (For(player) is { } bird) bird._dive = .67f; }
    internal static void Cheer(Player player) { if (For(player) is { _cheer: <= 0f } bird) bird._cheer = .65f; }

    // Let the Spine tracks keep advancing while the alternate form is on screen.
    internal Vector2 FootPosition => _chick.GlobalPosition;

    internal void SetTransformed(bool active)
    {
        _transformed = active;
        if (GodotObject.IsInstanceValid(_layer) && GodotObject.IsInstanceValid(_body))
            _layer.Visible = _body.Visible && !active;
    }

    private LeafCompanion(Node2D body, Creature owner, PackedScene art)
    {
        _owner = owner;
        _body = body;
        _layer = new Node2D { Name = "ViridisLeafLayer" };
        _chick = art.Instantiate<Node2D>();
        _chick.Name = NodeName;
        _chick.Call("set_update_mode", 2);
        _shadow = new Polygon2D { Name = "ViridisLeafShadow", ShowBehindParent = true };
        Vector2[] shadow = new Vector2[28];
        for (int i = 0; i < shadow.Length; ++i)
        {
            float a = i * MathF.Tau / shadow.Length;
            shadow[i] = new Vector2(18 * MathF.Cos(a), 3.4f * MathF.Sin(a));
        }
        _shadow.Polygon = shadow;
        // Spine owns and reorders the mesh children beneath the main sprite.
        // Keep this sibling at the same canvas depth as the actor so the back
        // arc is not lost behind the floor, and never touch any of its hit boxes.
        _layer.AddChild(_shadow);
        _pollen = new LeafPollen(body.GetParent(), _layer);
        _layer.AddChild(_chick);
        body.GetParent().AddChild(_layer);
        body.TreeExited += Drop;
        _state = _chick.Call("get_animation_state").AsGodotObject()!;
        _turn = Track("turn", 2, false, 0f);
        _turn.Call(TimeScale, 0f);
        _skeleton = body.Call("get_skeleton").AsGodotObject()!;
        _lastTime = _skeleton.Call(Clock).AsSingle();
        _pose = _from = Route(0f);
        body.Connect("world_transforms_changed", Callable.From<GodotObject>(Sample));
        Sample(body);
    }

    private void Drop()
    {
        // A whole visual tree may be temporarily moved to another room.
        // Only dispose separately if the body itself is replaced.
        if (GodotObject.IsInstanceValid(_layer) && !_layer.IsQueuedForDeletion()
            && _layer.GetParent() != _body.GetParent())
        {
            _pollen.Remove();
            _layer.QueueFree();
        }
    }

    private GodotObject Track(string name, int layer, bool loop, float mix)
    {
        var entry = _state.Call("set_animation", name, loop, layer).AsGodotObject()!;
        entry.Call("set_mix_duration", mix);
        return entry;
    }

    internal void Follow(string animation)
    {
        Flight next = animation switch
        {
            "attack" => Flight.Strike,
            "defend" => Flight.Brace,
            "cast" or "cultivate" or "harvest" => Flight.Reach,
            "hurt" => Flight.Hurt,
            "low_health_loop" => Flight.Tired,
            "die" => Flight.Down,
            _ => Flight.Free,
        };
        if (next == Flight.Hurt) _startle = .47f;
        // Keep all four foot contacts and finish crossing in front of the shorts.
        // A new card can still change the expression or call a hit reaction.
        // If the shovel comes down in mid-pass, retreat low along that same arc.
        bool nearArc = _phase is > 323f and < 775f;
        bool hopping = _phase is > 343f and < 616f;
        if (_flight == Flight.Free && nearArc && next != Flight.Down && (next != Flight.Strike || hopping))
        {
            _afterPass = next;
            return;
        }
        Change(next);
    }

    private void Change(Flight next)
    {
        _afterPass = Flight.Free;
        if (_flight == next) return;
        if (_flight == Flight.Down)
        {
            _phase = 0;
            _checkIn = 0;
        }
        _from = _pose with { Back = _layer.ShowBehindParent };
        _right = _from.X >= 318f;
        _age = 0;
        float gap = 0;
        if (next == Flight.Free)
        {
            var route = Route(_phase);
            gap = new Vector2(_from.X - route.X, _from.Y - route.Y).Length();
        }
        _returnTime = Math.Clamp(gap / 315f, .32f, 1.3f);
        _flight = next;
        if (next == Flight.Down)
        {
            _startle = _nod = _cheer = _dive = 0;
            _checkIn = 0f;
        }
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
    private static float Ease(float s)
    {
        float t = Math.Clamp(s, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    // A harmonic tangent keeps adjacent arcs smooth while protecting extrema,
    // especially the stationary foot contact across the two jumps.
    private static float Tangent(float a, float b)
        => a * b <= 0 ? 0 : 2f * a * b / (a + b);

    private static Pose Route(float frame)
    {
        int i = 0;
        while (i < Loop.Length - 2 && frame > Loop[i + 1].Time) ++i;
        Key a = Loop[(i > 0 ? i : Loop.Length - 1) - 1], b = Loop[i], c = Loop[i + 1];
        Key d = Loop[i + 2 < Loop.Length ? i + 2 : 1];
        float left = b.Time - a.Time, span = c.Time - b.Time, right = d.Time - c.Time;
        if (left < 0) left += Cycle;
        if (right < 0) right += Cycle;
        float t = (frame - b.Time) / span;
        float Spline(float p, float q, float r, float s)
        {
            float slope = (r - q) / span;
            float v0 = Tangent((q - p) / left, slope) * span;
            float v1 = Tangent(slope, (s - r) / right) * span;
            return Lerp(q, r, Ease(t)) + t * (1f - t) * (v0 * (1f - t) - v1 * t);
        }
        float x = Spline(a.X, b.X, c.X, d.X);
        float y = Spline(a.Y, b.Y, c.Y, d.Y);
        if (frame is >= 420f and <= 525f)
        {
            bool first = frame < 483;
            float u = Math.Clamp((frame - (first ? 427f : 490f)) / 26, 0, 1);
            x = first ? Lerp(115, 76, u) : Lerp(76, 115, u);
            y -= (first ? 41 : 30) * 4 * u * (1 - u);
        }
        return new(x, y, Spline(a.Look, b.Look, c.Look, d.Look),
            Spline(a.Size, b.Size, c.Size, d.Size), Spline(a.Bank, b.Bank, c.Bank, d.Bank),
            frame < 323f || frame > 770f);
    }

    private static Pose Blend(Pose a, Pose b, float t)
        => new(Lerp(a.X, b.X, t), Lerp(a.Y, b.Y, t), Lerp(a.Look, b.Look, t),
            Lerp(a.Size, b.Size, t), Lerp(a.Bank, b.Bank, t), t < .5f ? a.Back : b.Back);

    private Pose Guide(float dt, out string clip, out float frame)
    {
        frame = -1;
        clip = "fly";
        if (_flight == Flight.Free)
        {
            if (_age < _returnTime)
            {
                float t = Ease(_age / _returnTime);
                var to = Route(_phase);
                var p = Blend(_from, to, t);
                if (_from.Y > 589 && _age < .25f)
                {
                    clip = "lift";
                    frame = _age * 60f;
                    if (frame < 6f) return _from;
                }
                if (_from is { X: < 174, Y: > 385 } && to.X > 196 && to.Y < 355)
                {
                    // Swing outside the tool hand before rejoining the far arc.
                    Vector2 start = new(_from.X, _from.Y);
                    Vector2 tip = new(to.X, to.Y);
                    var q = start.BezierInterpolate(new(58, 202), new(to.X - 150, to.Y - 54), tip, t);
                    p = p with { X = q.X, Y = q.Y };
                }
                return p with { Back = to.Back };
            }

            _phase = (_phase + dt * 60f) % Cycle;
            if (_afterPass != Flight.Free && _phase >= 775f)
            {
                Change(_afterPass);
                return _pose;
            }
            float f = _phase;
            if (f is >= 381 and < 579)
            {
                (clip, frame) = f switch
                {
                    < 396 => ("land", f - 381),
                    < 420 => ("perch", -1f),
                    < 462 => ("hop", f - 420),
                    < 483 => ("perch", -1f),
                    < 525 => ("hop", f - 483),
                    < 564 => ("perch", -1f),
                    _ => ("lift", f - 564),
                };
            }
            else if (f is >= 118 and < 165 or >= 263 and < 315 or >= 351 and < 370 or >= 641 and < 703)
                clip = "glide";
            return Route(f);
        }

        if (_flight == Flight.Down)
        {
            // Tuck behind the collapsing body. Wait past the shovel's landing
            // before settling on the clear side of the face, then stay there.
            if (_age < 1.58f)
            {
                if (_from.Y > 589f && _age < .25f)
                {
                    clip = "lift";
                    frame = _age * 60f;
                    if (frame < 6f) return _from;
                }
                Pose origin = _from;
                float delay = _from.Y > 589 ? .1f : 0f;
                if (!_from.Back && _from.X is > 127 and < 510)
                {
                    // A death interrupt can arrive while the chick crosses a
                    // knee. Continue to the near edge first. Never pop through it.
                    var edge = new Pose(_right ? 532 : 110, 447, _right ? .86f : .16f, 1, -4, false);
                    delay = Math.Clamp(Math.Abs(edge.X - origin.X) / 428, .18f, .5f);
                    if (_age < delay) return Blend(origin, edge, Ease(_age / delay));
                    origin = edge;
                }
                float t = Ease((_age - delay) / (1.58f - delay));
                Pose p = Blend(origin, new Pose(634, 405, .12f, .98f, -4, true), t);
                float arc = 4 * t * (1 - t);
                return p with { Y = p.Y - arc * (_right ? 60 : 132), Back = true };
            }
            if (_age < 2.60f)
            {
                if (_age >= 2.45f)
                {
                    clip = "land";
                    frame = (_age - 2.45f) * 60;
                }
                else if (_age < 2.15f) clip = "glide";
                float t = Ease((_age - 1.58f) / 1.02f);
                return new(634 + t * 19f + 18 * MathF.Sin(t * MathF.PI), 405 + 199 * t, .12f, .98f, -4 + t * 4, false);
            }
            if (_age < 2.7f)
            {
                clip = "land";
                frame = (_age - 2.45f) * 60;
            }
            else clip = "perch";
            return new(653, 604, .12f, .98f, 0, false);
        }

        // The rear low pocket is outside all 55 attack silhouettes. Enter via
        // the back layer from the far shoulder, leaving the shovel and face clear.
        float drift = MathF.Sin(4.25f * _clock);
        Pose target = _flight switch
        {
            Flight.Strike => new(119, 445 + drift * 5, .93f, .91f, -4, true),
            Flight.Tired => new(_right ? 470 : 151, 289 + drift * 7, _right ? .18f : .82f, .95f, 5, true),
            Flight.Brace => new(_right ? 549 : 137, 269 + drift * 4, _right ? .14f : .85f, .97f, -5, true),
            Flight.Reach => new(_right ? 552 : 135, 244 + drift * 4, _right ? .07f : .88f, .96f, -4, true),
            _ => new(_right ? 482 : 149, 200 + drift * 6, _right ? .15f : .86f, 1, 2, true),
        };
        float dist = new Vector2(target.X - _from.X, target.Y - _from.Y).Length();
        float duration = Math.Clamp(dist / 380f, .32f, .79f);
        float k = Ease(_age / duration);
        var result = Blend(_from, target, k);
        if (_flight == Flight.Strike && _right)
        {
            // A bird waiting at the open palm dives under the arm and slips
            // behind the body as the blade passes overhead. The entry/exit
            // tangent of each arc is shared at 16, 24 and 32 ticks.
            float f = _age * 60f;
            if (_from.X >= 390f && _from.Y < 376f && f < 51)
            {
                Vector2 start = new(_from.X, _from.Y), knee = new(428, 398);
                Vector2 hem = new(352, 399), skirt = new(261, 408);
                var q = f switch
                {
                    < 16 => start.BezierInterpolate(start, new(464, 373), knee, f / 16f),
                    < 24 => knee.BezierInterpolate(new(410, 410), new(382, 401), hem, (f - 16f) / 8f),
                    < 32 => hem.BezierInterpolate(new(322, 397), new(291, 402), skirt, (f - 24f) / 8f),
                    _ => skirt.BezierInterpolate(new(190, 423), new(119, 445), new(119, target.Y), (f - 32f) / 19f),
                };
                result = result with { X = q.X, Y = q.Y };
            }
            result = result with { Look = Lerp(_from.Look, target.Look, Ease((_age / duration - .55f) / .45f)) };
        }
        return result with { Back = true };
    }

    private static float Decay(float value, float dt) => Math.Max(0f, value - dt);
    private static float Pulse(float remaining, float length)
        => remaining > 0f ? MathF.Sin(MathF.PI * (remaining / length)) : 0f;

    private void Sample(GodotObject sprite)
    {
        if (!GodotObject.IsInstanceValid(_chick) || !_chick.IsInsideTree()) return;
        float absolute = _skeleton.Call(Clock).AsSingle();
        float dt = Math.Max(0f, absolute - _lastTime);
        _lastTime = absolute;
        _clock = (_clock + dt) % 120f;
        _age += dt;
        _checkIn -= dt;
        if (_checkIn <= 0)
        {
            // Normal layer mutations request a refresh. This also catches the
            // Calathea power entering/leaving without any change in polarity.
            _mood = _flight == Flight.Down ? "calm" : HypeSystem.LeafMood(_owner.Player);
            _checkIn = .13f;
        }

        string face = _startle > 0 ? "sharp" : _mood;
        if (face != _face)
        {
            Track(face, 1, true, _face.Length == 0 ? 0 : .075f);
            if (_face.Length != 0 && _flight != Flight.Down && _face != "sharp")
            {
                if (face == "angry") _dive = .67f;
                if (face == "happy") _cheer = .65f;
            }
            _face = face;
        }

        _pose = Guide(dt, out string clip, out float frame);
        var p = _pose;
        float ease = 1 - MathF.Exp(-12 * dt);
        float energy = _startle > 0 ? 1.45f : face == "angry" ? 1.30f : face == "happy" ? 1.14f : 1f;
        _tempo = Lerp(_tempo, energy, ease);
        _tilt = Lerp(_tilt, face == "angry" ? 5 : face == "happy" ? -3 : 0, ease);
        _lift = Lerp(_lift, face == "happy" ? -11 : face == "angry" ? 6 : 0, ease);

        // Keep expression and direction on their own tracks throughout a hop.
        // Local wing compression and trajectory have the same 7/33 foot contacts.
        bool timed = frame >= 0;
        if (clip != _motion)
        {
            _wings = Track(clip, 0, !timed, _motion.Length == 0 ? 0f : timed ? .05f : .083f);
            _motion = clip;
            if (timed) _wings.Call(TimeScale, 0f);
        }
        if (timed) _wings!.Call(TrackTime, frame / 60f);
        else _wings!.Call(TimeScale, clip == "fly" ? _tempo : 1f);
        _turn.Call(TrackTime, Math.Clamp(p.Look, .001f, .999f));
        float air = Ease((604 - p.Y) / 97f);
        if (_flight == Flight.Strike)
            air *= 1f - .72f * Ease(_age * 9f) * (1f - Ease((_age - .4f) * 3f));
        // Leave space for the open glove even if a stance or hit reaction
        // requests a second rise on the low pass. Keep the lateral response.
        float room = 1f - .86f * Ease((p.X - 295f) / 106f) * Ease((560f - p.X) / 49f)
            * Ease((p.Y - 410f) / 78f);
        float facing = p.Look * 2 - 1;
        float nod = Pulse(_nod, .48f), dip = Pulse(_dive, .67f), cheer = Pulse(_cheer, .65f);
        float rise = _flight == Flight.Down ? 0 : Pulse(_startle, .47f);
        float reaction = _lift + dip * 24 + nod * 10 - cheer * 22 - rise * 19;
        float quiver = .85f * MathF.Sin(_clock * 7.6f);
        float bank = p.Bank + facing * (_tilt + nod * 12 + dip * 10 - cheer * 8 - rise * 6 + quiver);
        float bob = 2.6f * MathF.Sin(_clock * 6.3f + .7f) + 1.6f * MathF.Sin(_clock * 11.1f);
        Vector2 xy = new(p.X + air * (dip * 22 * facing + 1.6f * MathF.Sin(_clock * 4)),
            p.Y + air * (bob + (reaction < 0 ? room * reaction : reaction)));
        _chick.Position = xy - Origin;
        _chick.Rotation = Mathf.DegToRad(bank * air);
        // Scale around the foot bone so both jumps keep the same ground contacts.
        _chick.Scale = Vector2.One * (p.Size * Magnification);
        _layer.Transform = _body.Transform;
        _layer.Visible = _body.Visible && !_transformed;
        _layer.Modulate = _body.Modulate;
        _layer.ZIndex = _body.ZIndex;
        // The renderer must only change depth outside the two silhouettes.
        // A queued card can interrupt any sub-frame, including the front pass.
        if (xy.X <= 127f || xy.X >= 510f || (xy.Y < 293f && (xy.X < 212 || xy.X > 421)))
            _layer.ShowBehindParent = p.Back;
        _chick.Call(Tick, dt);
        float height = Math.Max(0, 604 - xy.Y);
        float weight = 1f - Ease(height / 120);
        _shadow.Visible = weight > .01f;
        if (_shadow.Visible)
        {
            _shadow.Position = new Vector2(xy.X - Origin.X, 1f);
            _shadow.Color = new Color(.10f, .08f, .03f, weight * .36f);
            _shadow.Scale = new Vector2(.55f + weight * .45f, .6f + weight * .4f) * _chick.Scale.X;
        }

        _pollen.Advance(_layer, dt, _chick.Position, _chick.Scale.X, facing, clip, _mood,
            _cheer > 0, _dive > 0, _nod > 0, _flight == Flight.Down);

        _cheer = Decay(_cheer, dt);
        _nod = Decay(_nod, dt);
        _dive = Decay(_dive, dt);
        _startle = Decay(_startle, dt);
    }
}
