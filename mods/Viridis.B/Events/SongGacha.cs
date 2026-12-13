using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Cards;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace Viridis.Events;

/// <summary>
/// 特殊事件「乐曲盲盒摊」：
/// - 选项 1（需要 40 金币）：失去 40 金币，进入十连开包动画并可选任意张「乐曲」加入牌组；完成后返回选项 1 / 2；
/// - 选项 2：离开；
/// - 内置小保底（每 10 连必出 >= 1 张罕见/稀有）与 50 抽大保底循环（第 30 张必出稀有、第 50 张必出升级稀有）。
/// </summary>
[RegisterSharedEvent]
public sealed class SongGacha : ModEventTemplate
{
    public const int PackCost = 40;

    private SongGachaRoller _roller = new();
    private int _packsOpened;

    public override EventAssetProfile AssetProfile => new(
        InitialPortraitPath: $"{ModEntry.ResPath}/images/events/song_gacha.ctex");

    /// <summary>当前已隔离：游戏中自然触发率固定为 0%。</summary>
    public override bool IsAllowed(IRunState runState) => false;

    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new GoldVar(PackCost),
        new IntVar("ShownCount", 0m),
        new IntVar("UntilRare", SongGachaRoller.GrandPityRareAt),
        new IntVar("UntilUpgradedRare", SongGachaRoller.GrandPityUpgradedRareAt),
        new IntVar("PacksOpened", 0m),
        new IntVar("LastPicked", 0m)
    ];

    public override IEnumerable<string> GetAssetPaths(IRunState runState)
    {
        var paths = new HashSet<string>(base.GetAssetPaths(runState), StringComparer.Ordinal);
        foreach (string p in NCard.AssetPaths)
            paths.Add(p);
        foreach (string p in NGridCardHolder.AssetPaths)
            paths.Add(p);
        foreach (string p in NCardUncommonGlow.AssetPaths)
            paths.Add(p);
        foreach (string p in NCardRareGlow.AssetPaths)
            paths.Add(p);
        foreach (string p in NLineBurstVfx.AssetPaths)
            paths.Add(p);
        paths.Add(SceneHelper.GetScenePath("vfx/vfx_starry_impact"));
        paths.Add("res://scenes/cards/tiny_card.tscn");
        paths.Add("res://images/atlases/ui_atlas.sprites/proceed_button.tres");
        paths.Add("res://images/atlases/compressed_atlas.sprites/proceed_button_outline.tres");
        paths.Add("res://themes/kreon_bold_glyph_space_one.tres");
        return paths;
    }

    protected override void DeepCloneFields()
    {
        base.DeepCloneFields();
        _roller = _roller.Clone();
    }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        SyncDynamicVars(0);
        return BuildMainOptions();
    }

    private IReadOnlyList<EventOption> BuildMainOptions()
    {
        bool canAfford = (Owner?.Gold ?? 0) >= PackCost;
        var openPackOption = canAfford
            ? new EventOption(this, OnOpenPack, ModOptionKey("INITIAL", "OPEN_PACK"))
            : new EventOption(this, null, ModOptionKey("INITIAL", "OPEN_PACK_LOCKED"));

        var leaveOption = new EventOption(this, OnLeave, ModOptionKey("INITIAL", "LEAVE"));
        return [openPackOption, leaveOption];
    }

    private async Task OnOpenPack()
    {
        var owner = Owner;
        if (owner is null || owner.Gold < PackCost)
            return;

        await PlayerCmd.LoseGold(PackCost, owner, GoldLossType.Spent);

        int startShownInCycle = _roller.ShownInCycle;
        List<SongPullEntry> pulls = _roller.RollPack(Rng, SongGachaRoller.PackSize);
        _packsOpened++;
        SyncDynamicVars(0);

        var packCards = new List<SongPackCard>(pulls.Count);
        foreach (var entry in pulls)
        {
            CardModel card = owner.RunState.CreateCard(entry.CanonicalCard, owner);
            if (entry.IsUpgraded)
                CardCmd.Upgrade(card, CardPreviewStyle.None);

            packCards.Add(new SongPackCard(card, entry.Rarity, entry.IsUpgraded, entry.PityKind, entry.CycleIndex));
        }

        IReadOnlyList<CardModel> chosen = await SongGachaOverlayScreen.ShowAsync(
            packCards,
            startShownInCycle,
            _packsOpened);

        if (chosen.Count > 0)
        {
            var results = new List<CardPileAddResult>(chosen.Count);
            foreach (CardModel card in chosen)
                results.Add(await CardPileCmd.Add(card, PileType.Deck));

            try
            {
                SfxCmd.Play("event:/sfx/ui/cards/card_movement_B_into_deck", 1.0f);
            }
            catch
            {
            }

            CardCmd.PreviewCardPileAdd(results);
        }

        SyncDynamicVars(chosen.Count);
        SetEventState(PageDescription("AFTER_PACK"), BuildMainOptions());
    }

    private Task OnLeave()
    {
        SetEventFinished(PageDescription("LEAVE"));
        return Task.CompletedTask;
    }

    private void SyncDynamicVars(int lastPicked)
    {
        DynamicVars["ShownCount"].BaseValue = _roller.ShownInCycle;
        DynamicVars["UntilRare"].BaseValue = _roller.RemainingToRarePity;
        DynamicVars["UntilUpgradedRare"].BaseValue = _roller.RemainingToUpgradedRarePity;
        DynamicVars["PacksOpened"].BaseValue = _packsOpened;
        DynamicVars["LastPicked"].BaseValue = lastPicked;
    }
}
