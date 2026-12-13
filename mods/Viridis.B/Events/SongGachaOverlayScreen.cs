using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using Viridis.Cards;
using Viridis.Patches;

namespace Viridis.Events;

/// <summary>开包界面接收的单张卡牌数据。</summary>
public sealed record SongPackCard(
    CardModel Card,
    CardRarity Rarity,
    bool IsUpgraded,
    SongPityKind PityKind,
    int CycleIndex);

/// <summary>
/// 类似集换式卡牌/抽卡游戏的十连开包全屏界面：
/// - 顶部大保底进度条（0..50），并在 30 与 50 刻度放置原版历史记录金卡缩略图标（NTinyCard）；
/// - 10 张乐曲牌逐张翻开展示，罕见触发青色光效/粒子，稀有触发专属黑屏演出（自由注释居中字幕 + 播放卡牌音效 + 3 个 300% 缓推特写镜头 + 放大全卡 + 确认后停音效并飞缩回卡槽）；
/// - 支持一键全部翻开、点击多选加入牌组、右键查看大图详情，确认按钮使用原版 STS2 缎带按钮素材。
/// </summary>
public partial class SongGachaOverlayScreen : Control, IOverlayScreen, IScreenContext
{
    private const int Columns = 5;
    private const int Rows = 2;
    private const float ReferenceCardWidth = 300f;
    private const float ReferenceCardHeight = 422f;

    private const string TinyCardScenePath = "res://scenes/cards/tiny_card.tscn";
    private const string ProceedBtnTexPath = "res://images/atlases/ui_atlas.sprites/proceed_button.tres";
    private const string ProceedBtnOutlinePath = "res://images/atlases/compressed_atlas.sprites/proceed_button_outline.tres";
    private const string KreonBoldFontPath = "res://themes/kreon_bold_glyph_space_one.tres";

    private static readonly Color InkDark = new("101b1a");
    private static readonly Color CardBackBg = new(0.09f, 0.21f, 0.19f, 0.96f);
    private static readonly Color Parchment = new("f3dfb6");
    private static readonly Color GoldBright = new("ffd76a");
    private static readonly Color UncommonCyan = new("56d8ff");
    private static readonly Color RareGold = new("ffcb47");
    private static readonly Color SelectedGreen = new("7cf29c");

    private sealed class SlotUi
    {
        public required int Index;
        public required SongPackCard Entry;
        public required Control Root;
        public required Panel SelectionFrame;
        public required Panel CardBackPanel;
        public required Panel FlashOverlay;
        public required Label StatusBadge;
        public NGridCardHolder? Holder;
        public NCard? CardNode;
        public required Vector2 BaseHolderPosition;
        public required float BaseCardScale;
        public bool Revealed;
        public bool Selected;
    }

    private readonly List<SongPackCard> _entries = [];
    private readonly List<CardModel> _allModels = [];
    private readonly List<SlotUi> _slots = [];
    private readonly TaskCompletionSource<IReadOnlyList<CardModel>> _tcs = new();
    private CancellationTokenSource _revealCts = new();

    private Control? _vfxLayer;
    private Control? _pityTrack;
    private Panel? _pityFill;
    private Label? _pityValueLabel;
    private Control? _milestone30Icon;
    private Control? _milestone50Icon;
    private float _pityTrackWidth = 580f;

    private Label? _hintLabel;
    private Button? _skipAnimButton;
    private Control? _confirmControl;
    private Button? _confirmButton;
    private Label? _confirmButtonLabel;

    private AudioStreamPlayer? _activeRareSfx;
    private int _startShownInCycle;
    private int _displayPityCount;
    private int _packsOpened;
    private bool _revealCompleted;
    private bool _skipRequested;
    private bool _closed;

    public NetScreenType ScreenType => NetScreenType.CardSelection;
    public bool UseSharedBackstop => true;
    public Control? DefaultFocusedControl => _confirmButton ?? _skipAnimButton;
    public Control? FocusedControlFromTopBar => DefaultFocusedControl;

    public static async Task<IReadOnlyList<CardModel>> ShowAsync(
        IReadOnlyList<SongPackCard> cards,
        int startShownInCycle,
        int packsOpened)
    {
        var overlayStack = NOverlayStack.Instance;
        if (overlayStack is null)
        {
            Log.Error($"[{ModEntry.ModId}] NOverlayStack.Instance is null; falling back to empty selection.");
            return Array.Empty<CardModel>();
        }

        var screen = new SongGachaOverlayScreen();
        screen.Initialize(cards, startShownInCycle, packsOpened);
        overlayStack.Push(screen);

        IReadOnlyList<CardModel> selected = Array.Empty<CardModel>();
        try
        {
            selected = await screen._tcs.Task;
        }
        finally
        {
            if (GodotObject.IsInstanceValid(screen))
                overlayStack.Remove(screen);
        }

        return selected;
    }

    private void Initialize(IReadOnlyList<SongPackCard> cards, int startShownInCycle, int packsOpened)
    {
        _entries.AddRange(cards);
        _allModels.AddRange(cards.Select(c => c.Card));
        _startShownInCycle = Math.Clamp(startShownInCycle, 0, SongGachaRoller.GrandPityUpgradedRareAt);
        _displayPityCount = _startShownInCycle;
        _packsOpened = packsOpened;

        Name = "SongGachaOverlayScreen";
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
    }

    public void AfterOverlayOpened()
    {
        if (_slots.Count == 0)
            BuildUi();

        RefreshSelectionControls();
        _ = RunRevealSequenceAsync(_revealCts.Token);
    }

    public void AfterOverlayShown()
    {
        Visible = true;
    }

    public void AfterOverlayHidden()
    {
    }

    public void AfterOverlayClosed()
    {
        if (_closed)
            return;

        _closed = true;
        CardPlaySfxPlayer.StopPlayer(_activeRareSfx);
        _activeRareSfx = null;
        _revealCts.Cancel();
        _revealCts.Dispose();
        _tcs.TrySetResult(Array.Empty<CardModel>());
        this.QueueFreeSafely();
    }

