using MegaCrit.Sts2.Core.Logging;
using STS2RitsuLib.Data;
using STS2RitsuLib.Settings;
using STS2RitsuLib.Utils.Persistence;

namespace Viridis.Config;

/// <summary>小松绿卡牌立绘套装选项。</summary>
public enum CardArtSet
{
    /// <summary>第一套：默认卡绘（assets/images/cards/）。</summary>
    Default = 0,

    /// <summary>第二套：梗图卡绘（assets/images/cards_alt/），缺图时自动回退第一套。</summary>
    Alternate = 1,
}

/// <summary>考子 / 反踩核心规则模式。</summary>
public enum HypeRuleMode
{
    /// <summary>完整模式：异极抵消时双倍获得、失去考子得格挡、失去反踩得活力、显示格挡/活力徽章。</summary>
    Full = 0,

    /// <summary>简洁模式：1:1 抵消、无失层格挡/活力、无格挡/活力徽章。</summary>
    Simple = 1,
}

/// <summary>百科大全的调试显示模式。</summary>
public enum CompendiumDebugMode
{
    /// <summary>按真实存档进度显示。</summary>
    Default = 0,

    /// <summary>全部按已遇见显示，但不改写存档。</summary>
    AllSeen = 1,

    /// <summary>全部按未遇见显示，用于调试。</summary>
    AllUnseen = 2,
}


/// <summary>小松绿模组持久化配置数据。</summary>
public sealed class ViridisConfigData
{
    // 没有此字段的旧配置与全新配置都使用默认名称。
    public bool StreamerMode { get; set; } = true;

    public bool JirousuEnabled { get; set; } = false;

    public bool CultivatePlayOverlapOnly { get; set; } = true;
    public bool CultivateOverlapOnly { get; set; } = true;

    public HypeRuleMode HypeRuleMode { get; set; } = HypeRuleMode.Full;

    public CardArtSet CardArtSet { get; set; } = CardArtSet.Default;

    /// <summary>是否允许通过栽培收获获得多人模式专属卡。</summary>
    public bool AllowMultiplayerCardsInCultivate { get; set; } = false;

    // 早期单版用布尔开关，后续按钮版没有保存此项。新字段优先，缺省全部显示。
    private CompendiumDebugMode? _mode;
    public CompendiumDebugMode CompendiumMode
    {
        get => _mode ?? CompendiumDebugMode.AllSeen;
        set => _mode = Enum.IsDefined(value) ? value : CompendiumDebugMode.AllSeen;
    }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public bool? CompendiumAllSeen
    {
        get => null;
        set
        {
            if (value.HasValue)
                _mode ??= value.Value ? CompendiumDebugMode.AllSeen : CompendiumDebugMode.Default;
        }
    }

    /// <summary>单独控制隔离乐曲卡。</summary>
    public bool ShowIsolatedSongCardsInLibrary { get; set; } = false;
}

/// <summary>
/// 小松绿模组配置入口：基于 RitsuLib ModDataStore 与 ModSettingsRegistry 注册原生设置页，
/// 支持在游戏内「模组设置」中随时切换第一套 / 第二套卡绘、考子/反踩规则模式与百科大全全遇见显示。
/// </summary>
public static class ViridisSettings
{
    private const string DataKey = "viridis_demo_config";
    private const string SettingsPageId = "viridis_demo";

    private static bool _initialized;
    private static IModSettingsValueBinding<HypeRuleMode>? _hypeRuleModeBinding;
    internal static bool IsInitialized => _initialized;

