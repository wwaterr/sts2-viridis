using Godot;

namespace Viridis.Characters;

/// <summary>
/// The wake stays in the plane where a particle was released. The shorter,
/// attached gestures travel with the bird, just behind the actual Spine art.
/// Both use the character's animation clock rather than the wall clock.
/// </summary>
internal sealed class LeafPollen
{
    private const int Capacity = 36;
    private const int Accents = 14;
    private const float Cell = 128f;
    private enum Form { Garden, Listen, Hater, Kaozi, Calathea }
#if VIRIDIS_POLARITY
    private const Form Neutral = Form.Listen;
#else
    private const Form Neutral = Form.Garden;
#endif
    // Rows in the embedded 4 x 4 vector atlas. Coloured icons use white modulation.
    private enum Mark
    {
        Leaf, Grain, Star, Glow,
        Note, Chord, Sound, Ring,
        Bolt, Ember, Fork, Shard,
        Heart, OpenHeart, PrayerLeaf, Sweep
    }

    private static readonly Color Lime = new("c7ed74"), Fern = new("8ddd84"),
        Amber = new("ffb428"), Sun = new("ffe78b"), Honey = new("ffca46"),
        Red = new("ff3756"), Coral = new("ff7652"), Mint = new("45ffc0"),
        Green = new("28e685"), Light = new("d7ff98"), White = Colors.White;
    private static ImageTexture? _atlas;

    private struct Particle
    {
        public Mark Shape;
        public Vector2 Origin, Velocity;
        public Color Tint;
        public float Age, Life, Gravity, Width, Angle, Spin, Phase, Retire;
    }

    private readonly Node2D _back = new() { Name = "ViridisLeafPollenBack", ShowBehindParent = true };
    private readonly Node2D _front = new() { Name = "ViridisLeafPollenFront" };
    private readonly Sprite2D[] _pool = new Sprite2D[Capacity];
    private readonly Particle[] _particles = new Particle[Capacity];
    private readonly Sprite2D[] _accents = new Sprite2D[Accents];
    private Node2D _emitter;
    private Form _form;
    private int _beat, _used, _previousUsed;
    private bool _started, _grounded, _cheering, _diving, _nodding, _down;
    private float _carry, _age, _pulseAge = 1, _power, _cooldown, _dim = 1;
    private uint _seed = 0x6ef34fc1u;
    private Vector2 _previous, _center;
    private float _scale;

    internal LeafPollen(Node parent, Node2D layer)
    {
        parent.AddChild(_back);
        parent.AddChild(_front);
        _emitter = _back;
        var halo = new Node2D { Name = "ViridisLeafAccents" };
        layer.AddChild(halo);
        var texture = Atlas();
        void Fill(Node anchor, Sprite2D[] sprites)
        {
            for (int i = 0; i < sprites.Length; i++)
            {
                var sprite = new Sprite2D {
                    Texture = texture, Hframes = 4, Vframes = 4, Visible = false,
                    TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
                };
                anchor.AddChild(sprite);
                sprites[i] = sprite;
            }
        }
        Fill(_back, _pool);
        Fill(halo, _accents);
    }

    internal void Remove()
    {
        if (GodotObject.IsInstanceValid(_back)) _back.QueueFree();
        if (GodotObject.IsInstanceValid(_front)) _front.QueueFree();
    }

    private static ImageTexture Atlas()
    {
        if (GodotObject.IsInstanceValid(_atlas)) return _atlas!;
        using var stream = typeof(LeafPollen).Assembly.GetManifestResourceStream("Viridis.LeafMarks.svg")
            ?? throw new InvalidOperationException("Missing leaf particle art");
        using var reader = new System.IO.StreamReader(stream);
        using var image = new Image();
        if (image.LoadSvgFromString(reader.ReadToEnd()) != Error.Ok || image.GetSize() != new Vector2I(512, 512))
            throw new InvalidOperationException("Invalid leaf particle art");
        image.FixAlphaEdges();
        image.GenerateMipmaps();
        return _atlas = ImageTexture.CreateFromImage(image);
    }

