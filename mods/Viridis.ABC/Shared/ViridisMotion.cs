using Godot;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Viridis.Characters;

/// <summary>角色动作通知只影响当前战斗节点。主版和 B 版共用同一套混合参数。</summary>
internal static class ViridisMotion
{
    internal const string Defend = "defend";
    internal const string Cultivate = "cultivate";
    internal const string Harvest = "harvest";
    private const string Pending = "viridis_pending_gesture";

    // 先注册，再由原生角色状态机启动首个待机轨道。
    internal static void Connect(MegaSprite controller, Creature creature)
    {
        var companion = LeafCompanion.Attach(controller.BoundObject, creature);
        var recovery = new Recovery();
        controller.BoundObject.Connect("before_animation_state_apply", Callable.From<GodotObject>(recovery.Restore));
        controller.BoundObject.Connect("before_world_transforms_change", Callable.From<GodotObject>(recovery.Sample));
        controller.ConnectAnimationStarted(Callable.From<GodotObject, GodotObject, GodotObject>(
            (_, _, entry) =>
            {
                if (entry.Call("get_track_index").AsInt32() != 0)
                    return;
                var animation = entry.Call("get_animation").AsGodotObject();
                if (animation is null)
                    return;

                string clip = animation.Call("get_name").AsString();
                var from = entry.Call("get_mixing_from").AsGodotObject();
                string? last = from?.Call("get_animation").AsGodotObject()?.Call("get_name").AsString();

                // 换姿时本体与整组替换件要在同一个采样点显隐。
                if (PaintedPose(clip))
                    entry.Call("set_mix_attachment_threshold", 0f);
                else if (clip is "attack" or "hurt")
                    entry.Call("set_mix_attachment_threshold", 0.64f);
                if (PaintedPose(clip) || PaintedPose(last))
                    entry.Call("set_alpha_attachment_threshold", 0f);
                else if (clip is "die" or "attack")
                    entry.Call("set_alpha_attachment_threshold", 0.64f);
                else if (clip != "idle_loop")
                    entry.Call("set_alpha_attachment_threshold", 0.32f);

                var sprite = controller.BoundObject;
                recovery.Start(sprite, entry, clip, from, last);
                companion?.Follow(clip);

                if (!sprite.HasMeta(Pending))
                    return;

                var cue = sprite.GetMeta(Pending).AsString();
                sprite.RemoveMeta(Pending);
                // 受击、死亡和新出牌优先。仅在自然回到待机时播放排队的动作。
                if (Resting(clip))
                    Callable.From(() => Resume(creature, sprite, cue)).CallDeferred();
            }));
    }

    // 切换重绘姿势时，手先松开围裙再交给主轨，眼皮随动作展开。
    private sealed class RestTransition
    {
        private const string Low = "low_health_loop", Rest = "relaxed_loop";

        private GodotObject? _drawing, _shoulder;
        private readonly GodotObject?[] _arm = new GodotObject?[3];
        private string _target = "", _lid = "";
        private bool _held, _rest;
        private float _limit, _offset, _carry;

        private void Clear()
        {
            _drawing = _shoulder = null;
            _held = false;
            _offset = 0;
            System.Array.Clear(_arm);
        }

        public void Begin(GodotObject sprite, GodotObject? previous, string? last, string next)
        {
            if (previous is null || !PaintedPose(last) || last == next)
            {
                Clear();
                return;
            }

            // 打断换姿时，沿用屏幕上正在显示的分件。
            if (!_held)
            {
                _drawing = previous.Call("get_animation").AsGodotObject();
                _rest = last == Rest;
            }
            var skeleton = sprite.Call("get_skeleton").AsGodotObject()!;
            var lids = skeleton.Call("find_slot", "lids").AsGodotObject()!;
            var face = lids.Call("get_attachment").AsGodotObject();
            _lid = face?.Call("get_attachment_name").AsString() ?? "";
            _carry = _offset;
            _offset = 0;
            _held = true;
            _target = next;
            _limit = next switch
            {
                Low or Rest => _rest ? .32f : .64f,
                "idle_loop" => .925f,
                "hurt" or "die" => .45f,
                "attack" when _rest => .48f,
                _ => .65f
            };
            _shoulder = PaintedPose(next) || _rest
                ? skeleton.Call("find_bone", "ease_shoulder").AsGodotObject() : null;
            System.Array.Clear(_arm);
            if (!PaintedPose(next) && next != "idle_loop")
            {
                var prefix = _rest ? "ease_" : "winded_";
                _arm[0] = skeleton.Call("find_bone", prefix + "back").AsGodotObject();
                _arm[1] = skeleton.Call("find_bone", prefix + "elbow").AsGodotObject();
                _arm[2] = skeleton.Call("find_bone", prefix + "contact").AsGodotObject();
            }
        }