    public static bool StreamerMode
    {
        get
        {
            if (!_initialized)
                return true;

            try
            {
                return ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).StreamerMode;
            }
            catch
            {
                return true;
            }
        }
    }

    public static HypeRuleMode HypeRuleMode
    {
        get
        {
            if (!_initialized)
                return HypeRuleMode.Full;

            try
            {
                var mode = ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).HypeRuleMode;
                return Enum.IsDefined(mode) ? mode : HypeRuleMode.Full;
            }
            catch
            {
                return HypeRuleMode.Full;
            }
        }
    }

    public static bool IsFullHypeMode => HypeRuleMode == HypeRuleMode.Full;

    public static void SetHypeRuleMode(HypeRuleMode mode)
    {
        if (!Enum.IsDefined(mode))
            mode = HypeRuleMode.Full;

        if (!_initialized)
        {
            Defaults.HypeRuleMode = mode;
            return;
        }

        try
        {
            if (_hypeRuleModeBinding is not null)
            {
                _hypeRuleModeBinding.Write(mode);
                _hypeRuleModeBinding.Save();
            }
            else
            {
                var store = ModDataStore.For(ModEntry.ModId);
                store.Get<ViridisConfigData>(DataKey).HypeRuleMode = mode;
                store.Save(DataKey);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] SetHypeRuleMode failed: {ex}");
        }
    }

    public static CardArtSet CurrentCardArtSet
    {
        get
        {
            if (!_initialized)
                return CardArtSet.Default;

            try
            {
                return ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).CardArtSet;
            }
            catch
            {
                return CardArtSet.Default;
            }
        }
    }

    public static bool UseAlternateCardArt => CurrentCardArtSet == CardArtSet.Alternate;

    /// <summary>只保存模组显示偏好，不改变游戏中的发现进度。</summary>
    public static CompendiumDebugMode CompendiumMode => _initialized
        ? ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).CompendiumMode
        : CompendiumDebugMode.Default;

    public static bool AllowMultiplayerCardsInCultivate
    {
        get
        {
            if (!_initialized)
                return false;

            try
            {
                return ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).AllowMultiplayerCardsInCultivate;
            }
            catch
            {
                return false;
            }
        }
    }

    public static bool ShowIsolatedSongCardsInLibrary
    {
        get
        {
            if (!_initialized)
                return false;

            try
            {
                return ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).ShowIsolatedSongCardsInLibrary;
            }
            catch
            {
                return false;
            }
        }
    }

    private static readonly ViridisConfigData Defaults = new();

    internal static ViridisConfigData Preferences
    {
        get
        {
            if (!_initialized) return Defaults;
            try { return ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey); }
            catch { return Defaults; }
        }
    }

    public static void Initialize()
    {
        if (_initialized)
            return;

        try
        {
            var store = ModDataStore.For(ModEntry.ModId);
            store.Register(
                DataKey,
                "demo_settings.json",
                SaveScope.Global,
                () => new ViridisConfigData());

            if (!store.IsGlobalInitialized)
                store.InitializeGlobal();

            var streamerBinding = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId,
                DataKey,
                data => data.StreamerMode,
                (data, value) => data.StreamerMode = value);

            var jirousu = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId, DataKey, d => d.JirousuEnabled, (d, v) => d.JirousuEnabled = v);
            var playOverlapOnly = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId, DataKey, d => d.CultivatePlayOverlapOnly, (d, v) => d.CultivatePlayOverlapOnly = v);
            var overlapOnly = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId, DataKey, d => d.CultivateOverlapOnly, (d, v) => d.CultivateOverlapOnly = v);

            var hypeRuleModeBinding = ModSettingsBindings.Global<ViridisConfigData, HypeRuleMode>(
                ModEntry.ModId,
                DataKey,
                data => data.HypeRuleMode,
                (data, value) => data.HypeRuleMode = value);
            _hypeRuleModeBinding = hypeRuleModeBinding;

            var artSetBinding = ModSettingsBindings.Global<ViridisConfigData, CardArtSet>(
                ModEntry.ModId,
                DataKey,
                data => data.CardArtSet,
                (data, value) => data.CardArtSet = value);

            var allowMultiplayerCultivateBinding = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId,
                DataKey,
                data => data.AllowMultiplayerCardsInCultivate,
                (data, value) => data.AllowMultiplayerCardsInCultivate = value);

            var compendiumBinding = ModSettingsBindings.Global<ViridisConfigData, CompendiumDebugMode>(
                ModEntry.ModId,
                DataKey,
                data => data.CompendiumMode,
                (data, value) => data.CompendiumMode = value);

            var showIsolatedSongCardsBinding = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId,
                DataKey,
                data => data.ShowIsolatedSongCardsInLibrary,
                (data, value) => data.ShowIsolatedSongCardsInLibrary = value);

            ModSettingsRegistry.Register(ModEntry.ModId, page =>
            {
                page.WithModDisplayName(ModSettingsText.LocString(
                        "card_keywords",
                        "VIRIDIS_SETTINGS_FUSION_MOD_NAME",
                        "小松绿 Viridis"))
                    .WithTitle(ModSettingsText.LocString(
                        "card_keywords",
                        "VIRIDIS_SETTINGS_FUSION_PAGE_TITLE",
                        "小松绿"))
                    .WithDescription(ModSettingsText.LocString(
                        "card_keywords",
                        "VIRIDIS_SETTINGS_FUSION_PAGE_DESC",
                        "调整小松绿模组的外观与显示偏好。"))
                    .AddSection("streamer", section =>
                    {
                        section.WithTitle(ModSettingsText.LocString(
                                "card_keywords", "VIRIDIS_SETTINGS_STREAMER_SECTION.title", "直播设置"))
                            .AddToggle(
                                "streamer_mode",
                                ModSettingsText.LocString(
                                    "card_keywords", "VIRIDIS_SETTINGS_STREAMER_MODE.label", "主播模式"),
                                streamerBinding,
                                description: ModSettingsText.LocString(
                                    "card_keywords", "VIRIDIS_SETTINGS_STREAMER_MODE.description",
                                    "假如你是主播，千万千万千万千万不要关闭该模式，否则可能造成严重后果。"));
                    })
                    .AddSection("card_art", section =>
                    {
                        section.WithTitle(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_FUSION_ART_SECTION.title",
                                "卡绘外观"))
                            .WithDescription(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_FUSION_ART_SECTION.description",
                                "切换卡牌使用的立绘方案。"))
                            .AddEnumChoice(
                                "card_art_set",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_FUSION_CARD_ART_SET.label",
                                    "卡绘方案"),
                                artSetBinding,
                                optionLabelFactory: set => set switch
                                {
                                    CardArtSet.Alternate => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_FUSION_CARD_ART_SET.alternate",
                                        "第二套（梗图卡绘）"),
                                    _ => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_FUSION_CARD_ART_SET.default",
                                        "第一套（默认卡绘）"),
                                },
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_FUSION_CARD_ART_SET.description",
                                    "选择卡绘套装。没有梗图卡绘的牌会自动显示第一套卡绘。"),
                                presentation: ModSettingsChoicePresentation.Stepper);
                    })
                    .AddSection("cultivate_avoidance", section =>
                    {
                        static ModSettingsText Text(string key, string fallback) =>
                            ModSettingsText.LocString("card_keywords", "VIRIDIS_SETTINGS_AVOID_" + key, fallback);
                        section.WithTitle(Text("SECTION.title", "栽培区避让"))
                            .AddToggle("cultivate_overlap_only", Text("OVERLAP.label", "悬停时仅在遮挡目标时避让"),
                                overlapOnly, description: Text("OVERLAP.description", "未按住卡牌时，只有栽培区挡住鼠标所指的目标、血条或状态图标时才缩回。关闭后，悬停任意目标都会缩回。"))
                            .AddToggle("cultivate_play_overlap_only", Text("PLAY.label", "按住卡牌时仅在遮挡目标时避让"),
                                playOverlapOnly, description: Text("PLAY.description", "按住卡牌时，只有栽培区挡住该牌的可选目标、血条或状态图标时才缩回。关闭后，按住任意卡牌都会缩回。"));
                    })
                    .AddSection("gameplay", section =>
                    {
                        section.WithTitle(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_FUSION_GAMEPLAY_SECTION.title",
                                "玩法"))
                            .WithDescription(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_FUSION_GAMEPLAY_SECTION.description",
                                "栽培与可获得卡牌相关设置。"))
                            .AddEnumChoice(
                                "hype_rule_mode",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_HYPE_RULE_MODE.label",
                                    "考子/反踩规则"),
                                hypeRuleModeBinding,
                                optionLabelFactory: mode => mode switch
                                {
                                    HypeRuleMode.Simple => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_HYPE_RULE_MODE.simple",
                                        "简洁"),
                                    _ => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_HYPE_RULE_MODE.full",
                                        "完整"),
                                },
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_HYPE_RULE_MODE.description",
                                    "完整：异极抵消时双倍获得，失去考子得格挡，失去反踩得活力，并显示格挡/活力徽章。简洁：1:1 抵消，无失层格挡/活力与徽章。"),
                                presentation: ModSettingsChoicePresentation.Stepper)
                            .AddToggle("jirousu_enabled",
                                ModSettingsText.LocString("card_keywords", "VIRIDIS_SETTINGS_JIROUSU.label", "肌肉素彩蛋"),
                                jirousu, description: ModSettingsText.LocString("card_keywords", "VIRIDIS_SETTINGS_JIROUSU.description",
                                    "仅限小松绿单人战斗。开启后显示肌肉素按钮，点击可一拳击败所有敌人。"))
                            .AddToggle(
                                "cultivate_multiplayer_cards",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_FUSION_CULTIVATE_MULTIPLAYER.label",
                                    "栽培允许获得多人专属卡"),
                                allowMultiplayerCultivateBinding,
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_FUSION_CULTIVATE_MULTIPLAYER.description",
                                    "开启后，通过栽培收获随机卡牌时也可能获得多人模式专属卡；关闭则排除多人专属卡。"));
                    })
                    .AddSection("compendium", section =>
                    {
                        section.WithTitle(ModSettingsText.LocString(
                                "card_keywords", "VIRIDIS_SETTINGS_COMPENDIUM_SECTION.title", "百科大全"))
                            .AddEnumChoice(
                                "compendium_mode",
                                ModSettingsText.LocString(
                                    "card_keywords", "VIRIDIS_SETTINGS_COMPENDIUM_MODE.label", "小松绿图鉴显示"),
                                compendiumBinding,
                                optionLabelFactory: mode => mode switch
                                {
                                    CompendiumDebugMode.AllSeen => ModSettingsText.LocString(
                                        "card_keywords", "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.button", "全部显示"),
                                    CompendiumDebugMode.AllUnseen => ModSettingsText.LocString(
                                        "card_keywords", "VIRIDIS_SETTINGS_COMPENDIUM_ALL_UNSEEN.button", "全部未遇见"),
                                    _ => ModSettingsText.LocString(
                                        "card_keywords", "VIRIDIS_SETTINGS_COMPENDIUM_MODE.default", "按存档进度"),
                                },
                                description: ModSettingsText.LocString(
                                    "card_keywords", "VIRIDIS_SETTINGS_COMPENDIUM_SECTION.description",
                                    "仅影响小松绿内容，重新打开图鉴生效。重启后保留选择，不改写存档进度。"),
                                presentation: ModSettingsChoicePresentation.Stepper)
                            .AddToggle(
                                "compendium_show_isolated_songs",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_FUSION_COMPENDIUM_SHOW_ISOLATED_SONGS.label",
                                    "显示隔离乐曲卡"),
                                showIsolatedSongCardsBinding,
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_FUSION_COMPENDIUM_SHOW_ISOLATED_SONGS.description",
                                    "特殊开关：开启后在百科大全的卡牌库中显示已隔离的 flos 模板卡；关闭时不在百科内显示（乐曲事件在游戏中触发率始终为 0%）。"));
                    });
            }, SettingsPageId);

            _initialized = true;
            Log.Info($"[{ModEntry.ModId}] Mod settings registered (HypeRuleMode={HypeRuleMode}, CardArtSet={CurrentCardArtSet}, AllowMpCultivate={AllowMultiplayerCardsInCultivate}, CompendiumMode={CompendiumMode}, ShowIsolatedSongs={ShowIsolatedSongCardsInLibrary}).");
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] ViridisSettings.Initialize failed: {ex}");
        }
    }
}