    // Cosmetic sampling never touches either player's gameplay RNG.
    private float Next()
    {
        _seed ^= _seed << 13;
        _seed ^= _seed >> 17;
        _seed ^= _seed << 5;
        return (_seed >> 8) * (1f / 16777216f);
    }

    private static float Smooth(float t) => Mathf.SmoothStep(0, 1, Math.Clamp(t, 0, 1));

    private void Emit(Mark mark, Vector2 point, Vector2 velocity, Color tint, float width,
        float life, float gravity = 0, float age = 0, float turn = 0)
    {
        for (int i = 0; i < Capacity; ++i)
        {
            ref Particle p = ref _particles[i];
            if (p.Life > 0) continue;
            float k = Next() * 2f - 1f;
            bool leaf = mark is Mark.Leaf or Mark.PrayerLeaf;
            p = new Particle {
                Shape = mark, Origin = point, Velocity = velocity, Tint = tint,
                Age = age, Life = life, Gravity = gravity, Width = width, Phase = Next() * MathF.Tau,
                Angle = turn + k * (leaf ? 1.15f : mark == Mark.Shard ? .04f : .21f),
                Spin = leaf ? (velocity.X > 0 ? 1 : -1) * (2.9f + 3.5f * Next()) : k * .67f
            };
            if (_pool[i].GetParent() != _emitter) _pool[i].Reparent(_emitter, false);
            _pool[i].Frame = (int)mark;
            return;
        }
    }

    private void Drift(Vector2 foot, float size, float facing, float age)
    {
        int beat = _beat;
        _beat = (_beat + 1) % 10;
        float side = Math.Abs(facing) < .24f ? (beat % 2 == 0 ? 1 : -1) : -MathF.Sign(facing);
        var point = foot + size * new Vector2(side * (16f + 7f * Next()), -11f - Next() * 15f);
        var drift = new Vector2(side * (39f + 31f * Next()), -31f + Next() * 50f);
        float depth = size / LeafCompanion.Magnification;
        bool major = beat is 1 or 6, minor = beat is 3 or 8;
        switch (_form)
        {
            case Form.Listen:
                if (major)
                    Emit(beat == 1 ? Mark.Note : Mark.Chord, point, new(drift.X * .7f, -44), White, 17 * depth, .87f, 13, age);
                else
                    Emit(minor ? Mark.Ring : Mark.Grain, point, drift, minor ? Honey : Sun,
                        (minor ? 9 : 8 + Next() * 5) * depth, .72f, 35, age);
                break;
            case Form.Hater:
                if (major)
                    Emit(Mark.Bolt, point, drift, White, 21 * depth, .52f, 52, age);
                else
                    Emit(minor ? Mark.Ember : Mark.Shard, point, drift * 1.38f, minor ? White : beat % 2 == 0 ? Red : Coral,
                        (minor ? 13 : 16 + Next() * 9) * depth, .44f, 92, age, -side * .96f);
                break;
            case Form.Kaozi:
                if (major || beat == 8)
                    Emit(beat == 8 ? Mark.OpenHeart : Mark.Heart, point, new(drift.X * .67f, -47 - 20 * Next()),
                        beat == 8 ? Mint : White, (14 + Next() * 5) * depth, .89f, 9, age);
                else
                    Emit(minor ? Mark.Star : Mark.Grain, point, drift, minor ? Light : Mint,
                        (minor ? 17 : 10) * depth, .64f, 20, age);
                break;
            case Form.Calathea:
                if (major || minor)
                    Emit(Mark.PrayerLeaf, point, drift, beat % 2 == 0 ? Mint : Red, 19 * depth, .75f, 55, age);
                else
                    Emit(Mark.Grain, point, drift, beat % 2 == 0 ? Green : Coral, 11 * depth, .66f, 27, age);
                break;
            default:
                if (major) Emit(Mark.Leaf, point, drift, beat == 1 ? Lime : Fern, 14.6f * depth, .87f, 63, age);
                else if (minor) Emit(Mark.Star, point, drift, Sun, 15f * depth, .64f, 31, age);
                else Emit(Mark.Grain, point, drift, beat % 2 == 0 ? Amber : Lime, (8f + 4f * Next()) * depth, .78f, 55, age);
                break;
        }
    }

