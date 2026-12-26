#pragma warning disable CS8600, CS8602, CS8604
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using Viridis.Characters;

namespace Viridis.Jirousu;

internal sealed class PunchFx : IDisposable
{
	private readonly record struct Pose(Rect2 Region, Vector2 Pivot, float Size, Vector2 RightFist);

	internal const float Impact = 0.94f;

	internal const float End = 1.34f;

	private static ImageTexture? _sheet;

	private readonly LeafCompanion _bird;

	private readonly Node2D _root;

	private readonly Sprite2D _actor;

	private readonly Sprite2D _glow;

	private readonly Line2D _ring;

	private readonly Polygon2D _shadow;

	private readonly Sprite2D[] _flecks = new Sprite2D[18];

	private readonly Vector2 _origin;

	private readonly Vector2 _land;

	private readonly Vector2 _target;

	private readonly float _scale;

	private readonly float _facing;

	private float _time;

	private bool _inForm;

	private static readonly Pose[] Poses = new Pose[4]
	{
		new Pose(new Rect2(0f, 0f, 600f, 639f), new Vector2(324f, 624f), 1f, new Vector2(184f, 357f)),
		new Pose(new Rect2(640f, 0f, 614f, 639f), new Vector2(275f, 604f), 1f, new Vector2(104f, 358f)),
		new Pose(new Rect2(0f, 640f, 605f, 614f), new Vector2(277f, 560f), 1.01f, new Vector2(232f, 263f)),
		new Pose(new Rect2(610f, 640f, 644f, 614f), new Vector2(320f, 559f), 1.065f, new Vector2(632f, 217f))
	};

	internal static ImageTexture Sheet()
	{
		if (GodotObject.IsInstanceValid(_sheet))
		{
			return _sheet;
		}
		using Stream stream = typeof(PunchFx).Assembly.GetManifestResourceStream("Viridis.Jirousu.png") ?? throw new InvalidOperationException("Missing Jirousu art");
		byte[] array = new byte[stream.Length];
		stream.ReadExactly(array);
		using Image image = new Image();
		if (image.LoadPngFromBuffer(array) != Error.Ok || image.GetSize() != new Vector2I(1254, 1254))
		{
			throw new InvalidOperationException("Unexpected Jirousu sprite atlas");
		}
		image.FixAlphaEdges();
		image.GenerateMipmaps();
		return _sheet = ImageTexture.CreateFromImage(image);
	}

	internal static PunchFx? Start(Player player, Creature[] targets)
	{
		NCombatRoom room = NCombatRoom.Instance;
		Control control = room?.CombatVfxContainer;
		if (control != null)
		{
			NCreature hero = room.GetCreatureNode(player.Creature);
			if (hero != null)
			{
				LeafCompanion leafCompanion = LeafCompanion.For(player);
				if (leafCompanion != null)
				{
					NCreature nCreature = (from c in targets
						select room.GetCreatureNode(c) into n
						where n != null
						select n).MinBy((NCreature n) => n.VfxSpawnPosition.DistanceSquaredTo(hero.VfxSpawnPosition));
					if (nCreature == null)
					{
						return null;
					}
					Node2D node2D = new Node2D
					{
						Name = "ViridisPunch"
					};
					control.AddChild(node2D, forceReadableName: false, Node.InternalMode.Disabled);
					try
					{
						Vector2 foot = node2D.ToLocal(hero.GetBottomOfHitbox());
						float height = Mathf.Clamp(foot.Y - node2D.ToLocal(hero.GetTopOfHitbox()).Y, 215f, 345f);
						return new PunchFx(node2D, leafCompanion, foot, node2D.ToLocal(nCreature.VfxSpawnPosition), height);
					}
					catch (Exception value)
					{
						node2D.QueueFree();
						Log.Warn($"[Viridis] Jirousu visuals unavailable: {value}");
						return null;
					}
				}
			}
		}
		return null;
	}