        public void Apply(GodotObject sprite)
        {
            if (_drawing is null) return;
            var state = sprite.Call("get_animation_state").AsGodotObject()!;
            var track = state.Call("get_current", 0).AsGodotObject();
            var duration = track?.Call("get_mix_duration").AsSingle() ?? 0;
            var time = track?.Call("get_mix_time").AsSingle() ?? 0;
            var progress = duration > 0 ? time / duration : 1;
            var crossing = PaintedPose(_target);
            _held = progress < _limit;
            if (!_held && (!crossing || progress >= 1))
            {
                Clear();
                return;
            }

            // 两个特殊待机之间互切时，把背心肩缝保持在共用头部下方。
            _offset = 0;
            if (crossing && _rest == _held)
                _offset = _rest ? progress : 1 - progress;
            else if (_rest && _held)
                _offset = _carry * (1 - progress) + (_target == "attack" ? .3f * progress : 0);
            if (_offset > 0 && _shoulder is { } shoulder)
            {
                shoulder.Call("set_x", shoulder.Call("get_x").AsSingle() + 28 * _offset);
                shoulder.Call("set_y", shoulder.Call("get_y").AsSingle() - 31 * _offset);
            }
            if (!_held) return;

            // 两种待机各自只有眼皮切换。混合权重为 0，只借用挂件，骨骼沿用主轨。
            var recoil = _target is "hurt" or "die";
            var age = time * 60;
            var closed = _lid == "blink" && (recoil || age < .65f);
            var half = _target == Low || (_lid != "" && age < 2.3f) || (recoil && age >= 1.5f);
            var frame = _rest ? (closed ? 89 : half ? 85 : 5) : (closed ? 62 : half ? 6 : 17);
            var sample = frame / 60f;
            var skeleton = sprite.Call("get_skeleton").AsGodotObject()!;
            using var discardedEvents = new Godot.Collections.Array();
            _drawing.Call("apply", skeleton, sample, sample, false, discardedEvents, 0f, 2, 0);
            foreach (var joint in _arm)
            {
                if (joint is null) continue;
                var setup = joint.Call("get_data").AsGodotObject()!;
                var angle = joint.Call("get_rotation").AsSingle();
                var guard = setup.Call("get_rotation").AsSingle();
                joint.Call("set_rotation", Mathf.Lerp(angle, guard, .95f * progress));
            }
        }
    }

    // 每个角色拥有独立的收势状态。只在绘制时取样，不开新轨道，
    // 也不延后主轨上的受击、出牌或伤害事件。
    private sealed class Recovery
    {
        private const float Fps = 60f;
        private readonly RestTransition _rest = new();
        private GodotObject? _attack;
        private float _start, _origin, _age;
        private bool _stop, _return, _fall;
        private float _settle, _displayed;

        private void Follow(GodotObject entry, string clip, float frame)
        {
            _start = frame;
            _age = 0f;
            _stop = false;
            _return = PaintedPose(clip) || clip is "idle_loop" or "die";
            _fall = clip == "die";
            // 原生状态机会在开始信号之后随机化循环起点，以首帧读到的相位为准。
            _origin = _return && !_fall ? float.NaN : entry.Call("get_track_time").AsSingle();
            _settle = clip switch { "low_health_loop" => 12f, "relaxed_loop" => 10f, _ => 0f };
        }

        internal void Start(GodotObject sprite, GodotObject entry, string clip, GodotObject? previous, string? last)
        {
            // 手尚未移到腰间就收到下一条指令时，沿用正在显示的普攻姿势。
            bool immediate = PaintedPose(clip) || clip is "idle_loop" or "die";
            bool handoff = _attack != null && _displayed >= 0f && (_return || immediate);
            _rest.Begin(sprite, handoff ? null : previous, last, clip);
            if (handoff)
                Follow(entry, clip, _displayed);
            else if (_attack != null)
            {
                _stop = _return || immediate;
                _origin = entry.Call("get_track_time").AsSingle() - _age / Fps;
            }
            if (last != "attack" || previous is null)
                return;
            float frame = previous.Call("get_track_time").AsSingle() * Fps;
            if (frame >= 47.5f)
            {
                float duration = entry.Call("get_mix_duration").AsSingle();
                // 此时普攻已经收回站姿。把按腹过程留给下一段呼吸，
                // 保留原队列的起点，避免临近结尾时三帧内突然抬手。
                float blend = clip == "low_health_loop" && frame >= 50.22f
                    ? .20f : System.Math.Min(0.052f, duration);
                entry.Call("set_mix_duration", blend);
                return;
            }

            // 普攻专用的透视上臂和前臂无法与静立的关节直接做插值。
            entry.Call("set_mix_duration", 0f);
            if (_attack != null || (!PaintedPose(clip) && (frame <= 3f || frame >= 46.9f)))
                return;
            _attack = previous.Call("get_animation").AsGodotObject();
            _displayed = -1f;
            Follow(entry, clip, frame);
        }

