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

    /// <summary>第二套：备用/自定义卡绘（assets/images/cards_alt/），缺图时自动回退第一套。</summary>
    Alternate = 1,
}

/// <summary>小松绿可获得牌池版本选项。</summary>
public enum ObtainableCardPool
{
    /// <summary>牌池 1：主支原版可获得牌。</summary>
    Pool1 = 0,

    /// <summary>牌池 2：修改支当前启用牌。</summary>
    Pool2 = 1,
}

/// <summary>小松绿模组持久化配置数据。</summary>
public sealed class ViridisConfigData
{
    public CardArtSet CardArtSet { get; set; } = CardArtSet.Default;

    /// <summary>百科大全是否默认全遇见（默认开启，不改写真实存档进度）。</summary>
    public bool CompendiumAllSeen { get; set; } = true;

    /// <summary>当前启用的可获得牌池（默认牌池 2）。</summary>
    public ObtainableCardPool CardPool { get; set; } = ObtainableCardPool.Pool2;

    /// <summary>是否允许通过栽培收获获得多人模式专属卡。</summary>
    public bool AllowMultiplayerCardsInCultivate { get; set; } = false;

    /// <summary>特殊开关：是否在百科大全的卡牌库中显示已隔离的 18 张乐曲卡。</summary>
    public bool ShowIsolatedSongCardsInLibrary { get; set; } = false;
}

/// <summary>
/// 小松绿模组配置入口：基于 RitsuLib ModDataStore 与 ModSettingsRegistry 注册原生设置页，
/// 支持在游戏内「模组设置」中随时切换第一套 / 第二套卡绘与百科大全全遇见显示。
/// </summary>
public static class ViridisSettings
{
    private const string DataKey = "viridis_config";
    private const string SettingsPageId = "viridis_main";

    private static bool _initialized;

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