	private PunchFx(Node2D layer, LeafCompanion bird, Vector2 foot, Vector2 target, float height)
	{
		_root = layer;
		_bird = bird;
		_origin = layer.ToLocal(bird.FootPosition) + Vector2.Up * 20f;
		_target = target;
		_facing = ((target.X >= foot.X) ? 1 : (-1));
		_scale = height / 615f;
		float num = Math.Abs(target.X - foot.X);
		_land = foot + Vector2.Right * (_facing * Math.Min(height * 0.76f, num * 0.34f));
		Vector2[] array = (from i in Enumerable.Range(0, 64)
			select Vector2.FromAngle((float)i * ((float)Math.PI * 2f) / 64f)).ToArray();
		_shadow = new Polygon2D
		{
			Polygon = array,
			Color = new Color("160e0670")
		};
		layer.AddChild(_shadow, forceReadableName: false, Node.InternalMode.Disabled);
		_glow = Mark(3);
		_ring = new Line2D
		{
			Points = array,
			Closed = true,
			Antialiased = true
		};
		layer.AddChild(_ring, forceReadableName: false, Node.InternalMode.Disabled);
		_actor = new Sprite2D
		{
			Texture = Sheet(),
			RegionEnabled = true,
			RegionFilterClipEnabled = true,
			Centered = false,
			TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
		};
		layer.AddChild(_actor, forceReadableName: false, Node.InternalMode.Disabled);
		for (int num2 = 0; num2 < _flecks.Length; num2++)
		{
			_flecks[num2] = Mark((num2 % 3 == 0) ? 2 : 0);
		}
		Sample(0f);
	}

	private Sprite2D Mark(int frame)
	{
		Sprite2D sprite2D = new Sprite2D
		{
			Texture = LeafPollen.Atlas(),
			Hframes = 4,
			Vframes = 4,
			Frame = frame,
			TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps
		};
		_root.AddChild(sprite2D, forceReadableName: false, Node.InternalMode.Disabled);
		return sprite2D;
	}

	internal async Task AdvanceTo(float stop)
	{
		if (!GodotObject.IsInstanceValid(_root) || !_root.IsInsideTree())
		{
			return;
		}
		SceneTree tree = _root.GetTree();
		while (_time < stop && GodotObject.IsInstanceValid(_root) && _root.IsInsideTree())
		{
			await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
			if (!GodotObject.IsInstanceValid(_root) || !_root.IsInsideTree())
			{
				break;
			}
			if (!tree.Paused)
			{
				_time = Math.Min(stop, _time + Mathf.Clamp((float)_root.GetProcessDeltaTime(), 0.001f, 0.05f));
				Sample(_time);
			}
		}
	}

	private static float Ease(float t)
	{
		return Mathf.SmoothStep(0f, 1f, Mathf.Clamp(t, 0f, 1f));
	}

	private void Sample(float t)
	{
		if (t >= 0.095f && !_inForm)
		{
			_bird.SetTransformed(active: true);
			_inForm = true;
		}
		float num = Ease((t - 0.07f) / 0.24f);
		float num2 = Mathf.Clamp((t - 0.71f) / 0.23000002f, 0f, 1f);
		float num3 = Ease((t - 1.13f) / 0.21000004f);
		int num4 = ((!(t < 0.49f)) ? ((t < 0.71f) ? 1 : ((t < 0.886f) ? 2 : 3)) : 0);
		Pose pose = Poses[num4];
		Pose pose2 = Poses[3];
		Vector2 to = _target - (pose2.RightFist - pose2.Pivot) * new Vector2(_facing, 1f) * (pose2.Size * _scale);
		Vector2 vector = _origin.Lerp(_land, num);
		vector.Y -= 72f * MathF.Sin(num * (float)Math.PI);
		if (t >= 0.49f)
		{
			vector = (_land - Vector2.Right * (_facing * 26f * Ease((t - 0.49f) / 0.22f))).Lerp(to, num2 * num2 * (2f - num2));
			vector.Y -= 32f * MathF.Sin(num2 * (float)Math.PI);
		}
		_actor.RegionRect = pose.Region;
		_actor.Offset = -pose.Pivot;
		_actor.Position = vector;
		_actor.Scale = new Vector2(_facing, 1f) * (pose.Size * _scale * (0.14f + 0.86f * num));
		_actor.Modulate = new Color(1f, 1f, 1f, Ease((t - 0.07f) / 0.07f) * (1f - num3));
		float num5 = Ease((t - 0.18f) / 0.13f) * (1f - num3) * (1f - 0.55f * MathF.Sin(num2 * (float)Math.PI));
		_shadow.Position = new Vector2(vector.X, Mathf.Lerp(_land.Y, to.Y, num2) - 3f);
		_shadow.Scale = new Vector2((num4 == 3) ? 319 : 222, 24f) * (_scale * num5);
		_shadow.Visible = num5 > 0.01f;
		if (t < 0.49f)
		{
			Burst(_origin, t / 0.49f, 165f, new Color("e3ff85"));
		}
		else if (t < 0.94f)
		{
			Charge(vector + (pose.RightFist - pose.Pivot) * _actor.Scale, t, num2);
		}
		else
		{
			Burst(_target, (t - 0.94f) / 0.40000004f, 213f, new Color("ffda68"));
		}
	}