    private Color Accent(float side) => _form switch
    {
        Form.Hater => Red,
        Form.Kaozi => Mint,
        Form.Calathea => side < 0 ? Red : Mint,
        Form.Listen => Honey,
        _ => Sun,
    };

    private void Land(Vector2 foot, bool hop)
    {
        for (int side = -1; side <= 1; side += 2)
        {
            var edge = foot + new Vector2(side * 19, -4);
            float power = hop ? .88f : 1f;
            Color hue = Accent(side);
            var glyph = _form switch
            {
                Form.Listen => Mark.Note, Form.Hater => Mark.Bolt, Form.Kaozi => Mark.Heart,
                Form.Calathea => Mark.PrayerLeaf, _ => Mark.Leaf
            };
            Color ink = glyph switch
            {
                Mark.PrayerLeaf => hue,
                Mark.Leaf => side == 1 ? Lime : Fern,
                _ => White
            };
            Emit(glyph, edge, new Vector2(side * (79 + 10 * Next()), -108 - 15 * Next()) * power,
                ink, 16.5f, .56f * power, 305);
            for (int j = 0; j < 3; j++)
                Emit(j == 1 ? Mark.Star : Mark.Grain, edge, new Vector2(side * (145 - j * 33), -41 - j * 37) * power,
                    j == 0 && _form == Form.Garden ? Amber : hue, j == 1 ? 14 : 10, (.35f + j * .065f) * power, 255);
        }
    }

    private void Burst(float power)
    {
        _pulseAge = 0;
        _power = power;
        int count = power > .75f ? 12 : 6;
        for (int i = 0; i < count; i++)
        {
            float theta = (-174f + 168f * (i + Next() * .56f) / (count - .38f)) * (MathF.PI / 180f);
            var n = Vector2.FromAngle(theta);
            var point = _center + n * (21f * _scale);
            var velocity = n * (55 + 76 * Next()) * power;
            Color hue = Accent(n.X);
            float lag = -Next() * .095f;
            bool close = i % 3 == 1;
            switch (_form)
            {
                case Form.Listen:
                    Emit(close ? Mark.Ring : Mark.Grain, point, velocity, close ? Honey : Sun, close ? 16 : 12, .66f, 67, lag);
                    break;
                case Form.Hater:
                    Emit(close ? Mark.Ember : Mark.Shard, point, velocity * 1.55f, close ? White : i % 2 == 0 ? Coral : Red,
                        close ? 17 : 29, .42f, 145, lag, theta + MathF.PI / 2f);
                    break;
                case Form.Kaozi:
                    Emit(close ? Mark.OpenHeart : Mark.Star, point, velocity - new Vector2(0, 9), close ? Mint : Light,
                        close ? 19 : 13, .68f, 47, lag);
                    break;
                case Form.Calathea:
                    Emit(close ? Mark.PrayerLeaf : Mark.Grain, point, velocity, hue, close ? 17 : 12, .65f, 53, lag);
                    break;
                default:
                    Emit(close ? Mark.Star : Mark.Grain, point, velocity, close ? Sun : Honey, close ? 22 : 13, .62f, 93, lag);
                    break;
            }
        }
    }