    public static bool CompendiumAllSeen
    {
        get
        {
            if (!_initialized)
                return true;

            try
            {
                return ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).CompendiumAllSeen;
            }
            catch
            {
                return true;
            }
        }
    }

    public static ObtainableCardPool ActiveCardPool
    {
        get
        {
            if (!_initialized)
                return ObtainableCardPool.Pool2;

            try
            {
                return ModDataStore.For(ModEntry.ModId).Get<ViridisConfigData>(DataKey).CardPool;
            }
            catch
            {
                return ObtainableCardPool.Pool2;
            }
        }
    }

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

    public static void Initialize()
    {
        if (_initialized)
            return;

        try
        {
            var store = ModDataStore.For(ModEntry.ModId);
            store.Register(
                DataKey,
                "settings.json",
                SaveScope.Global,
                () => new ViridisConfigData());

            if (!store.IsGlobalInitialized)
                store.InitializeGlobal();

            var artSetBinding = ModSettingsBindings.Global<ViridisConfigData, CardArtSet>(
                ModEntry.ModId,
                DataKey,
                data => data.CardArtSet,
                (data, value) => data.CardArtSet = value);

            var compendiumAllSeenBinding = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId,
                DataKey,
                data => data.CompendiumAllSeen,
                (data, value) => data.CompendiumAllSeen = value);

            var cardPoolBinding = ModSettingsBindings.Global<ViridisConfigData, ObtainableCardPool>(
                ModEntry.ModId,
                DataKey,
                data => data.CardPool,
                (data, value) => data.CardPool = value);

            var allowMultiplayerCultivateBinding = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId,
                DataKey,
                data => data.AllowMultiplayerCardsInCultivate,
                (data, value) => data.AllowMultiplayerCardsInCultivate = value);

            var showIsolatedSongCardsBinding = ModSettingsBindings.Global<ViridisConfigData, bool>(
                ModEntry.ModId,
                DataKey,
                data => data.ShowIsolatedSongCardsInLibrary,
                (data, value) => data.ShowIsolatedSongCardsInLibrary = value);

            ModSettingsRegistry.Register(ModEntry.ModId, page =>
            {
                page.WithModDisplayName(ModSettingsText.LocString(
                        "card_keywords",
                        "VIRIDIS_SETTINGS_MOD_NAME",
                        "小松绿 Viridis"))
                    .WithTitle(ModSettingsText.LocString(
                        "card_keywords",
                        "VIRIDIS_SETTINGS_PAGE_TITLE",
                        "小松绿设置"))
                    .WithDescription(ModSettingsText.LocString(
                        "card_keywords",
                        "VIRIDIS_SETTINGS_PAGE_DESC",
                        "调整小松绿模组的外观与显示偏好。"))
                    .AddSection("card_art", section =>
                    {
                        section.WithTitle(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_ART_SECTION.title",
                                "卡绘外观"))
                            .WithDescription(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_ART_SECTION.description",
                                "切换卡牌使用的立绘方案。"))
                            .AddEnumChoice(
                                "card_art_set",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_CARD_ART_SET.label",
                                    "卡绘方案"),
                                artSetBinding,
                                optionLabelFactory: set => set switch
                                {
                                    CardArtSet.Alternate => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_CARD_ART_SET.alternate",
                                        "第二套（备用卡绘）"),
                                    _ => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_CARD_ART_SET.default",
                                        "第一套（默认卡绘）"),
                                },
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_CARD_ART_SET.description",
                                    "选择游戏内展示的卡牌立绘套装。若某张牌尚未配置第二套卡绘，将自动回退显示第一套卡绘。"),
                                presentation: ModSettingsChoicePresentation.Stepper);
                    })
                    .AddSection("card_pool", section =>
                    {
                        section.WithTitle(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_POOL_SECTION.title",
                                "牌池与玩法"))
                            .WithDescription(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_POOL_SECTION.description",
                                "切换游戏内可获得的卡牌池与栽培生成规则。"))
                            .AddEnumChoice(
                                "card_pool_mode",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_CARD_POOL.label",
                                    "可获得牌池"),
                                cardPoolBinding,
                                optionLabelFactory: pool => pool switch
                                {
                                    ObtainableCardPool.Pool1 => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_CARD_POOL.pool1",
                                        "牌池 1（主支原版）"),
                                    _ => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_CARD_POOL.pool2",
                                        "牌池 2（修改支当前）"),
                                },
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_CARD_POOL.description",
                                    "切换游戏内奖励、商店、变化与栽培收获等可获得的小松绿卡牌池。"),
                                presentation: ModSettingsChoicePresentation.Stepper)
                            .AddToggle(
                                "cultivate_multiplayer_cards",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_CULTIVATE_MULTIPLAYER.label",
                                    "栽培允许获得多人专属卡"),
                                allowMultiplayerCultivateBinding,
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_CULTIVATE_MULTIPLAYER.description",
                                    "开启后，通过栽培收获随机卡牌时也可能获得多人模式专属卡；关闭则排除多人专属卡。"));
                    })
                    .AddSection("compendium", section =>
                    {
                        section.WithTitle(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_COMPENDIUM_SECTION.title",
                                "百科大全"))
                            .WithDescription(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_COMPENDIUM_SECTION.description",
                                "控制百科大全中未遇见条目的展示方式。"))
                            .AddToggle(
                                "compendium_all_seen",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.label",
                                    "默认全遇见状态"),
                                compendiumAllSeenBinding,
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.description",
                                    "开启后，百科大全中的卡牌库、遗物图鉴、药水实验室与怪物图鉴默认按已遇见状态完整展示（不修改真实存档进度）。"))
                            .AddToggle(
                                "compendium_show_isolated_songs",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_SHOW_ISOLATED_SONGS.label",
                                    "显示隔离乐曲卡"),
                                showIsolatedSongCardsBinding,
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_SHOW_ISOLATED_SONGS.description",
                                    "特殊开关：开启后在百科大全的卡牌库中显示已隔离的 18 张乐曲卡；关闭时不在百科内显示（乐曲事件在游戏中触发率始终为 0%）。"));
                    });
            }, SettingsPageId);

            _initialized = true;
            Log.Info($"[{ModEntry.ModId}] Mod settings registered (CardArtSet={CurrentCardArtSet}, CardPool={ActiveCardPool}, AllowMpCultivate={AllowMultiplayerCardsInCultivate}, CompendiumAllSeen={CompendiumAllSeen}, ShowIsolatedSongs={ShowIsolatedSongCardsInLibrary}).");
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] ViridisSettings.Initialize failed: {ex}");
        }
    }
}
