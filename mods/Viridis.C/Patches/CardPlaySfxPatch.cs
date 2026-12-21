using System.Collections.Concurrent;
using System.Text.Json;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Saves;
using Viridis.Cards;

namespace Viridis.Patches;

/// <summary>
/// 自定义出牌音效播放器：
/// 从 res://Viridis/B/audio/cards/&lt;snake_case_class&gt;.{ogg,mp3,wav} 按需加载并缓存音频流，
/// 支持 sfx_meta.json 逐卡配置音量增益（dB），并遵循游戏内主音量与音效音量设置。
/// </summary>
public static class CardPlaySfxPlayer
{
    public const string CardsAudioDir = $"{ModEntry.ResPath}/audio/cards";
    private const string MetaPath = $"{CardsAudioDir}/sfx_meta.json";

    private static readonly string[] Extensions = [".ogg", ".mp3", ".wav"];

    private sealed record CachedSfx(AudioStream? Stream, float VolumeDb);

    private static readonly ConcurrentDictionary<Type, CachedSfx> _cache = new();
    private static Dictionary<string, float>? _volumeDbBySnake;
    private static readonly object _metaLock = new();

    public static void TryPlay(CardModel card)
    {
        _ = TryPlayControllable(card);
    }

    public static AudioStreamPlayer? TryPlayControllable(CardModel card)
    {
        try
        {
            var entry = _cache.GetOrAdd(card.GetType(), LoadForCardType);
            if (entry.Stream is null)
                return null;

            float linear = ResolveGameSfxLinearVolume();
            if (linear <= 0.0005f)
                return null;

            float finalDb = Mathf.LinearToDb(linear) + entry.VolumeDb;
            return PlayOneShot(entry.Stream, finalDb);
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] CardPlaySfxPlayer.TryPlayControllable failed for {card.GetType().Name}: {ex}");
            return null;
        }
    }

    public static void StopPlayer(AudioStreamPlayer? player)
    {
        if (player is null || !GodotObject.IsInstanceValid(player))
            return;

        try
        {
            player.Stop();
            player.QueueFree();
        }
        catch
        {
        }
    }

    private static CachedSfx LoadForCardType(Type cardType)
    {
        string snake = JsonNamingPolicy.SnakeCaseLower.ConvertName(cardType.Name);

        foreach (string ext in Extensions)
        {
            string resPath = $"{CardsAudioDir}/{snake}{ext}";
            if (!Godot.FileAccess.FileExists(resPath))
                continue;

            byte[] bytes = Godot.FileAccess.GetFileAsBytes(resPath);
            if (bytes is null || bytes.Length == 0)
                continue;

            AudioStream? stream = ext switch
            {
                ".ogg" => AudioStreamOggVorbis.LoadFromBuffer(bytes),
                ".mp3" => AudioStreamMP3.LoadFromBuffer(bytes),
                ".wav" => AudioStreamWav.LoadFromBuffer(bytes),
                _ => null,
            };

            if (stream is not null)
            {
                float volDb = GetConfiguredVolumeDb(snake);
                return new CachedSfx(stream, volDb);
            }
        }

        return new CachedSfx(null, 0f);
    }

    private static float GetConfiguredVolumeDb(string snake)
    {
        var map = EnsureMetaLoaded();
        return map.TryGetValue(snake, out float db) ? Math.Clamp(db, -24f, 12f) : 0f;
    }

    private static Dictionary<string, float> EnsureMetaLoaded()
    {
        if (_volumeDbBySnake is not null)
            return _volumeDbBySnake;

        lock (_metaLock)
        {
            if (_volumeDbBySnake is not null)
                return _volumeDbBySnake;

            var dict = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (Godot.FileAccess.FileExists(MetaPath))
                {
                    string json = Godot.FileAccess.GetFileAsString(MetaPath);
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in doc.RootElement.EnumerateObject())
                        {
                            if (prop.Value.ValueKind == JsonValueKind.Object
                                && prop.Value.TryGetProperty("volume_db", out var volProp)
                                && volProp.TryGetSingle(out float db))
                            {
                                dict[prop.Name] = db;
                            }
                            else if (prop.Value.ValueKind == JsonValueKind.Number
                                && prop.Value.TryGetSingle(out float numDb))
                            {
                                dict[prop.Name] = numDb;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[{ModEntry.ModId}] Failed to parse {MetaPath}: {ex}");
            }

            _volumeDbBySnake = dict;
            return dict;
        }
    }

    private static float ResolveGameSfxLinearVolume()
    {
        try
        {
            var settings = SaveManager.Instance?.SettingsSave;
            if (settings is not null)
                return Math.Clamp(settings.VolumeMaster * settings.VolumeSfx, 0f, 1f);
        }
        catch
        {
            // Fallback to full volume if SettingsSave is unavailable
        }
        return 1f;
    }

    private static AudioStreamPlayer? PlayOneShot(AudioStream stream, float volumeDb)
    {
        Node? parent = NGame.Instance;
        if (parent is null || !GodotObject.IsInstanceValid(parent))
            parent = (Engine.GetMainLoop() as SceneTree)?.Root;
        if (parent is null || !GodotObject.IsInstanceValid(parent))
            return null;

        var player = new AudioStreamPlayer
        {
            Stream = stream,
            VolumeDb = volumeDb,
            Bus = new StringName("Master"),
            Autoplay = false,
        };
        player.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(player))
                player.QueueFree();
        };

        parent.AddChild(player);
        player.Play();
        return player;
    }
}

/// <summary>小松绿卡牌打出时播放对应的自定义出牌音效（若有配置）。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
public static class CardPlaySfxPatch
{
    [HarmonyPrefix]
    public static void Prefix(CardModel __instance)
    {
        if (__instance is CultivateCard)
            CardPlaySfxPlayer.TryPlay(__instance);
    }
}