    // Anchored marks identify a stance even during a pause between wingbeats.
    // Coordinates are expressed relative to the chest at the nominal 1.4x size.
    private void Paint(Mark frame, float x, float y, float width, float angle, Color color,
        float alpha = 1f, float aspect = 1f)
    {
        if (alpha * _dim <= .008f) return;
        var sprite = _accents[_used++];
        var pos = _center + new Vector2(x, y) * _scale;
        // Keep the tips clear of the floor. Reconcile with the full layer
        // rather than the rotated skeleton so the music and hearts stay upright.
        float extent = width * _scale;
        pos.Y = Math.Min(pos.Y, -extent * (frame == Mark.Glow ? .29f : .40f));
        sprite.Frame = (int)frame;
        sprite.Position = pos;
        sprite.Rotation = angle;
        sprite.Scale = new Vector2(extent / Cell, extent * aspect / Cell);
        sprite.Modulate = new Color(color, Math.Clamp(alpha * _dim, 0, 1));
        sprite.Visible = true;
    }

    private void Signals()
    {
        _used = 0;
        float bloom = _power * Smooth(_pulseAge / .094f) * (1f - Smooth((_pulseAge - .2f) / .46f));
        float open = 1f - MathF.Pow(1f - Math.Min(1, _pulseAge / .55f), 3);
        float beat = MathF.Sin(6.28f * _age);
        float depth = Smooth((_age + .01f) / .11f);
        if (_form != Form.Garden && _form != Form.Calathea)
        {
            float mist = _form == Form.Listen ? .12f : .24f;
            Paint(Mark.Glow, 0, -2, 120 + 46 * open * bloom, 0, Accent(1), (mist + beat * .025f + .47f * bloom) * depth);
        }
        switch (_form)
        {
            case Form.Listen:
                // Soft rising notes on alternating beats. Sound arcs only
                // appear at a change of stance, leaving the idle silhouette open.
                for (int i = 0; i < 2; i++)
                {
                    float t = (_age * .61f + i * .5f) % 1f;
                    float a = MathF.Sin(t * MathF.PI);
                    float side = i == 0 ? -1 : 1;
                    Paint(i == 0 ? Mark.Note : Mark.Chord, side * (34 + 10 * a), -9 - 47 * t,
                        18 + 6 * a + bloom * 7, side * (.13f + .19f * beat), White, a * depth);
                    Paint(Mark.Sound, side * (19 + 37 * open), -5, 76 + 30 * open, side > 0 ? 0 : MathF.PI, Honey, bloom);
                }
                Paint(Mark.Note, 2, -34 - 29 * open, 26, -.24f, White, bloom);
                break;
            case Form.Hater:
                for (int i = 0; i < 2; i++)
                {
                    float s = i == 0 ? -1 : 1;
                    float snap = MathF.Pow(.5f + .5f * MathF.Sin(_age * 12f + i * MathF.PI), 2);
                    float flash = Math.Max(snap, bloom);
                    float x = s * (40 + flash * 7);
                    float y = -22 - s * 6 + 3 * beat - bloom * 8;
                    Paint(Mark.Glow, x, y, 50 + 15 * flash, 0, Red, depth * (.34f + flash * .5f));
                    Paint(Mark.Fork, s * (54 + open * 11), -17 - flash * 6, 46 + flash * 21,
                        .49f + s * 1.19f, White, depth * (.06f + .9f * flash));
                    Paint(Mark.Bolt, x, y, 25 + 7 * snap + bloom * 11, s * .44f - .19f, White, depth);
                    Paint(Mark.Shard, s * (37 + 20 * open), 2, 39, s * -1.45f, Coral, bloom);
                }
                Paint(Mark.Bolt, 0, -34 - open * 28, 31, -.04f, White, bloom);
                break;
            case Form.Kaozi:
                for (int i = 0; i < 3; i++)
                {
                    float t = (_age * .84f + .3333f * i) % 1f;
                    float envelope = Smooth(t * 4f) * (1 - Smooth((t - .62f) / .38f));
                    float s = i == 0 ? -1 : 1;
                    float x = s * (35f + 10f * MathF.Sin(MathF.PI * t)) + MathF.Sin(7 * t + i) * 7f;
                    if (i == 2) x -= 23f;
                    float y = i == 2 ? -29f - 33f * t : 5f - 62f * t;
                    float size = (i == 2 ? 16 : 24) + 4 * MathF.Sin(11f * t);
                    Paint(Mark.Glow, x, y, size * 1.8f, 0, Green, depth * envelope * .47f);
                    Paint(i == 2 ? Mark.OpenHeart : Mark.Heart, x, y, size, .22f * s * beat,
                        i == 2 ? Light : White, depth * envelope);
                }
                Paint(Mark.OpenHeart, 0, -32 - open * 26, 30 + open * 26, .08f, Mint, bloom * .54f);
                Paint(Mark.Heart, 0, -32 - open * 26, 34, .08f, White, bloom);
                for (int side = -1; side <= 1; side += 2)
                    Paint(Mark.Star, 26 * side, -20 - 25 * open, 20, .16f, Light, bloom);
                break;
            case Form.Calathea:
                // Opposed pinstriped leaves follow the same oval. Each arc
                // tapers behind its leaf and crosses behind the head.
                float lift = Smooth((_center.Y + 97) / 65);
                float high = -4 - (17 + 7 * bloom) * lift;
                for (int i = 0; i < 2; i++)
                {
                    float phi = _age * 2.55f + i * MathF.PI + .08f;
                    float radius = 49f + bloom * 13f;
                    Color hue = i == 0 ? Mint : Red;
                    float ry = radius * (1 - .21f * lift);
                    float x = radius * MathF.Cos(phi), y = ry * .86f * MathF.Sin(phi);
                    Paint(Mark.Glow, x * .8f, high + y * .8f, 82, 0, hue, depth * (.49f + .32f * bloom));
                    float mid = phi - .85f;
                    Paint(Mark.Sweep, radius * .94f * MathF.Cos(mid), high + ry * .81f * MathF.Sin(mid),
                        radius * 1.57f, mid + MathF.PI / 2, hue, depth * .88f, .87f - .08f * lift);
                    Paint(Mark.PrayerLeaf, x, high + y, 28 + 10 * bloom, phi + 1.25f, hue, depth);
                    Paint(Mark.PrayerLeaf, radius * .87f * MathF.Cos(phi - .50f), high + ry * .76f * MathF.Sin(phi - .50f),
                        15 + bloom * 6, phi + .32f, i == 0 ? Light : Coral, depth * .94f);
                    Paint(Mark.Grain, radius * MathF.Cos(phi - 1.74f), high + ry * .86f * MathF.Sin(phi - 1.74f),
                        10, 0, hue, depth);
                }
                break;
            case Form.Garden:
                Paint(Mark.Glow, 0, -4, 154, 0, Honey, .63f * bloom);
                for (int i = -2; i <= 2; i++)
                {
                    var n = Vector2.FromAngle(-MathF.PI * .5f + .65f * i);
                    Paint(Mark.Star, n.X * (25 + open * 36), n.Y * (25 + open * 39),
                        i == 0 ? 35 : 24, i * .11f, Sun, bloom);
                }
                break;
        }
        for (int i = _used; i < _previousUsed; i++) _accents[i].Visible = false;
        _previousUsed = _used;
    }