	private void Burst(Vector2 center, float u, float radius, Color color)
	{
		float num = 1f - u;
		Line2D ring = _ring;
		Vector2 position = (_glow.Position = center);
		ring.Position = position;
		float num2 = 12f + (1f - num * num) * radius;
		_ring.Scale = Vector2.One * num2;
		_ring.Width = (2f + 7f * num) / num2;
		_glow.Scale = Vector2.One * (2.8f + u);
		_glow.Modulate = new Color(color, num * num);
		_ring.Modulate = new Color(color, num * num);
		for (int i = 0; i < _flecks.Length; i++)
		{
			Sprite2D obj = _flecks[i];
			float num3 = (float)i * 2.4f;
			obj.Position = center + Vector2.FromAngle(num3) * (radius * (1f - num * num) * (0.62f + (float)(i % 5) * 0.1f)) + Vector2.Down * (u * u * 48f);
			obj.Rotation = num3 + 4f * u;
			obj.Scale = Vector2.One * (0.13f + 0.17f * num);
			obj.Modulate = new Color((i % 3 == 0) ? Colors.White : color, 1f - u * u);
		}
	}

	private void Charge(Vector2 fist, float t, float rush)
	{
		float num = Ease((t - 0.49f) / 0.22f);
		Sprite2D glow = _glow;
		Vector2 position = (_ring.Position = fist);
		glow.Position = position;
		_glow.Scale = Vector2.One * (num * 1.7f);
		float num2 = 54f - num * 39f;
		_ring.Scale = Vector2.One * num2;
		_ring.Width = 2f / num2;
		_glow.Modulate = new Color("ffdf75", num);
		_ring.Modulate = new Color("fbeea4", (1f - rush) * num);
		Pose pose = Poses[1];
		Vector2 vector2 = _actor.Position + (pose.RightFist - pose.Pivot) * new Vector2(_facing, 1f) * _scale;
		for (int i = 0; i < _flecks.Length; i++)
		{
			Sprite2D obj = _flecks[i];
			Vector2 vector3 = Vector2.FromAngle((float)i * 2.4f + num);
			obj.Position = vector2 + vector3 * (90f * (1f - num) + 16f) + new Vector2((0f - _facing) * rush * (float)(50 + i % 6 * 45), rush * (float)(i - 9) * 9f);
			obj.Rotation = vector3.Angle() * (1f - rush) + 0.3f;
			obj.Scale = new Vector2(0.11f + 0.56f * rush, 0.13f - 0.06f * rush);
			obj.Modulate = new Color((i % 3 == 0) ? "fff3bd" : "b2e661", num);
		}
	}

	internal void Hit(Creature[] targets)
	{
		try
		{
			VfxCmd.PlayOnCreatureCenters(targets, "vfx/vfx_heavy_blunt");
			NGame.Instance?.ScreenShake(ShakeStrength.Strong, ShakeDuration.Short);
			SfxCmd.PlayDamage(targets[0].Monster, targets[0].CurrentHp);
		}
		catch (Exception ex)
		{
			Log.Warn("[Viridis] Jirousu impact: " + ex.Message);
		}
	}

	public void Dispose()
	{
		_bird.SetTransformed(active: false);
		if (GodotObject.IsInstanceValid(_root))
		{
			_root.QueueFree();
		}
	}
}
