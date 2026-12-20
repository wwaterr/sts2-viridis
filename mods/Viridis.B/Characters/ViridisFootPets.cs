using System.Collections.Concurrent;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using Viridis.Cards;
using Viridis.Hype;

namespace Viridis.Characters;

/// <summary>
/// 小松绿（Viridis）战斗脚边 4 只不同体型的鸟类小宠物表现层：
/// - 仅在角色为 <see cref="ViridisCharacter"/> 时挂载到其 <see cref="NCreatureVisuals"/>（地面基线 y = 0）；
/// - 平时在各自活动半径内随机原地/小幅蹦跳；
/// - 玩家打出“考子”或“反踩”相关卡牌时，4 只小宠物同步高跳欢呼。
/// </summary>
public static class ViridisFootPetsManager
{
    public const string LayerNodeName = "ViridisFootPetsLayer";

    private const string PetArtRoot = $"{ModEntry.ResPath}/characters/viridis/pets";
    private const string PetFrontPath = $"{PetArtRoot}/pet_front.ctex";
    private const string PetSidePath = $"{PetArtRoot}/pet_side.ctex";

    // Both 256x256 RGBA textures have feet aligned at y=243; with Centered=true (center y=128),
    // Offset=(0, -115) places the bottom foot pivot directly on local y=0 so scale/rotation pivot at the feet.
    private static readonly Vector2 PetFootPivotOffset = new(0f, -115f);

    private const float MaxTiltRadians = 6f * MathF.PI / 180f;
    private const float IdleWaitMin = 1.4f;
    private const float IdleWaitMax = 4.2f;
    private const float InitialWaitMin = 0.55f;
    private const float InitialWaitMax = 2.6f;

    private static Texture2D? _petFrontTex;
    private static Texture2D? _petSideTex;
    private static Texture2D? _shadowTex;
    private static bool _loggedMissingTextures;

    private static readonly Dictionary<ulong, ViridisFootPetsLayer> _layersByVisualsId = new();
    private static readonly ConcurrentDictionary<Type, bool> _kaoziOrAntiStompCardCache = new();

    private static readonly string[] DynamicVarSubstrings =
    [
        "Kaozi",
        "AntiStomp",
        "MuleDuty",
        "PteridophyteTears",
    ];

    private static readonly string[] DescriptionSubstrings =
    [
        "考子",
        "反踩",
        "Kaozi",
        "Anti-Stomp",
        "考子姿态",
        "黑子姿态",
        "Kaozi Stance",
        "Hater Stance",
    ];

    private readonly record struct PetSpec(
        string Name,
        bool UseSideTexture,
        float BaseScale,
        float HomeX,
        float GroundY,
        int ZIndex,
        float LeashX,
        bool DefaultFlipH);

    // 4 distinct sizes (~49px..92px height vs Viridis ~304px), arranged in x=[-115, +115], y=[-6, +10].
    // 2 behind/left (lower Z-index), 2 in front/right (higher Z-index), mixing pet_front and pet_side.
    private static readonly PetSpec[] DefaultPetSpecs =
    [
        new("PetLarge",    UseSideTexture: true,  BaseScale: 0.40f, HomeX: -96f, GroundY: -6f, ZIndex: -1, LeashX: 15f, DefaultFlipH: false),
        new("PetMedSmall", UseSideTexture: false, BaseScale: 0.26f, HomeX: -48f, GroundY: -2f, ZIndex: -1, LeashX: 12f, DefaultFlipH: false),
        new("PetMedLarge", UseSideTexture: true,  BaseScale: 0.32f, HomeX:  58f, GroundY:  6f, ZIndex:  1, LeashX: 14f, DefaultFlipH: false),
        new("PetTiny",     UseSideTexture: false, BaseScale: 0.21f, HomeX: 102f, GroundY: 10f, ZIndex:  2, LeashX: 12f, DefaultFlipH: false),
    ];