    internal void Advance(Node2D layer, float dt, Vector2 foot, float size, float facing, string clip,
        string mood, bool cheer, bool dive, bool nod, bool down)
    {
        _back.Transform = _front.Transform = layer.Transform;
        _back.Modulate = _front.Modulate = layer.Modulate;
        _back.Visible = _front.Visible = layer.Visible;
        _back.ZIndex = _front.ZIndex = layer.ZIndex;
        _emitter = layer.ShowBehindParent ? _back : _front;
        _center = foot - new Vector2(0, 20.5f * size);
        _scale = size / LeafCompanion.Magnification;
        bool planted = foot.Y >= -.05f;
        Form next = mood switch
        {
            "angry" => Form.Hater,
            "happy" => Form.Kaozi,
            "dual" => Form.Calathea,
            _ => Neutral
        };
        if (!_started)
        {
            _started = true;
            _previous = foot;
            _form = next;
            _grounded = planted;
            _age = .57f;
            if (!down && !planted)
                for (int i = 4; i > 0; --i) Drift(foot, size, facing, .132f * i);
        }
        else if (dt <= 0f) return;

        _age += dt;
        _pulseAge += dt;
        _cooldown = Math.Max(0, _cooldown - dt);
        _dim = Math.Clamp(_dim + (down ? -6f : 8f) * dt, 0, 1);
        bool changed = !down && next != _form;
        for (int i = 0; i < Capacity; i++)
        {
            ref Particle p = ref _particles[i];
            if (p.Life <= 0) continue;
            p.Age += dt * (down ? 3.5f : 1f);
            // On a quick change, retire the old colour without teleporting
            // or recolouring live particles. The new emblem always wins.
            if (changed && p.Retire <= 0) p.Retire = .12f;
            if (p.Retire > 0) p.Retire = p.Retire <= dt ? -1 : p.Retire - dt;
            if (p.Age >= p.Life || p.Retire < 0 || (down && _dim == 0))
            {
                p.Life = 0;
                _pool[i].Visible = false;
            }
        }
        if (!down)
        {
            if (changed)
            {
                _form = next;
                _age = 0;
                _beat = 0;
                _carry = 0;
                _pulseAge = 1;
            }
            bool reply = _form switch
            {
                Form.Garden => cheer && !_cheering,
                Form.Hater => dive && !_diving,
                Form.Kaozi => nod && !_nodding,
                Form.Calathea => (dive && !_diving) || (nod && !_nodding),
                _ => false,
            };
            if (!_down && (changed || reply) && _cooldown <= 0)
            {
                Burst(changed || _form == Form.Garden ? 1f : .67f);
                _cooldown = .3f;
            }
            if (planted && !_grounded) Land(foot, clip == "hop");
            if (foot.Y < -22f && clip is "fly" or "glide")
            {
                float rate = _form switch
                {
                    Form.Listen => 4.5f, Form.Hater => 10f, Form.Garden => 6.2f, _ => 7.6f
                };
                float amount = Math.Min(2f, dt * rate + foot.DistanceTo(_previous) / 43f);
                int count = (int)(_carry + amount);
                for (int n = 1; n <= count; n++)
                {
                    float t = Math.Min(1f, (n - _carry) / amount);
                    Drift(_previous.Lerp(foot, t), size, facing, Math.Min(.2f, dt * (1 - t)));
                }
                _carry = _carry + amount - count;
            }
        }
        _down = down;
        _grounded = planted;
        _previous = foot;
        _cheering = cheer;
        _diving = dive;
        _nodding = nod;
        DrawWake();
        Signals();
    }

