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
    public CardArtSet CardArtSet { get; set; } = CardArtSet.Default;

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
    private const string DataKey = "viridis_demo_config";
    private const string SettingsPageId = "viridis_demo";

    private static bool _initialized;
    internal static bool IsInitialized => _initialized;
    private static CompendiumDebugMode _compendiumMode = CompendiumDebugMode.Default;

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

    /// <summary>百科调试模式；只影响本次游戏进程，不写存档。</summary>
    public static CompendiumDebugMode CompendiumMode => _compendiumMode;

    public static void SetCompendiumMode(CompendiumDebugMode mode)
    {
        _compendiumMode = mode;
        Log.Info($"[{ModEntry.ModId}] Compendium debug mode = {mode}.");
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
                "demo_settings.json",
                SaveScope.Global,
                () => new ViridisConfigData());

            if (!store.IsGlobalInitialized)
                store.InitializeGlobal();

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
                                "card_keywords",
                                "VIRIDIS_SETTINGS_COMPENDIUM_SECTION.title",
                                "百科大全（调试）"))
                            .WithDescription(ModSettingsText.LocString(
                                "card_keywords",
                                "VIRIDIS_SETTINGS_COMPENDIUM_SECTION.description",
                                "切换百科大全的遇见状态，便于调试；不会修改真实存档。"))
                            .AddButton(
                                "compendium_show_all",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.label",
                                    "显示小松绿全部内容"),
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.button",
                                    "全部显示"),
                                (Action<IModSettingsUiActionHost>)(_ =>
                                    SetCompendiumMode(CompendiumDebugMode.AllSeen)),
                                ModSettingsButtonTone.Accent,
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.description",
                                    "只把小松绿模组的卡牌、遗物、药水与怪物图鉴按已遇见显示；其他角色不受影响。"))
                            .AddButton(
                                "compendium_show_none",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_UNSEEN.label",
                                    "小松绿全部未遇见"),
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_UNSEEN.button",
                                    "全部未遇见"),
                                (Action<IModSettingsUiActionHost>)(_ =>
                                    SetCompendiumMode(CompendiumDebugMode.AllUnseen)),
                                ModSettingsButtonTone.Danger,
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_UNSEEN.description",
                                    "只把小松绿模组的卡牌、遗物、药水与怪物图鉴恢复为未遇见；其他角色不受影响，重新打开百科后生效。"))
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
                                    "特殊开关：开启后在百科大全的卡牌库中显示已隔离的 18 张乐曲卡；关闭时不在百科内显示（乐曲事件在游戏中触发率始终为 0%）。"));
                    });
            }, SettingsPageId);

            _initialized = true;
            Log.Info($"[{ModEntry.ModId}] Mod settings registered (CardArtSet={CurrentCardArtSet}, AllowMpCultivate={AllowMultiplayerCardsInCultivate}, CompendiumMode={CompendiumMode}, ShowIsolatedSongs={ShowIsolatedSongCardsInLibrary}).");
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] ViridisSettings.Initialize failed: {ex}");
        }
    }
}
