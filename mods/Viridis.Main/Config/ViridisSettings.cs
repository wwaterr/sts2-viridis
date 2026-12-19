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

    /// <summary>第二套：梗图/自定义卡绘（assets/images/cards_alt/）。</summary>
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
}

/// <summary>小松绿模组配置入口。</summary>
public static class ViridisSettings
{
    private const string DataKey = "viridis_config";
    private const string SettingsPageId = "viridis_main";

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
                        "调整小松绿模组的外观与调试显示。"))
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
                                        "第二套（梗图卡绘）"),
                                    _ => ModSettingsText.LocString(
                                        "card_keywords",
                                        "VIRIDIS_SETTINGS_CARD_ART_SET.default",
                                        "第一套（默认卡绘）"),
                                },
                                description: ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_CARD_ART_SET.description",
                                    "选择游戏内展示的卡牌立绘套装：第一套 / 梗图卡绘。没有第二套卡绘的牌会自动回退第一套。"),
                                presentation: ModSettingsChoicePresentation.Stepper);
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
                                    "显示所有卡牌"),
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.button",
                                    "全部显示"),
                                (Action<IModSettingsUiActionHost>)(_ =>
                                    SetCompendiumMode(CompendiumDebugMode.AllSeen)),
                                ModSettingsButtonTone.Accent,
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_SEEN.description",
                                    "卡牌库、遗物、药水与怪物图鉴都按已遇见状态显示。"))
                            .AddButton(
                                "compendium_show_none",
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_UNSEEN.label",
                                    "全部变回未遇见"),
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_UNSEEN.button",
                                    "全部未遇见"),
                                (Action<IModSettingsUiActionHost>)(_ =>
                                    SetCompendiumMode(CompendiumDebugMode.AllUnseen)),
                                ModSettingsButtonTone.Danger,
                                ModSettingsText.LocString(
                                    "card_keywords",
                                    "VIRIDIS_SETTINGS_COMPENDIUM_ALL_UNSEEN.description",
                                    "卡牌库、遗物、药水与怪物图鉴都按未遇见状态显示；重新打开百科后生效。"));
                    });
            }, SettingsPageId);

            _initialized = true;
            Log.Info($"[{ModEntry.ModId}] Mod settings registered (CardArtSet={CurrentCardArtSet}).");
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] ViridisSettings.Initialize failed: {ex}");
        }
    }
}