        // 强制从下劈切到待机或倒地时，先让脚落地，空手再转向腰间。
        // 使用当前轨道的时钟，不调换队列，不另行分发取样时的事件。
        private void ReturnToStance(GodotObject current, GodotObject skeleton)
        {
            bool rewind = _start < 17.45f;
            float arrive = rewind ? 0f : System.Math.Max(0f, 19.65f - _start);
            float remaining = rewind ? _start : 50f - System.Math.Max(_start, 35f);
            float length = System.Math.Clamp(remaining * .68f, 1f, 10f);
            if (_fall)
            {
                // 先松手再落膝。第一个受力姿势之前须把身体交回倒地轨道。
                length = System.Math.Min(length, 4.5f);
                arrive = System.Math.Min(arrive, 1.25f);
            }
            float entering = _age - arrive - length;
            var animation = current.Call("get_animation").AsGodotObject()!;
            if (entering >= _settle - .0001f)
            {
                _attack = null;
                return;
            }
            using var events = new Godot.Collections.Array();
            if (entering >= 0f)
            {
                _displayed = -1f;
                float time = current.Call("get_track_time").AsSingle();
                animation.Call("apply", skeleton, time, time, true, events, entering / _settle, 0, 0);
                return;
            }

            // 先退回该动作控制的插槽，再取整套普攻分件，防止两套手臂同时出现。
            animation.Call("apply", skeleton, 0f, 0f, false, events, 0f, 0, 1);
            float u = System.Math.Clamp((_age - arrive) / length, 0f, 1f);
            float sample = rewind ? Mathf.Lerp(_start, 0f, u) : Mathf.Lerp(System.Math.Max(_start, 35f), 50f, u);
            if (_age < arrive) sample = Mathf.Lerp(_start, 19.65f, _age / arrive);
            if (_age < .01f) sample = _start;
            _displayed = sample;
            _attack!.Call("apply", skeleton, sample / Fps, sample / Fps, false, events, 1f, 2, 0);
        }

        // 主轨更新前把取样改过的通道还原到初始姿态。
        internal void Restore(GodotObject sprite)
        {
            if (_attack is null)
                return;
            using var events = new Godot.Collections.Array();
            _attack.Call("apply", sprite.Call("get_skeleton"), 0f, 0f, false, events, 0f, 0, 1);
            if (_stop)
                _attack = null;
        }

        internal void Sample(GodotObject sprite)
        {
            _rest.Apply(sprite);
            if (_attack is null)
                return;
            var state = sprite.Call("get_animation_state").AsGodotObject();
            var current = state?.Call("get_current", 0).AsGodotObject();
            if (current is null)
            {
                _attack = null;
                return;
            }
            float clock = current.Call("get_track_time").AsSingle();
            if (float.IsNaN(_origin)) _origin = clock;
            _age = System.Math.Max(0f, (clock - _origin) * Fps);
            if (_return)
            {
                ReturnToStance(current, sprite.Call("get_skeleton").AsGodotObject()!);
                return;
            }
            // 蓄力时撤回手臂，落铲后从原普攻的收招段快速衔接。至多三帧。
            float frame = System.Math.Max(36f, _start) + 4f * _age;
            if (_start < 17.45f)
            {
                float u = _age / 3f;
                frame = _start * (1f - u) * (1f + u * System.Math.Clamp(.17f * (_start - 14f), 0f, .58f));
            }
            else if (_start < 19.65f)
            {
                // 铲尖刚越过头顶，先沿原方向走到最低点再接收势。
                frame = _age < .9f ? System.Math.Min(19.55f, _start + _age * 2.25f) : 34.5f + 4f * _age;
            }
            if (_age >= 2.999f || frame >= 47.4f || frame < 1.5f)
            {
                _attack = null;
                return;
            }
            using var events = new Godot.Collections.Array();
            _displayed = frame;
            _attack.Call("apply", sprite.Call("get_skeleton"), frame / Fps, frame / Fps, false, events, 1f, 2, 0);
        }
    }

    private static bool PaintedPose(string? clip) => clip is "relaxed_loop" or "low_health_loop";

    private static bool Resting(string? clip) => clip is "idle_loop" or "low_health_loop";

    private static NCreature? View(Creature owner)
    {
        if (owner.IsDead)
            return null;

        var view = NCombatRoom.Instance?.GetCreatureNode(owner);
        return view is { HasSpineAnimation: true } && view.IsInsideTree() && !view.IsQueuedForDeletion()
            ? view : null;
    }

    // 只在同一张角色立绘上续播，避开 Spine 事件分发中的重入。
    private static void Resume(Creature owner, GodotObject sprite, string cue)
    {
        if (!GodotObject.IsInstanceValid(sprite))
            return;

        var view = View(owner);
        if (view?.Visuals.SpineBody?.BoundObject == sprite && Resting(view.SpineAnimation.GetCurrentAnimationName()))
            view.SetAnimationTrigger(cue);
    }

    internal static void Play(Player player, string cue)
    {
        if (player.Character is not ViridisCharacter || View(player.Creature) is not { } view)
            return;

        var current = view.SpineAnimation.GetCurrentAnimationName();
        if (current is null or "die" or "relaxed_loop")
            return;

        if (Resting(current) || cue == Defend)
        {
            view.SetAnimationTrigger(cue);
            return;
        }

        // 一张牌可能同时触发多次复制或收获。每人只保留一个后续动作。
        if (cue != CreatureAnimator.castTrigger && current != cue)
            view.Visuals.SpineBody?.BoundObject.SetMeta(Pending, cue);
    }
}