    private void DrawWake()
    {
        for (int i = 0; i < Capacity; i++)
        {
            ref Particle p = ref _particles[i];
            if (p.Life <= 0 || p.Age < 0) continue;
            var sprite = _pool[i];
            float t = p.Age, u = t / p.Life;
            float fade = Math.Min(1, u * 8) * (1 - Smooth((u - .38f) / .62f));
            if (p.Retire > 0) fade *= Smooth(p.Retire / .12f);
            float roll = MathF.Sin(p.Phase + 9f * t);
            var point = p.Origin + p.Velocity * t;
            point.Y += .5f * p.Gravity * t * t;
            bool leaf = p.Shape is Mark.Leaf or Mark.PrayerLeaf;
            if (leaf || p.Shape is Mark.Heart or Mark.OpenHeart or Mark.Note or Mark.Chord)
                point.X += 4f * (roll - MathF.Sin(p.Phase));
            float width = p.Width * (1f - .49f * u * u);
            point.Y = Math.Min(-width * .42f, point.Y);
            sprite.Position = point;
            sprite.Scale = new Vector2(width, width * (leaf ? .62f + .46f * Math.Abs(roll) : 1f)) / Cell;
            sprite.Rotation = p.Angle + p.Spin * t;
            sprite.Modulate = new Color(p.Tint, .96f * fade * _dim);
            sprite.Visible = true;
        }
    }
}