    private void BuildUi()
    {
        Vector2 viewport = GetViewportRect().Size;
        if (viewport.X < 640f || viewport.Y < 480f)
            viewport = new Vector2(1920f, 1080f);

        var tint = new ColorRect
        {
            Color = new Color(0.02f, 0.06f, 0.06f, 0.48f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        tint.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(tint);

        // Top header with title + Grand Pity 0..50 progress bar with 30/50 golden NTinyCard markers
        float topBarH = Mathf.Clamp(viewport.Y * 0.145f, 108f, 148f);
        float bottomBarH = Mathf.Clamp(viewport.Y * 0.13f, 92f, 128f);

        BuildPityHeader(viewport, topBarH);

        // Responsive 2x5 card grid geometry
        float availW = viewport.X - 100f;
        float availH = viewport.Y - topBarH - bottomBarH - 20f;
        float badgeH = 26f;
        float colGap = Mathf.Clamp(viewport.X * 0.016f, 14f, 28f);
        float rowGap = Mathf.Clamp(viewport.Y * 0.018f, 12f, 24f);

        float maxSlotW = (availW - colGap * (Columns - 1)) / Columns;
        float maxSlotH = (availH - rowGap * (Rows - 1)) / Rows;
        float cardScale = Mathf.Min(
            maxSlotW / (ReferenceCardWidth + 16f),
            (maxSlotH - badgeH - 14f) / ReferenceCardHeight);
        cardScale = Mathf.Clamp(cardScale, 0.40f, 0.78f);

        float cardW = ReferenceCardWidth * cardScale;
        float cardH = ReferenceCardHeight * cardScale;
        float slotW = cardW + 16f;
        float slotH = cardH + badgeH + 14f;

        float totalGridW = Columns * slotW + (Columns - 1) * colGap;
        float totalGridH = Rows * slotH + (Rows - 1) * rowGap;
        float gridStartX = (viewport.X - totalGridW) * 0.5f;
        float gridStartY = topBarH + Mathf.Max(4f, (availH - totalGridH) * 0.5f);

        for (int i = 0; i < _entries.Count; i++)
        {
            int col = i % Columns;
            int row = i / Columns;
            float sx = gridStartX + col * (slotW + colGap);
            float sy = gridStartY + row * (slotH + rowGap);

            var slot = CreateSlot(i, _entries[i], new Vector2(sx, sy), new Vector2(slotW, slotH), cardW, cardH, cardScale);
            AddChild(slot.Root);
            // UpdateVisuals must be called after NCard enters the tree (_Ready has populated labels & portrait)
            slot.CardNode?.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            _slots.Add(slot);
        }

        // Bottom bar: hint label on left-center + SkipAnim OR vanilla-styled Confirm button
        var bottomCenter = new HBoxContainer
        {
            Position = new Vector2(40f, viewport.Y - bottomBarH + 6f),
            Size = new Vector2(viewport.X - 80f, bottomBarH - 14f),
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        bottomCenter.AddThemeConstantOverride("separation", 24);
        AddChild(bottomCenter);

        _hintLabel = CreateStyledLabel(
            LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.revealing", "正在逐张揭晓乐曲卡包..."),
            19,
            Parchment);
        _hintLabel.CustomMinimumSize = new Vector2(380f, 44f);
        bottomCenter.AddChild(_hintLabel);

        _skipAnimButton = CreateSimpleActionButton(
            LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.skipAnim", "全部翻开"),
            new Color("214742"),
            GoldBright);
        _skipAnimButton.Pressed += OnSkipAnimPressed;
        bottomCenter.AddChild(_skipAnimButton);

        var (confirmWrap, confirmBtn, confirmLbl) = CreateVanillaRibbonButton(
            LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.skipPick", "继续"),
            new Vector2(236f, 84f));
        _confirmControl = confirmWrap;
        _confirmButton = confirmBtn;
        _confirmButtonLabel = confirmLbl;
        _confirmControl.Visible = false;
        _confirmButton.Pressed += OnConfirmPressed;
        bottomCenter.AddChild(_confirmControl);

        // Topmost layer for screen-space burst VFX
        _vfxLayer = new Control
        {
            Name = "SongGachaVfxLayer",
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 20
        };
        _vfxLayer.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_vfxLayer);
    }

    private void BuildPityHeader(Vector2 viewport, float topBarH)
    {
        var headerRoot = new Control
        {
            Name = "PityHeader",
            Position = new Vector2(0f, 10f),
            Size = new Vector2(viewport.X, topBarH - 8f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(headerRoot);

        var titleLbl = CreateStyledLabel(
            LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.overlayTitle", "♪ 乐曲卡包开启 ♪"),
            Mathf.RoundToInt(Mathf.Clamp(viewport.Y * 0.030f, 22f, 34f)),
            GoldBright);
        titleLbl.Position = new Vector2(40f, 4f);
        titleLbl.Size = new Vector2(viewport.X - 80f, 40f);
        headerRoot.AddChild(titleLbl);

        _pityTrackWidth = Mathf.Clamp(viewport.X * 0.36f, 420f, 640f);
        float trackH = 16f;
        float barY = 66f;
        float barX = (viewport.X - _pityTrackWidth) * 0.5f;

        _pityTrack = new Panel
        {
            Name = "PityTrack",
            Position = new Vector2(barX, barY),
            Size = new Vector2(_pityTrackWidth, trackH),
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        _pityTrack.AddThemeStyleboxOverride("panel", CreatePanelStyle(
            new Color(0.05f, 0.12f, 0.11f, 0.94f),
            new Color("c8a45a"),
            2,
            8,
            new Color(0f, 0f, 0f, 0.45f),
            4));
        headerRoot.AddChild(_pityTrack);

        _pityFill = new Panel
        {
            Name = "PityFill",
            Position = Vector2.Zero,
            Size = new Vector2(0f, trackH),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _pityFill.AddThemeStyleboxOverride("panel", CreatePanelStyle(
            new Color("77c768"),
            Colors.Transparent,
            0,
            8,
            Colors.Transparent,
            0));
        _pityTrack.AddChild(_pityFill);

        // Progress text readout on the left side of the track
        _pityValueLabel = CreateStyledLabel("", 16, Parchment);
        _pityValueLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _pityValueLabel.Position = new Vector2(Mathf.Max(16f, barX - 188f), barY - 6f);
        _pityValueLabel.Size = new Vector2(174f, 28f);
        headerRoot.AddChild(_pityValueLabel);

        // 30-pull & 50-pull Run-History Golden Card icons (NTinyCard)
        float x30 = barX + _pityTrackWidth * (SongGachaRoller.GrandPityRareAt / (float)SongGachaRoller.GrandPityUpgradedRareAt);
        float x50 = barX + _pityTrackWidth;

        _milestone30Icon = CreateTinyCardMilestone(headerRoot, new Vector2(x30, barY + trackH * 0.5f), "30", upgradedGlow: false);
        _milestone50Icon = CreateTinyCardMilestone(headerRoot, new Vector2(x50, barY + trackH * 0.5f), "50+", upgradedGlow: true);

        UpdatePityBarVisual(_displayPityCount, animate: false);
    }

    private static Control CreateTinyCardMilestone(Control parent, Vector2 centerPos, string caption, bool upgradedGlow)
    {
        var wrap = new Control
        {
            Position = centerPos - new Vector2(22f, 22f),
            Size = new Vector2(44f, 60f),
            PivotOffset = new Vector2(22f, 22f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        parent.AddChild(wrap);

        // Backing glow ring for 50-pull upgraded milestone
        if (upgradedGlow)
        {
            var halo = new Panel
            {
                Position = new Vector2(2f, 2f),
                Size = new Vector2(40f, 40f),
                MouseFilter = MouseFilterEnum.Ignore
            };
            halo.AddThemeStyleboxOverride("panel", CreatePanelStyle(
                new Color(1f, 0.84f, 0.30f, 0.20f),
                RareGold,
                1,
                10,
                new Color(1f, 0.84f, 0.30f, 0.65f),
                10));
            wrap.AddChild(halo);
        }

        try
        {
            PackedScene? tinyScene = PreloadManager.Cache.GetScene(TinyCardScenePath)
                ?? GD.Load<PackedScene>(TinyCardScenePath);
            if (tinyScene?.Instantiate() is NTinyCard tinyCard)
            {
                tinyCard.SetAnchorsPreset(LayoutPreset.TopLeft);
                tinyCard.Position = new Vector2(6f, 4f);
                tinyCard.Size = new Vector2(32f, 32f);
                tinyCard.PivotOffset = new Vector2(16f, 16f);
                tinyCard.Scale = new Vector2(1.12f, 1.12f);
                tinyCard.MouseFilter = MouseFilterEnum.Ignore;
                wrap.AddChild(tinyCard);
                tinyCard.Disable();
                tinyCard.SetCard(ModelDb.Card<SongRareOverture>());
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] NTinyCard milestone creation failed: {ex.Message}");
            var fallback = new Panel
            {
                Position = new Vector2(8f, 6f),
                Size = new Vector2(28f, 32f),
                MouseFilter = MouseFilterEnum.Ignore
            };
            fallback.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color("8eb056"), RareGold, 2, 4, Colors.Transparent, 0));
            wrap.AddChild(fallback);
        }

        var capLbl = CreateStyledLabel(caption, 13, upgradedGlow ? GoldBright : Parchment);
        capLbl.Position = new Vector2(-4f, 40f);
        capLbl.Size = new Vector2(52f, 18f);
        wrap.AddChild(capLbl);
        return wrap;
    }

    private void UpdatePityBarVisual(int countInCycle, bool animate)
    {
        int shown = Math.Clamp(countInCycle, 0, SongGachaRoller.GrandPityUpgradedRareAt);
        float ratio = shown / (float)SongGachaRoller.GrandPityUpgradedRareAt;
        float targetWidth = _pityTrackWidth * ratio;

        if (_pityValueLabel is not null)
        {
            _pityValueLabel.Text = FormatUi(
                "VIRIDIS_EVENT_SONG_GACHA.ui.pityBarLabel",
                "大保底进度：{Shown}/50",
                ("Shown", shown));
        }

        if (_pityFill is not null && _pityTrack is not null)
        {
            Color fillCol = shown >= SongGachaRoller.GrandPityUpgradedRareAt
                ? RareGold
                : shown >= SongGachaRoller.GrandPityRareAt
                    ? new Color("f4c454")
                    : new Color("8eb056");
            _pityFill.AddThemeStyleboxOverride("panel", CreatePanelStyle(
                fillCol,
                Colors.Transparent,
                0,
                8,
                Colors.Transparent,
                0));

            if (animate)
            {
                var tween = CreateTween();
                tween.TweenProperty(_pityFill, "size:x", targetWidth, 0.16)
                    .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            }
            else
            {
                _pityFill.Size = new Vector2(targetWidth, _pityFill.Size.Y);
            }
        }

        if (animate && shown == SongGachaRoller.GrandPityRareAt && _milestone30Icon is not null)
            PulseNode(_milestone30Icon);
        if (animate && shown == SongGachaRoller.GrandPityUpgradedRareAt && _milestone50Icon is not null)
            PulseNode(_milestone50Icon);
    }

    private void PulseNode(Control node)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;
        var tween = CreateTween();
        tween.TweenProperty(node, "scale", Vector2.One * 1.32f, 0.14).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(node, "scale", Vector2.One, 0.22).SetEase(Tween.EaseType.Out);
    }

    private SlotUi CreateSlot(
        int index,
        SongPackCard entry,
        Vector2 slotPos,
        Vector2 slotSize,
        float cardW,
        float cardH,
        float cardScale)
    {
        var slotRoot = new Control
        {
            Name = $"Slot_{index}",
            Position = slotPos,
            Size = slotSize,
            MouseFilter = MouseFilterEnum.Pass
        };

        var selectionFrame = new Panel
        {
            Position = new Vector2(2f, 2f),
            Size = new Vector2(cardW + 12f, cardH + 12f),
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore
        };
        selectionFrame.AddThemeStyleboxOverride("panel", CreatePanelStyle(
            new Color(SelectedGreen.R, SelectedGreen.G, SelectedGreen.B, 0.14f),
            SelectedGreen,
            3,
            12,
            new Color(SelectedGreen.R, SelectedGreen.G, SelectedGreen.B, 0.55f),
            10));
        slotRoot.AddChild(selectionFrame);

        var backPanel = new Panel
        {
            Position = new Vector2(8f, 8f),
            Size = new Vector2(cardW, cardH),
            PivotOffset = new Vector2(cardW * 0.5f, cardH * 0.5f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        backPanel.AddThemeStyleboxOverride("panel", CreatePanelStyle(
            CardBackBg,
            new Color("85a898"),
            2,
            12,
            new Color(0f, 0f, 0f, 0.4f),
            6));
        slotRoot.AddChild(backPanel);

        var noteLbl = CreateStyledLabel("♪", Mathf.RoundToInt(46f * cardScale / 0.65f), GoldBright);
        noteLbl.Position = new Vector2(0f, cardH * 0.34f);
        noteLbl.Size = new Vector2(cardW, 64f);
        backPanel.AddChild(noteLbl);

        var packIndexLbl = CreateStyledLabel($"#{index + 1}", 15, new Color("b6d8c8"));
        packIndexLbl.Position = new Vector2(0f, cardH * 0.60f);
        packIndexLbl.Size = new Vector2(cardW, 24f);
        backPanel.AddChild(packIndexLbl);

        NCard? cardNode = NCard.Create(entry.Card, ModelVisibility.Visible);
        NGridCardHolder? holder = cardNode is not null ? NGridCardHolder.Create(cardNode) : null;
        Vector2 holderCenter = new(slotSize.X * 0.5f, 8f + cardH * 0.5f);
        if (cardNode is not null && holder is not null)
        {
            holder.Position = holderCenter;
            holder.Scale = Vector2.One * cardScale;
            holder.Visible = false;
            holder.SetClickable(false);
            slotRoot.AddChild(holder);

            holder.Pressed += _ => OnCardHolderPressed(index);
            holder.AltPressed += _ => OpenCardInspect(index);
        }

        var flashOverlay = new Panel
        {
            Position = new Vector2(8f, 8f),
            Size = new Vector2(cardW, cardH),
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 5
        };
        flashOverlay.AddThemeStyleboxOverride("panel", CreatePanelStyle(Colors.White, Colors.Transparent, 0, 12, Colors.Transparent, 0));
        slotRoot.AddChild(flashOverlay);

        var badge = CreateStyledLabel("", 14, Parchment);
        badge.Position = new Vector2(0f, cardH + 14f);
        badge.Size = new Vector2(slotSize.X, 24f);
        badge.Visible = false;
        slotRoot.AddChild(badge);

        return new SlotUi
        {
            Index = index,
            Entry = entry,
            Root = slotRoot,
            SelectionFrame = selectionFrame,
            CardBackPanel = backPanel,
            FlashOverlay = flashOverlay,
            StatusBadge = badge,
            Holder = holder,
            CardNode = cardNode,
            BaseHolderPosition = holderCenter,
            BaseCardScale = cardScale
        };
    }

    private async Task RunRevealSequenceAsync(CancellationToken ct)
    {
        try
        {
            await WaitSecondsAsync(0.20, ct);

            foreach (var slot in _slots)
            {
                if (ct.IsCancellationRequested || !GodotObject.IsInstanceValid(this))
                    return;

                if (_skipRequested)
                {
                    RevealSlotInstant(slot);
                    AdvancePityBarForSlot(slot, animate: false);
                    continue;
                }

                await RevealSlotAnimatedAsync(slot, ct);
            }

            CompleteRevealPhase();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModEntry.ModId}] SongGacha reveal error: {ex}");
            CompleteRevealPhase();
        }
    }

    private void AdvancePityBarForSlot(SlotUi slot, bool animate)
    {
        _displayPityCount = slot.Entry.CycleIndex;
        UpdatePityBarVisual(_displayPityCount, animate);
    }

    private async Task RevealSlotAnimatedAsync(SlotUi slot, CancellationToken ct)
    {
        var entry = slot.Entry;
        bool isRare = entry.Rarity == CardRarity.Rare;
        bool isUncommon = entry.Rarity == CardRarity.Uncommon;

        if (isRare)
        {
            await PlayRareShowcaseAsync(slot, ct);
            AdvancePityBarForSlot(slot, animate: true);
            await WaitSecondsAsync(0.22, ct);
            return;
        }

        if (isUncommon)
        {
            slot.CardBackPanel.AddThemeStyleboxOverride(
                "panel",
                CreatePanelStyle(CardBackBg, UncommonCyan, 2, 12, new Color(UncommonCyan.R, UncommonCyan.G, UncommonCyan.B, 0.7f), 10));
            var backTween = CreateTween();
            backTween.TweenProperty(slot.CardBackPanel, "scale", Vector2.One * 1.05f, 0.08)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            await WaitSecondsAsync(0.09, ct);
            if (_skipRequested)
            {
                RevealSlotInstant(slot);
                AdvancePityBarForSlot(slot, animate: false);
                return;
            }
        }

        RevealSlotVisuals(slot, playFxAndSfx: true);
        AdvancePityBarForSlot(slot, animate: true);

        if (slot.Holder is { } holder)
        {
            float pop = isUncommon ? 1.14f : 1.06f;
            holder.Scale = new Vector2(0.06f, slot.BaseCardScale);
            holder.Modulate = new Color(1f, 1f, 1f, 0.25f);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(holder, "scale", Vector2.One * (slot.BaseCardScale * pop), isUncommon ? 0.16 : 0.12)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(holder, "modulate:a", 1.0f, 0.10);
            tween.Chain().TweenProperty(holder, "scale", Vector2.One * slot.BaseCardScale, 0.14)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
        }

        await WaitSecondsAsync(isUncommon ? 0.28 : 0.16, ct);
    }

    /// <summary>
    /// 稀有牌独有黑屏演出：
    /// 1. 黑屏居中显示自由注释字幕，同时开始播放卡牌音效；
    /// 2. 三个 300% 放大缓慢平移特写镜头展示卡牌三个部位；
    /// 3. 居中放大展示完整卡牌 + 稀有光效 + 原版样式“确认”键；
    /// 4. 点击“确认”后立刻停止卡牌音效，并从放大状态缩回十连面板对应卡槽。
    /// </summary>
    private async Task PlayRareShowcaseAsync(SlotUi slot, CancellationToken ct)
    {
        bool prevSkipVis = _skipAnimButton?.Visible ?? false;
        if (_skipAnimButton is not null)
            _skipAnimButton.Visible = false;

        Vector2 viewport = GetViewportRect().Size;
        if (viewport.X < 640f || viewport.Y < 480f)
            viewport = new Vector2(1920f, 1080f);
        Vector2 screenCenter = viewport * 0.5f;

        var stage = new Control
        {
            Name = $"RareShowcase_{slot.Index}",
            MouseFilter = MouseFilterEnum.Stop,
            ZIndex = 30
        };
        stage.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(stage);

        var backdrop = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 1f),
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
        stage.AddChild(backdrop);

        // Start Card Play SFX immediately when the black-screen subtitle begins
        _activeRareSfx = CardPlaySfxPlayer.TryPlayControllable(slot.Entry.Card);

        // 1. Fade to pure black + centered free-annotation subtitle
        var fadeInBg = CreateTween();
        fadeInBg.TweenProperty(backdrop, "modulate:a", 1f, 0.28)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        await WaitSecondsAsync(0.28, ct);

        string subtitleText = ViridisCardAnnotations.GetText(slot.Entry.Card)
            ?? LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.rareSubtitleFallback", "「稀有的旋律在聚光灯下悄然响起。」");

        var subtitleLbl = new Label
        {
            Text = subtitleText,
            Position = new Vector2(viewport.X * 0.14f, viewport.Y * 0.36f),
            Size = new Vector2(viewport.X * 0.72f, viewport.Y * 0.28f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1f, 1f, 1f, 0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        subtitleLbl.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(Mathf.Clamp(viewport.Y * 0.032f, 24f, 36f)));
        subtitleLbl.AddThemeColorOverride("font_color", new Color("f7ecd0"));
        subtitleLbl.AddThemeColorOverride("font_outline_color", Colors.Black);
        subtitleLbl.AddThemeConstantOverride("outline_size", 4);
        stage.AddChild(subtitleLbl);

        var subFadeIn = CreateTween();
        subFadeIn.TweenProperty(subtitleLbl, "modulate:a", 1f, 0.34);
        await WaitSecondsAsync(1.55, ct);
        var subFadeOut = CreateTween();
        subFadeOut.TweenProperty(subtitleLbl, "modulate:a", 0f, 0.28);
        await WaitSecondsAsync(0.30, ct);
        subtitleLbl.Visible = false;

        // 2. Three 300%-zoomed slow-panning camera shots over card regions
        var clipLayer = new Control
        {
            Name = "ShowcaseClipLayer",
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        clipLayer.SetAnchorsPreset(LayoutPreset.FullRect);
        stage.AddChild(clipLayer);

        NCard? showcaseCard = NCard.Create(slot.Entry.Card, ModelVisibility.Visible);
        if (showcaseCard is null)
        {
            CardPlaySfxPlayer.StopPlayer(_activeRareSfx);
            _activeRareSfx = null;
            RevealSlotInstant(slot);
            stage.QueueFreeSafely();
            if (_skipAnimButton is not null)
                _skipAnimButton.Visible = !_revealCompleted && prevSkipVis;
            return;
        }

        clipLayer.AddChild(showcaseCard);
        showcaseCard.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
        showcaseCard.Modulate = new Color(1f, 1f, 1f, 0f);
        showcaseCard.Scale = Vector2.One * 3.0f;

        // Letterbox bars for close-up shots
        float barH = viewport.Y * 0.085f;
        var topBar = new ColorRect { Color = Colors.Black, Position = new Vector2(0f, -barH), Size = new Vector2(viewport.X, barH), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 4 };
        var botBar = new ColorRect { Color = Colors.Black, Position = new Vector2(0f, viewport.Y), Size = new Vector2(viewport.X, barH), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 4 };
        stage.AddChild(topBar);
        stage.AddChild(botBar);
        var lbIn = CreateTween().SetParallel(true);
        lbIn.TweenProperty(topBar, "position:y", 0f, 0.22);
        lbIn.TweenProperty(botBar, "position:y", viewport.Y - barH, 0.22);

        (Vector2 FromLocal, Vector2 ToLocal)[] shots =
        [
            (new Vector2(-58f, -118f), new Vector2(58f, -92f)),  // Shot 1: top corner & title banner
            (new Vector2(54f, -34f), new Vector2(-54f, 6f)),     // Shot 2: main portrait centerpiece
            (new Vector2(-42f, 114f), new Vector2(36f, 44f))     // Shot 3: type ribbon & description box
        ];

        const float zoom = 3.0f;
        foreach (var (fromLocal, toLocal) in shots)
        {
            if (ct.IsCancellationRequested)
                return;

            showcaseCard.Scale = Vector2.One * zoom;
            showcaseCard.Position = screenCenter - fromLocal * zoom;
            showcaseCard.Modulate = new Color(1f, 1f, 1f, 0f);

            var panTween = CreateTween().SetParallel(true);
            panTween.TweenProperty(showcaseCard, "position", screenCenter - toLocal * zoom, 1.05)
                .SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            panTween.TweenProperty(showcaseCard, "modulate:a", 1f, 0.18);

            await WaitSecondsAsync(0.87, ct);
            var fadeOutShot = CreateTween();
            fadeOutShot.TweenProperty(showcaseCard, "modulate:a", 0f, 0.18);
            await WaitSecondsAsync(0.20, ct);
        }

        // Retract letterbox bars & reparent card cleanly to stage for full reveal
        var lbOut = CreateTween().SetParallel(true);
        lbOut.TweenProperty(topBar, "position:y", -barH, 0.24);
        lbOut.TweenProperty(botBar, "position:y", viewport.Y, 0.24);
        showcaseCard.Reparent(stage, keepGlobalTransform: false);

        // 3. Full enlarged card reveal + Rare VFX + Confirm button
        float fullScale = Mathf.Clamp((viewport.Y / 1080f) * 1.48f, 1.15f, 1.56f);
        Vector2 showcaseTargetPos = new(viewport.X * 0.5f, viewport.Y * 0.44f);
        showcaseCard.Position = showcaseTargetPos;
        showcaseCard.Scale = Vector2.One * (fullScale * 1.18f);
        showcaseCard.Modulate = new Color(1f, 1f, 1f, 0f);

        var revealTween = CreateTween().SetParallel(true);
        revealTween.TweenProperty(showcaseCard, "modulate:a", 1f, 0.22);
        revealTween.TweenProperty(showcaseCard, "scale", Vector2.One * fullScale, 0.36)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);

        try
        {
            showcaseCard.ActivateRewardScreenGlow();
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] Rare showcase ActivateRewardScreenGlow failed: {ex.Message}");
        }

        SpawnVanillaBurstVfx(showcaseTargetPos, rare: true, targetParent: stage);
        SafePlaySfx("event:/sfx/ui/enchant_shimmer", 0.95f);
        string epochSfx = slot.Entry.IsUpgraded || slot.Entry.PityKind == SongPityKind.GrandPity50
            ? "event:/sfx/ui/timeline/ui_timeline_open_epoch"
            : "event:/sfx/ui/timeline/ui_timeline_unlock";
        SafePlaySfx(epochSfx, 0.90f);

        // Pity / Upgraded caption above confirm button
        if (slot.Entry.PityKind != SongPityKind.None || slot.Entry.IsUpgraded)
        {
            string pityTag = slot.Entry.PityKind switch
            {
                SongPityKind.GrandPity50 => LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgePity50", "50抽升级稀有"),
                SongPityKind.GrandPity30 => LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgePity30", "30抽大保底"),
                SongPityKind.SmallPity => LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgeSmallPity", "小保底"),
                _ => ""
            };
            string caption = string.Join(" · ", new[] { pityTag, slot.Entry.IsUpgraded ? LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgeUpgraded", "已升级+") : "" }.Where(s => !string.IsNullOrEmpty(s)));
            var rareTagLbl = CreateStyledLabel(caption, 20, RareGold);
            rareTagLbl.Position = new Vector2(viewport.X * 0.25f, viewport.Y * 0.745f);
            rareTagLbl.Size = new Vector2(viewport.X * 0.50f, 30f);
            stage.AddChild(rareTagLbl);
        }

        var (rareConfirmWrap, rareConfirmBtn, _) = CreateVanillaRibbonButton(
            LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.rareConfirm", "确认"),
            new Vector2(228f, 84f));
        rareConfirmWrap.Position = new Vector2(viewport.X * 0.5f - 114f, viewport.Y * 0.80f);
        rareConfirmWrap.Modulate = new Color(1f, 1f, 1f, 0f);
        stage.AddChild(rareConfirmWrap);

        await WaitSecondsAsync(0.22, ct);
        var btnIn = CreateTween();
        btnIn.TweenProperty(rareConfirmWrap, "modulate:a", 1f, 0.20);
        rareConfirmBtn.GrabFocus();

        // Await Confirm click
        var confirmTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rareConfirmBtn.Pressed += () => confirmTcs.TrySetResult();
        using var reg = ct.Register(() => confirmTcs.TrySetCanceled(ct));
        await confirmTcs.Task;

        // 4. Stop SFX immediately & fly/shrink showcase card directly to its grid slot
        CardPlaySfxPlayer.StopPlayer(_activeRareSfx);
        _activeRareSfx = null;
        rareConfirmWrap.Visible = false;

        Vector2 slotTargetPos = (slot.Holder?.GlobalPosition ?? (slot.Root.GlobalPosition + slot.BaseHolderPosition)) - stage.GlobalPosition;
        var shrinkTween = CreateTween().SetParallel(true);
        shrinkTween.TweenProperty(showcaseCard, "position", slotTargetPos, 0.40)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        shrinkTween.TweenProperty(showcaseCard, "scale", Vector2.One * slot.BaseCardScale, 0.40)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        shrinkTween.TweenProperty(backdrop, "modulate:a", 0f, 0.36);

        await WaitSecondsAsync(0.42, ct);

        RevealSlotVisuals(slot, playFxAndSfx: false);
        if (slot.Holder is { } landedHolder)
        {
            landedHolder.Scale = Vector2.One * slot.BaseCardScale;
            landedHolder.Modulate = Colors.White;
        }
        SafePlaySfx("event:/sfx/ui/cards/card_impact_into_single", 0.85f);

        stage.QueueFreeSafely();
        if (_skipAnimButton is not null)
            _skipAnimButton.Visible = !_revealCompleted && prevSkipVis;
    }

    private void RevealSlotInstant(SlotUi slot)
    {
        if (slot.Revealed)
            return;

        RevealSlotVisuals(slot, playFxAndSfx: false);
        if (slot.Holder is { } holder)
        {
            holder.Scale = Vector2.One * slot.BaseCardScale;
            holder.Modulate = Colors.White;
        }
    }

    private void RevealSlotVisuals(SlotUi slot, bool playFxAndSfx)
    {
        if (slot.Revealed)
            return;

        slot.Revealed = true;
        slot.CardBackPanel.Visible = false;
        if (slot.Holder is { } holder)
        {
            holder.Visible = true;
            holder.SetClickable(true);
        }

        var entry = slot.Entry;
        bool isRare = entry.Rarity == CardRarity.Rare;
        bool isUncommon = entry.Rarity == CardRarity.Uncommon;

        if ((isRare || isUncommon) && slot.CardNode is { } cardNode)
        {
            try
            {
                cardNode.ActivateRewardScreenGlow();
            }
            catch (Exception ex)
            {
                Log.Warn($"[{ModEntry.ModId}] ActivateRewardScreenGlow failed on slot {slot.Index}: {ex.Message}");
            }
        }

        UpdateSlotBadge(slot);

        if (!playFxAndSfx)
            return;

        Vector2 vfxPos = slot.Holder?.GlobalPosition ?? (slot.Root.GlobalPosition + slot.BaseHolderPosition);
        if (isRare)
        {
            PlayFlash(slot, RareGold, 0.48);
            SpawnVanillaBurstVfx(vfxPos, rare: true);
            SafePlaySfx("event:/sfx/ui/enchant_shimmer", 0.95f);
        }
        else if (isUncommon)
        {
            PlayFlash(slot, UncommonCyan, 0.34);
            SpawnVanillaBurstVfx(vfxPos, rare: false);
            SafePlaySfx("event:/sfx/ui/enchant_simple", 0.90f);
            SafePlaySfx("event:/sfx/ui/cards/card_impact_into_single", 0.80f);
        }
        else
        {
            if (entry.IsUpgraded)
                PlayFlash(slot, SelectedGreen, 0.24);
            SafePlaySfx("event:/sfx/ui/cards/card_impact_into_single", 0.80f);
        }
    }

    private void PlayFlash(SlotUi slot, Color color, double duration)
    {
        slot.FlashOverlay.Modulate = new Color(color.R, color.G, color.B, 0.85f);
        slot.FlashOverlay.Visible = true;
        var tween = CreateTween();
        tween.TweenProperty(slot.FlashOverlay, "modulate:a", 0f, duration)
            .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tween.TweenCallback(Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(slot.FlashOverlay))
                slot.FlashOverlay.Visible = false;
        }));
    }

    private void SpawnVanillaBurstVfx(Vector2 globalPos, bool rare, Control? targetParent = null)
    {
        Control? parent = targetParent ?? _vfxLayer;
        if (parent is null || !GodotObject.IsInstanceValid(parent))
            return;

        try
        {
            var burst = NLineBurstVfx.Create(globalPos);
            if (burst is not null)
            {
                burst.Modulate = rare ? RareGold : UncommonCyan;
                burst.Scale = Vector2.One * (rare ? 1.25f : 0.85f);
                parent.AddChild(burst);
                burst.GlobalPosition = globalPos;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] NLineBurstVfx spawn failed: {ex.Message}");
        }

        if (!rare)
            return;

        try
        {
            var starry = NStarryImpactVfx.Create(globalPos);
            if (starry is not null)
            {
                starry.Modulate = RareGold;
                starry.Scale = Vector2.One * 1.0f;
                parent.AddChild(starry);
                starry.GlobalPosition = globalPos;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] NStarryImpactVfx spawn failed: {ex.Message}");
        }
    }

    private void CompleteRevealPhase()
    {
        if (_revealCompleted)
            return;

        _revealCompleted = true;
        foreach (var slot in _slots)
        {
            RevealSlotInstant(slot);
            AdvancePityBarForSlot(slot, animate: false);
        }

        if (_skipAnimButton is not null)
            _skipAnimButton.Visible = false;
        if (_confirmControl is not null)
            _confirmControl.Visible = true;
        if (_confirmButton is not null)
            _confirmButton.GrabFocus();

        RefreshSelectionControls();
    }

    private void OnSkipAnimPressed()
    {
        _skipRequested = true;
        SafePlaySfx("event:/sfx/ui/clicks/ui_click", 0.9f);
        CompleteRevealPhase();
    }

    private void OnCardHolderPressed(int index)
    {
        if (index < 0 || index >= _slots.Count)
            return;

        var slot = _slots[index];
        if (!slot.Revealed)
            return;

        SetSlotSelected(slot, !slot.Selected, playSound: true);
        RefreshSelectionControls();
    }

    private void SetSlotSelected(SlotUi slot, bool selected, bool playSound)
    {
        if (slot.Selected == selected)
            return;

        slot.Selected = selected;
        slot.SelectionFrame.Visible = selected;

        if (slot.Holder is { } holder)
        {
            var tween = CreateTween();
            Vector2 targetPos = selected
                ? slot.BaseHolderPosition + new Vector2(0f, -12f)
                : slot.BaseHolderPosition;
            tween.TweenProperty(holder, "position", targetPos, 0.12)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        }

        if (playSound)
            SafePlaySfx(selected ? "event:/sfx/ui/clicks/ui_checkbox_on" : "event:/sfx/ui/clicks/ui_checkbox_off", 0.9f);

        UpdateSlotBadge(slot);
    }

    private void UpdateSlotBadge(SlotUi slot)
    {
        if (!slot.Revealed)
        {
            slot.StatusBadge.Visible = false;
            return;
        }

        var parts = new List<string>();
        if (slot.Selected)
            parts.Add(LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgeSelected", "✓ 已选"));

        switch (slot.Entry.PityKind)
        {
            case SongPityKind.GrandPity50:
                parts.Add(LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgePity50", "50大保底"));
                break;
            case SongPityKind.GrandPity30:
                parts.Add(LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgePity30", "30大保底"));
                break;
            case SongPityKind.SmallPity:
                parts.Add(LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgeSmallPity", "小保底"));
                break;
        }

        if (slot.Entry.IsUpgraded)
            parts.Add(LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.badgeUpgraded", "已升级+"));

        if (parts.Count == 0)
        {
            slot.StatusBadge.Visible = false;
            return;
        }

        slot.StatusBadge.Text = string.Join(" · ", parts);
        slot.StatusBadge.AddThemeColorOverride("font_color", slot.Selected
            ? SelectedGreen
            : slot.Entry.Rarity == CardRarity.Rare
                ? RareGold
                : slot.Entry.Rarity == CardRarity.Uncommon
                    ? UncommonCyan
                    : Parchment);
        slot.StatusBadge.Visible = true;
    }

    private void RefreshSelectionControls()
    {
        if (!_revealCompleted)
            return;

        int picked = _slots.Count(s => s.Selected);
        if (_hintLabel is not null)
        {
            _hintLabel.Text = FormatUi(
                "VIRIDIS_EVENT_SONG_GACHA.ui.pickHint",
                "点击卡牌选择加入牌组（已选 {Count}/10）· 右键可查看详情",
                ("Count", picked));
        }

        if (_confirmButtonLabel is not null)
        {
            _confirmButtonLabel.Text = picked > 0
                ? FormatUi("VIRIDIS_EVENT_SONG_GACHA.ui.confirmPick", "加入牌组 ({Count})", ("Count", picked))
                : LookupUi("VIRIDIS_EVENT_SONG_GACHA.ui.skipPick", "继续");
        }
    }

    private void OpenCardInspect(int index)
    {
        try
        {
            var inspect = NGame.Instance?.GetInspectCardScreen();
            inspect?.Open(_allModels, index, false);
        }
        catch (Exception ex)
        {
            Log.Warn($"[{ModEntry.ModId}] OpenCardInspect failed: {ex.Message}");
        }
    }

    private void OnConfirmPressed()
    {
        if (_closed)
            return;

        var chosen = _slots.Where(s => s.Selected).Select(s => s.Entry.Card).ToList();
        SafePlaySfx("event:/sfx/ui/clicks/ui_click", 0.9f);
        _tcs.TrySetResult(chosen);
    }

    private async Task WaitSecondsAsync(double seconds, CancellationToken ct)
    {
        if (seconds <= 0 || ct.IsCancellationRequested || !GodotObject.IsInstanceValid(this))
            return;

        var tree = GetTree();
        if (tree is null)
            return;

        var timer = tree.CreateTimer(seconds);
        await ToSignal(timer, SceneTreeTimer.SignalName.Timeout);
    }

    private static string LookupUi(string key, string fallback)
    {
        try
        {
            var loc = LocString.GetIfExists("events", key);
            return loc is not null ? loc.GetFormattedText() : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    private static string FormatUi(string key, string fallback, params (string Name, object Value)[] vars)
    {
        try
        {
            var loc = LocString.GetIfExists("events", key);
            if (loc is not null)
            {
                foreach (var (name, value) in vars)
                {
                    if (value is int iv)
                        loc.Add(name, iv);
                    else if (value is decimal dv)
                        loc.Add(name, dv);
                    else
                        loc.Add(name, value?.ToString() ?? "");
                }
                return loc.GetFormattedText();
            }
        }
        catch
        {
        }

        string text = fallback;
        foreach (var (name, value) in vars)
            text = text.Replace($"{{{name}}}", value?.ToString() ?? "");
        return text;
    }

    private static void SafePlaySfx(string sfxPath, float volume)
    {
        try
        {
            SfxCmd.Play(sfxPath, volume);
        }
        catch
        {
        }
    }

    private static (Control Wrapper, Button HitButton, Label Caption) CreateVanillaRibbonButton(string text, Vector2 size)
    {
        var wrap = new Control
        {
            CustomMinimumSize = size,
            Size = size,
            PivotOffset = size * 0.5f,
            MouseFilter = MouseFilterEnum.Pass
        };

        Texture2D? btnTex = null;
        Texture2D? outlineTex = null;
        Font? boldFont = null;
        try
        {
            btnTex = PreloadManager.Cache.GetTexture2D(ProceedBtnTexPath) ?? GD.Load<Texture2D>(ProceedBtnTexPath);
            outlineTex = PreloadManager.Cache.GetTexture2D(ProceedBtnOutlinePath) ?? GD.Load<Texture2D>(ProceedBtnOutlinePath);
            boldFont = GD.Load<Font>(KreonBoldFontPath);
        }
        catch
        {
        }

        TextureRect? outlineRect = null;
        if (btnTex is not null)
        {
            var shadow = new TextureRect
            {
                Texture = btnTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Modulate = new Color(0f, 0f, 0f, 0.35f),
                Position = new Vector2(4f, 6f),
                Size = size,
                MouseFilter = MouseFilterEnum.Ignore
            };
            wrap.AddChild(shadow);

            var bgRect = new TextureRect
            {
                Texture = btnTex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                Size = size,
                MouseFilter = MouseFilterEnum.Ignore
            };
            wrap.AddChild(bgRect);

            if (outlineTex is not null)
            {
                outlineRect = new TextureRect
                {
                    Texture = outlineTex,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    Modulate = Colors.Transparent,
                    Size = size,
                    MouseFilter = MouseFilterEnum.Ignore
                };
                wrap.AddChild(outlineRect);
            }
        }
        else
        {
            var fallbackPanel = new Panel
            {
                Position = new Vector2(0f, 12f),
                Size = new Vector2(size.X, size.Y - 24f),
                MouseFilter = MouseFilterEnum.Ignore
            };
            fallbackPanel.AddThemeStyleboxOverride("panel", CreatePanelStyle(new Color("264f42"), GoldBright, 2, 12, new Color(0f, 0f, 0f, 0.45f), 6));
            wrap.AddChild(fallbackPanel);
        }

        var caption = new Label
        {
            Text = text,
            Position = new Vector2(18f, 0f),
            Size = new Vector2(size.X - 36f, size.Y),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        if (boldFont is not null)
            caption.AddThemeFontOverride("font", boldFont);
        caption.AddThemeFontSizeOverride("font_size", 21);
        caption.AddThemeColorOverride("font_color", new Color("fff6df"));
        caption.AddThemeColorOverride("font_outline_color", InkDark);
        caption.AddThemeConstantOverride("outline_size", 4);
        wrap.AddChild(caption);

        var hitButton = new Button
        {
            Flat = true,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        hitButton.SetAnchorsPreset(LayoutPreset.FullRect);
        var emptyStyle = new StyleBoxEmpty();
        hitButton.AddThemeStyleboxOverride("normal", emptyStyle);
        hitButton.AddThemeStyleboxOverride("hover", emptyStyle);
        hitButton.AddThemeStyleboxOverride("pressed", emptyStyle);
        hitButton.AddThemeStyleboxOverride("focus", emptyStyle);
        hitButton.AddThemeStyleboxOverride("disabled", emptyStyle);
        wrap.AddChild(hitButton);

        hitButton.MouseEntered += () =>
        {
            SafePlaySfx("event:/sfx/ui/clicks/ui_hover", 0.65f);
            if (outlineRect is not null)
                outlineRect.Modulate = GoldBright;
            var t = wrap.CreateTween();
            t.TweenProperty(wrap, "scale", Vector2.One * 1.05f, 0.10).SetEase(Tween.EaseType.Out);
        };
        hitButton.MouseExited += () =>
        {
            if (outlineRect is not null)
                outlineRect.Modulate = Colors.Transparent;
            var t = wrap.CreateTween();
            t.TweenProperty(wrap, "scale", Vector2.One, 0.10).SetEase(Tween.EaseType.Out);
        };
        hitButton.ButtonDown += () =>
        {
            wrap.Scale = Vector2.One * 0.96f;
        };
        hitButton.ButtonUp += () =>
        {
            wrap.Scale = Vector2.One * 1.03f;
        };

        return (wrap, hitButton, caption);
    }

    private static Label CreateStyledLabel(string text, int fontSize, Color color)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", InkDark);
        label.AddThemeConstantOverride("outline_size", 3);
        return label;
    }

    private static Button CreateSimpleActionButton(string text, Color bgColor, Color textColor)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(180f, 48f),
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        button.AddThemeFontSizeOverride("font_size", 18);
        button.AddThemeColorOverride("font_color", textColor);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_focus_color", Colors.White);
        button.AddThemeColorOverride("font_outline_color", InkDark);
        button.AddThemeConstantOverride("outline_size", 2);

        var normal = CreatePanelStyle(bgColor, GoldBright, 2, 10, new Color(0f, 0f, 0f, 0.5f), 4);
        normal.ContentMarginLeft = 18;
        normal.ContentMarginRight = 18;
        normal.ContentMarginTop = 8;
        normal.ContentMarginBottom = 8;

        var hover = CreatePanelStyle(bgColor.Lightened(0.14f), GoldBright, 2, 10, new Color(GoldBright.R, GoldBright.G, GoldBright.B, 0.35f), 8);
        hover.ContentMarginLeft = 18;
        hover.ContentMarginRight = 18;
        hover.ContentMarginTop = 8;
        hover.ContentMarginBottom = 8;

        var pressed = CreatePanelStyle(bgColor.Darkened(0.15f), GoldBright, 2, 10, Colors.Transparent, 2);
        pressed.ContentMarginLeft = 18;
        pressed.ContentMarginRight = 18;
        pressed.ContentMarginTop = 8;
        pressed.ContentMarginBottom = 8;

        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", hover);
        button.AddThemeStyleboxOverride("focus", hover);
        button.AddThemeStyleboxOverride("pressed", pressed);
        return button;
    }

    private static StyleBoxFlat CreatePanelStyle(
        Color bgColor,
        Color borderColor,
        int borderWidth,
        int cornerRadius,
        Color shadowColor,
        int shadowSize)
    {
        return new StyleBoxFlat
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = cornerRadius,
            CornerRadiusTopRight = cornerRadius,
            CornerRadiusBottomLeft = cornerRadius,
            CornerRadiusBottomRight = cornerRadius,
            ShadowColor = shadowColor,
            ShadowSize = shadowSize
        };
    }
}