    public static void Attach(NCreature creatureNode)
    {
        try
        {
            if (creatureNode is null || !GodotObject.IsInstanceValid(creatureNode))
                return;

            Creature? creature = creatureNode.Entity;
            if (creature is null || !creature.IsPlayer || creature.Player is not { } player)
                return;

            if (player.Character is not ViridisCharacter)
                return;

            Node2D? host = creatureNode.Visuals;
            if (host is null || !GodotObject.IsInstanceValid(host))
                return;

            ulong hostId = host.GetInstanceId();
            if (_layersByVisualsId.TryGetValue(hostId, out var existing))
            {
                if (existing.IsValid)
                {
                    existing.Player = player;
                    return;
                }

                existing.Dispose();
                _layersByVisualsId.Remove(hostId);
            }

            if (host.GetNodeOrNull<Node>(LayerNodeName) is { } staleNode && GodotObject.IsInstanceValid(staleNode))
                staleNode.QueueFree();

            EnsureTextures();
            if (_petFrontTex is null && _petSideTex is null)
                return;

            var layer = new ViridisFootPetsLayer(hostId, host, player, _petFrontTex, _petSideTex, _shadowTex);
            _layersByVisualsId[hostId] = layer;
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] ViridisFootPetsManager.Attach failed: {ex}");
        }
    }

    public static void OnCardPlayed(CardModel? card)
    {
        try
        {
            if (card is null || card.Owner is not { } owner || _layersByVisualsId.Count == 0)
                return;

            List<ViridisFootPetsLayer>? matchingLayers = null;
            List<ulong>? deadKeys = null;

            foreach (var kv in _layersByVisualsId)
            {
                if (!kv.Value.IsValid)
                {
                    deadKeys ??= new List<ulong>();
                    deadKeys.Add(kv.Key);
                    continue;
                }

                if (ReferenceEquals(kv.Value.Player, owner))
                {
                    matchingLayers ??= new List<ViridisFootPetsLayer>();
                    matchingLayers.Add(kv.Value);
                }
            }

            if (deadKeys is not null)
            {
                foreach (ulong key in deadKeys)
                {
                    if (_layersByVisualsId.Remove(key, out var dead))
                        dead.Dispose();
                }
            }

            if (matchingLayers is null || matchingLayers.Count == 0)
                return;

            if (!IsKaoziOrAntiStompCard(card))
                return;

            foreach (var layer in matchingLayers)
                layer.TriggerSynchronizedJump();
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] ViridisFootPetsManager.OnCardPlayed failed: {ex}");
        }
    }

    public static bool IsKaoziOrAntiStompCard(CardModel card)
    {
        if (card is null)
            return false;

        return _kaoziOrAntiStompCardCache.GetOrAdd(card.GetType(), _ => EvaluateKaoziOrAntiStompCard(card));
    }

    private static bool EvaluateKaoziOrAntiStompCard(CardModel card)
    {
        try
        {
            // (d) Indirect Kaozi / Anti-Stomp generators
            if (card is WeeklySchedule or CuteCommotion or LinDaiLv)
                return true;

            // (a) Keywords / CanonicalKeywords
            if (card.Keywords is { } keywords && HasPolarityKeyword(keywords))
                return true;

            if (card.CanonicalKeywords is { } canonicalKeywords && HasPolarityKeyword(canonicalKeywords))
                return true;

            // (b) DynamicVars keys
            if (card.DynamicVars?.Keys is { } keys)
            {
                foreach (string key in keys)
                {
                    if (string.IsNullOrEmpty(key))
                        continue;

                    for (int i = 0; i < DynamicVarSubstrings.Length; i++)
                    {
                        if (key.Contains(DynamicVarSubstrings[i], StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }

            // (c) Description raw text
            string? rawText = card.Description?.GetRawText();
            if (!string.IsNullOrEmpty(rawText))
            {
                for (int i = 0; i < DescriptionSubstrings.Length; i++)
                {
                    if (rawText.Contains(DescriptionSubstrings[i], StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] EvaluateKaoziOrAntiStompCard failed for {card.GetType().Name}: {ex}");
        }

        return false;
    }

    private static bool HasPolarityKeyword(IEnumerable<MegaCrit.Sts2.Core.Entities.Cards.CardKeyword> keywords)
    {
        var kaozi = KaoziKeyword.Value;
        var antiStomp = AntiStompKeyword.Value;
        var kaoziStance = KaoziStanceKeyword.Value;
        var haterStance = HaterStanceKeyword.Value;

        foreach (var kw in keywords)
        {
            if (kw == kaozi || kw == antiStomp || kw == kaoziStance || kw == haterStance)
                return true;
        }

        return false;
    }

    public static void Reset()
    {
        foreach (var layer in _layersByVisualsId.Values.ToList())
            layer.DestroyAndFree();

        _layersByVisualsId.Clear();
    }

    internal static void Unregister(ulong hostId, ViridisFootPetsLayer layer)
    {
        if (_layersByVisualsId.TryGetValue(hostId, out var current) && ReferenceEquals(current, layer))
            _layersByVisualsId.Remove(hostId);
    }

    private static void EnsureTextures()
    {
        _petFrontTex ??= GD.Load<Texture2D>(PetFrontPath);
        _petSideTex ??= GD.Load<Texture2D>(PetSidePath);
        _shadowTex ??= CreateSoftShadowEllipseTexture();

        if (_petFrontTex is null && _petSideTex is null && !_loggedMissingTextures)
        {
            _loggedMissingTextures = true;
            Log.Warn($"[{ModEntry.ModId}] Foot pet textures not found at {PetFrontPath} / {PetSidePath}.");
        }
    }

    private static ImageTexture CreateSoftShadowEllipseTexture()
    {
        const int width = 64;
        const int height = 32;
        var img = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);

        float cx = (width - 1) * 0.5f;
        float cy = (height - 1) * 0.5f;
        float invRx = 1f / (width * 0.46f);
        float invRy = 1f / (height * 0.44f);

        for (int y = 0; y < height; y++)
        {
            float dy = (y - cy) * invRy;
            float dy2 = dy * dy;

            for (int x = 0; x < width; x++)
            {
                float dx = (x - cx) * invRx;
                float r2 = dx * dx + dy2;
                if (r2 >= 1f)
                {
                    img.SetPixel(x, y, Colors.Transparent);
                    continue;
                }

                float falloff = 1f - r2;
                float alpha = 0.42f * falloff * falloff;
                img.SetPixel(x, y, new Color(0.04f, 0.08f, 0.05f, alpha));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>
    /// 管理单名 Viridis 角色脚边 4 只小宠物的 Node2D 容器与每帧动画状态。
    /// 注：本项目使用 Microsoft.NET.Sdk（未启用 Godot.SourceGenerators），因此使用原生 Node2D 容器并订阅
    /// <see cref="SceneTree.ProcessFrame"/> 驱动每帧更新，确保在运行时稳定执行且退出树时自动释放。
    /// </summary>
    internal sealed class ViridisFootPetsLayer : IDisposable
    {
        private enum PetState
        {
            Idle,
            StaggerWait,
            Anticipation,
            Airborne,
            Landing,
        }

        private sealed class PetActor
        {
            public required PetSpec Spec;
            public required Node2D Anchor;
            public required Sprite2D Shadow;
            public required Sprite2D Sprite;
            public required Vector2 BaseShadowScale;
            public required float NormalHopHeight;
            public required float NormalAirDuration;

            public PetState State = PetState.Idle;
            public float CurrentX;
            public float StartX;
            public float TargetX;
            public float CurrentAirHeight;
            public float LaunchAirHeight;

            public float StateTimer;
            public float StateDuration;
            public float IdleWaitTimer;
            public float BreathPhase;
            public float BreathSpeed;

            public float ActiveHopHeight;
            public float ActiveAirDuration;
            public float ActiveTiltRad;
            public bool IsSyncedJump;
        }

        private readonly ulong _hostId;
        private readonly Node2D _root;
        private readonly List<PetActor> _pets = new(4);
        private readonly Random _rng = new();
        private SceneTree? _subscribedTree;
        private bool _disposed;

        public Player Player { get; set; }

        public bool IsValid => !_disposed && GodotObject.IsInstanceValid(_root);

        public ViridisFootPetsLayer(
            ulong hostId,
            Node2D hostVisuals,
            Player player,
            Texture2D? frontTex,
            Texture2D? sideTex,
            Texture2D? shadowTex)
        {
            _hostId = hostId;
            Player = player;

            _root = new Node2D
            {
                Name = LayerNodeName,
                Position = Vector2.Zero,
                ZIndex = 0,
                ZAsRelative = true,
            };

            foreach (var spec in DefaultPetSpecs)
            {
                Texture2D? tex = spec.UseSideTexture ? (sideTex ?? frontTex) : (frontTex ?? sideTex);
                if (tex is null)
                    continue;

                var anchor = new Node2D
                {
                    Name = spec.Name,
                    Position = new Vector2(spec.HomeX, spec.GroundY),
                    ZIndex = spec.ZIndex,
                    ZAsRelative = true,
                };

                var baseShadowScale = new Vector2(spec.BaseScale * 2.25f, spec.BaseScale * 1.15f);
                var shadow = new Sprite2D
                {
                    Name = "Shadow",
                    Texture = shadowTex,
                    Centered = true,
                    Position = new Vector2(0f, 1.5f),
                    Scale = baseShadowScale,
                };
                anchor.AddChild(shadow);

                var sprite = new Sprite2D
                {
                    Name = "Sprite",
                    Texture = tex,
                    Centered = true,
                    Offset = PetFootPivotOffset,
                    Position = Vector2.Zero,
                    Scale = new Vector2(spec.BaseScale, spec.BaseScale),
                    FlipH = spec.DefaultFlipH,
                };
                anchor.AddChild(sprite);

                _root.AddChild(anchor);

                float sizeT = Mathf.Clamp((spec.BaseScale - 0.21f) / (0.40f - 0.21f), 0f, 1f);
                var actor = new PetActor
                {
                    Spec = spec,
                    Anchor = anchor,
                    Shadow = shadow,
                    Sprite = sprite,
                    BaseShadowScale = baseShadowScale,
                    NormalHopHeight = Mathf.Lerp(21f, 34f, sizeT),
                    NormalAirDuration = Mathf.Lerp(0.32f, 0.42f, sizeT),
                    CurrentX = spec.HomeX,
                    StartX = spec.HomeX,
                    TargetX = spec.HomeX,
                    IdleWaitTimer = NextFloat(InitialWaitMin, InitialWaitMax),
                    BreathPhase = NextFloat(0f, MathF.Tau),
                    BreathSpeed = NextFloat(2.2f, 3.1f),
                };
                _pets.Add(actor);
            }

            _root.TreeEntered += OnTreeEntered;
            _root.TreeExiting += OnTreeExiting;

            hostVisuals.AddChild(_root);

            if (_root.IsInsideTree())
                SubscribeToTree();
        }

        public void TriggerSynchronizedJump()
        {
            if (!IsValid)
                return;

            for (int i = 0; i < _pets.Count; i++)
            {
                var pet = _pets[i];

                // Clamp current X to leash and keep target tightly near home X so repeated jumps never drift.
                pet.CurrentX = ClampToLeash(pet.Spec, pet.CurrentX);
                pet.StartX = pet.CurrentX;
                pet.TargetX = ClampToLeash(
                    pet.Spec,
                    Mathf.Lerp(pet.CurrentX, pet.Spec.HomeX, 0.4f) + NextFloat(-5f, 5f));

                if (pet.Spec.UseSideTexture)
                    pet.Sprite.FlipH = false; // Face right together during enthusiastic cheer jump.

                pet.IsSyncedJump = true;
                pet.LaunchAirHeight = pet.CurrentAirHeight;
                pet.ActiveHopHeight = pet.NormalHopHeight * NextFloat(1.48f, 1.60f);
                pet.ActiveAirDuration = pet.NormalAirDuration * 1.15f;
                pet.ActiveTiltRad = ((i & 1) == 0 ? 1f : -1f) * NextFloat(0.65f, 1.0f) * MaxTiltRadians;

                float stagger = NextFloat(0f, 0.05f);
                if (stagger > 0.004f)
                {
                    pet.State = PetState.StaggerWait;
                    pet.StateTimer = 0f;
                    pet.StateDuration = stagger;
                }
                else
                {
                    BeginAnticipation(pet);
                }
            }
        }

        public void DestroyAndFree()
        {
            if (GodotObject.IsInstanceValid(_root))
                _root.QueueFree();

            Dispose();
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            UnsubscribeFromTree();
            Unregister(_hostId, this);
        }

        private void OnTreeEntered()
        {
            if (!_disposed)
                SubscribeToTree();
        }

        private void OnTreeExiting()
        {
            Dispose();
        }

        private void SubscribeToTree()
        {
            if (_disposed || !GodotObject.IsInstanceValid(_root))
                return;

            SceneTree? tree = _root.GetTree();
            if (tree is null || !GodotObject.IsInstanceValid(tree))
                return;

            if (ReferenceEquals(_subscribedTree, tree))
                return;

            UnsubscribeFromTree();
            _subscribedTree = tree;
            _subscribedTree.ProcessFrame += OnProcessFrame;
        }

        private void UnsubscribeFromTree()
        {
            if (_subscribedTree is not null)
            {
                if (GodotObject.IsInstanceValid(_subscribedTree))
                    _subscribedTree.ProcessFrame -= OnProcessFrame;

                _subscribedTree = null;
            }
        }

        private void OnProcessFrame()
        {
            if (_disposed || !GodotObject.IsInstanceValid(_root))
            {
                Dispose();
                return;
            }

            if (!_root.IsInsideTree() || !_root.IsVisibleInTree())
                return;

            double rawDelta = _root.GetProcessDeltaTime();
            float dt = (float)Math.Clamp(rawDelta, 0.0, 0.05);
            if (dt <= 0f)
                return;

            ProcessPets(dt);
        }

        private void ProcessPets(float dt)
        {
            for (int i = 0; i < _pets.Count; i++)
            {
                var pet = _pets[i];
                if (!GodotObject.IsInstanceValid(pet.Anchor) || !GodotObject.IsInstanceValid(pet.Sprite))
                    continue;

                UpdatePet(pet, dt);
            }
        }

        private void UpdatePet(PetActor pet, float dt)
        {
            float squashX = 1f;
            float squashY = 1f;
            float rotation = 0f;

            switch (pet.State)
            {
                case PetState.Idle:
                {
                    pet.CurrentAirHeight = 0f;
                    pet.BreathPhase += dt * pet.BreathSpeed;
                    float breath = MathF.Sin(pet.BreathPhase) * 0.018f;
                    squashX = 1f - breath * 0.6f;
                    squashY = 1f + breath;

                    pet.IdleWaitTimer -= dt;
                    if (pet.IdleWaitTimer <= 0f)
                        StartIdleHop(pet);
                    break;
                }

                case PetState.StaggerWait:
                {
                    pet.StateTimer += dt;
                    // Smoothly ease any residual airborne height toward ground before launching synced jump.
                    if (pet.CurrentAirHeight > 0f)
                        pet.CurrentAirHeight = Mathf.MoveToward(pet.CurrentAirHeight, 0f, dt * 180f);

                    float t = pet.StateDuration > 0f ? Math.Clamp(pet.StateTimer / pet.StateDuration, 0f, 1f) : 1f;
                    squashX = Mathf.Lerp(1f, 1.08f, t);
                    squashY = Mathf.Lerp(1f, 0.92f, t);

                    if (pet.StateTimer >= pet.StateDuration)
                        BeginAnticipation(pet);
                    break;
                }

                case PetState.Anticipation:
                {
                    pet.StateTimer += dt;
                    if (pet.CurrentAirHeight > 0f)
                        pet.CurrentAirHeight = Mathf.MoveToward(pet.CurrentAirHeight, 0f, dt * 240f);

                    float t = pet.StateDuration > 0f ? Math.Clamp(pet.StateTimer / pet.StateDuration, 0f, 1f) : 1f;
                    float ease = MathF.Sin(t * MathF.PI * 0.5f);
                    float maxSquash = pet.IsSyncedJump ? 0.22f : 0.12f;
                    squashX = 1f + maxSquash * ease;
                    squashY = 1f - maxSquash * ease;

                    if (pet.StateTimer >= pet.StateDuration)
                    {
                        pet.LaunchAirHeight = pet.CurrentAirHeight;
                        pet.State = PetState.Airborne;
                        pet.StateTimer = 0f;
                        pet.StateDuration = pet.ActiveAirDuration;
                    }
                    break;
                }

                case PetState.Airborne:
                {
                    pet.StateTimer += dt;
                    float t = pet.StateDuration > 0f ? Math.Clamp(pet.StateTimer / pet.StateDuration, 0f, 1f) : 1f;

                    // Parabolic ground-to-ground arc; blend any residual launch height cleanly to zero.
                    float parabola = 4f * t * (1f - t);
                    float residual = pet.LaunchAirHeight * (1f - t) * (1f - t);
                    pet.CurrentAirHeight = parabola * pet.ActiveHopHeight + residual;

                    // Smooth horizontal step within leash.
                    float smoothT = t * t * (3f - 2f * t);
                    pet.CurrentX = ClampToLeash(pet.Spec, Mathf.Lerp(pet.StartX, pet.TargetX, smoothT));

                    // Stretch during ascent/descent, slightly fuller at apex for lively cartoon bounce.
                    float speedFactor = MathF.Abs(1f - 2f * t); // 1 at takeoff/land, 0 at apex
                    float apexFactor = MathF.Sin(t * MathF.PI); // 1 at apex
                    float stretchAmt = pet.IsSyncedJump
                        ? (0.16f * speedFactor + 0.06f * apexFactor)
                        : (0.09f * speedFactor + 0.03f * apexFactor);
                    squashX = 1f - stretchAmt * 0.72f;
                    squashY = 1f + stretchAmt;

                    rotation = pet.ActiveTiltRad * MathF.Sin(t * MathF.PI);

                    if (t >= 1f)
                    {
                        pet.CurrentAirHeight = 0f;
                        pet.CurrentX = ClampToLeash(pet.Spec, pet.TargetX);
                        pet.State = PetState.Landing;
                        pet.StateTimer = 0f;
                        pet.StateDuration = pet.IsSyncedJump ? 0.15f : 0.10f;
                    }
                    break;
                }

                case PetState.Landing:
                {
                    pet.CurrentAirHeight = 0f;
                    pet.StateTimer += dt;
                    float t = pet.StateDuration > 0f ? Math.Clamp(pet.StateTimer / pet.StateDuration, 0f, 1f) : 1f;

                    // Quick squash impact followed by elastic recovery back to (1, 1).
                    float impact = pet.IsSyncedJump ? 0.24f : 0.14f;
                    float wave = MathF.Sin(t * MathF.PI * 1.35f) * (1f - t);
                    float squash = impact * wave;
                    squashX = 1f + squash;
                    squashY = 1f - squash;

                    if (t >= 1f)
                    {
                        pet.State = PetState.Idle;
                        pet.StateTimer = 0f;
                        pet.IsSyncedJump = false;
                        pet.IdleWaitTimer = NextFloat(IdleWaitMin, IdleWaitMax);
                        squashX = 1f;
                        squashY = 1f;
                    }
                    break;
                }
            }

            // Ground anchor stays strictly on GroundY; vertical jump offset applies only to Sprite.
            pet.Anchor.Position = new Vector2(pet.CurrentX, pet.Spec.GroundY);
            pet.Sprite.Position = new Vector2(0f, -pet.CurrentAirHeight);
            pet.Sprite.Scale = new Vector2(pet.Spec.BaseScale * squashX, pet.Spec.BaseScale * squashY);
            pet.Sprite.Rotation = rotation;

            if (GodotObject.IsInstanceValid(pet.Shadow))
            {
                float heightNorm = Math.Clamp(pet.CurrentAirHeight / 52f, 0f, 1f);
                float groundSquashBoost = pet.CurrentAirHeight <= 0.5f ? (0.5f + 0.5f * squashX) : 1f;
                float scaleFactor = Mathf.Lerp(1.0f, 0.58f, heightNorm) * groundSquashBoost;
                float alphaFactor = Mathf.Lerp(1.0f, 0.45f, heightNorm);

                pet.Shadow.Scale = pet.BaseShadowScale * scaleFactor;
                pet.Shadow.Modulate = new Color(1f, 1f, 1f, alphaFactor);
            }
        }

        private void StartIdleHop(PetActor pet)
        {
            pet.IsSyncedJump = false;
            pet.StartX = ClampToLeash(pet.Spec, pet.CurrentX);

            // Choose a small lateral step within the pet's leash around HomeX.
            float minX = pet.Spec.HomeX - pet.Spec.LeashX;
            float maxX = pet.Spec.HomeX + pet.Spec.LeashX;
            float candidateX = NextFloat(minX, maxX);
            if (MathF.Abs(candidateX - pet.StartX) < 4f)
            {
                float dir = pet.StartX >= pet.Spec.HomeX ? -1f : 1f;
                candidateX = Math.Clamp(pet.StartX + dir * NextFloat(5f, 11f), minX, maxX);
            }

            pet.TargetX = candidateX;
            float deltaX = pet.TargetX - pet.StartX;

            if (pet.Spec.UseSideTexture && MathF.Abs(deltaX) > 2f)
                pet.Sprite.FlipH = deltaX < 0f;

            pet.ActiveHopHeight = pet.NormalHopHeight * NextFloat(0.90f, 1.08f);
            pet.ActiveAirDuration = pet.NormalAirDuration * NextFloat(0.94f, 1.06f);
            float tiltDir = MathF.Abs(deltaX) > 1.5f ? MathF.Sign(deltaX) : (_rng.Next(2) == 0 ? 1f : -1f);
            pet.ActiveTiltRad = tiltDir * NextFloat(0.55f, 1.0f) * MaxTiltRadians;

            BeginAnticipation(pet);
        }

        private static void BeginAnticipation(PetActor pet)
        {
            pet.State = PetState.Anticipation;
            pet.StateTimer = 0f;
            pet.StateDuration = pet.IsSyncedJump ? 0.055f : 0.065f;
        }

        private static float ClampToLeash(PetSpec spec, float x)
            => Math.Clamp(x, spec.HomeX - spec.LeashX, spec.HomeX + spec.LeashX);

        private float NextFloat(float min, float max)
            => min + (float)_rng.NextDouble() * (max - min);
    }
}

/// <summary>战斗角色节点初始化完成时，为小松绿挂载脚边小宠物层。</summary>
[HarmonyPatch(typeof(NCreature), nameof(NCreature._Ready))]
public static class ViridisFootPetsCreatureReadyPatch
{
    [HarmonyPostfix]
    public static void Postfix(NCreature __instance)
    {
        ViridisFootPetsManager.Attach(__instance);
    }
}

/// <summary>战斗 UI 注销时清理所有脚边小宠物容器。</summary>
[HarmonyPatch(typeof(NCombatUi), nameof(NCombatUi.Deactivate))]
public static class ViridisFootPetsCombatDeactivatePatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        ViridisFootPetsManager.Reset();
    }
}

/// <summary>打出“考子”或“反踩”相关卡牌时，触发脚边 4 只小宠物同步高跳。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
public static class ViridisFootPetsCardPlayPatch
{
    [HarmonyPrefix]
    public static void Prefix(CardModel __instance)
    {
        ViridisFootPetsManager.OnCardPlayed(__instance);
    }
}
