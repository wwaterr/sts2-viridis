(() => {
  const state = {
    cards: [],
    cardsByClass: new Map(),
    drafts: {},
    newCards: {},
    submissions: [],
    cardHistory: {},
    filteredCards: [],
    selectedClass: null,
    editingNewCardId: null,
    artPreviewMode: "set1", // "set1" | "set2"
    mode: "merryxmas",
    modeLabel: "0.7.3-merryXmas",
    hasIsolatedCards: false,
    showIsolated: false,
    activeArtSlot: "set2",  // "set1" | "set2" (paste & crop target)
    defaultAuthor: "",
    bootVersion: Date.now(),
    artVersions: {},
    sfxVersions: {},
    dirty: false,
    submitting: false,
    lastSubmittedBatchId: null,
    selectedBatchId: null,
  };

  const RARITY_LABEL = {
    Basic: "初始",
    Common: "普通",
    Uncommon: "罕见",
    Rare: "稀有",
    Ancient: "先古",
    Token: "衍生",
    Status: "状态",
    Event: "事件",
  };

  const TYPE_LABEL = {
    Attack: "攻击",
    Skill: "技能",
    Power: "能力",
    Status: "状态",
    Curse: "诅咒",
  };

  const KW_LABEL = {
    Exhaust: "消耗",
    Innate: "固有",
    Retain: "保留",
    Ethereal: "虚无",
    Unplayable: "不能被打出",
    Eternal: "永恒",
    Cultivate: "栽培",
    PermanentCultivate: "永久栽培",
    Grow: "生长",
    Gymnosperm: "裸子植物",
    TargetedHarvest: "定向收获",
    Viewer: "同接",
    Kaozi: "考子",
    AntiStomp: "反踩",
    Chuanzi: "串子",
    FarmerForm: "老农形态",
  };

  const STATUS_LABEL = {
    pending: "待执行",
    in_progress: "执行中",
    applied: "已完成",
    partial: "部分完成",
    rejected: "已驳回",
  };

  const $ = (id) => document.getElementById(id);

  function toast(msg) {
    const el = $("toast");
    el.textContent = msg;
    el.classList.add("show");
    clearTimeout(toast._t);
    toast._t = setTimeout(() => el.classList.remove("show"), 2600);
  }

  function escapeHtml(s) {
    return String(s ?? "")
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll('"', "&quot;");
  }

  function renderRichText(raw) {
    let html = escapeHtml(raw || "");
    html = html.replace(/\[gold\](.*?)\[\/gold\]/gs, '<span class="rt-gold">$1</span>');
    html = html.replace(/\[green\](.*?)\[\/green\]/gs, '<span class="rt-green">$1</span>');
    html = html.replace(/\[red\](.*?)\[\/red\]/gs, '<span class="rt-red">$1</span>');
    html = html.replace(/\[blue\](.*?)\[\/blue\]/gs, '<span class="rt-blue">$1</span>');
    html = html.replace(/\[energy\]/g, '<span class="rt-energy">⚡</span>');
    return html;
  }

  function cardCostLabel(card) {
    if (card.cost === card.upgraded_cost) return String(card.cost);
    return `${card.cost}→${card.upgraded_cost}`;
  }

  function artUrl(kind, className) {
    const v = state.artVersions[className] || state.bootVersion;
    return `/api/art/${kind}/${encodeURIComponent(className)}?m=${encodeURIComponent(state.mode)}&v=${v}`;
  }

  function bumpCardArt(className) {
    state.artVersions[className] = Date.now();
  }

  function bumpCardSfx(className) {
    state.sfxVersions[className] = Date.now();
  }

  async function api(path, options = {}) {
    const res = await fetch(path, {
      headers: { "Content-Type": "application/json", ...(options.headers || {}) },
      ...options,
    });
    const text = await res.text();
    let data = {};
    try {
      data = text ? JSON.parse(text) : {};
    } catch {
      throw new Error(`HTTP ${res.status}`);
    }
    if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
    return data;
  }

  function modeBadgeHtml(mode, label) {
    const lbl = label || state.modeLabel || "0.7.3-merryXmas";
    return `<span class="mode-pill mode-pill-b">${escapeHtml(lbl)}</span>`;
  }

  function syncVersionUi() {
    const isoWrap = $("toggleShowIsolatedWrap");
    if (isoWrap) {
      isoWrap.classList.toggle("hidden", !state.hasIsolatedCards);
    }
    const poolTitle = $("poolControlTitle");
    if (poolTitle) {
      poolTitle.textContent = "卡池归属（card_pools.json）";
    }
  }

  async function loadState(silent = false, forceRefresh = false) {
    try {
      const url = forceRefresh ? "/api/state?refresh=1" : "/api/state";
      const data = await api(url);
      // Preserve any already-fetched source_code across non-refresh state syncs
      const prevSources = forceRefresh
        ? null
        : new Map(state.cards.filter((c) => c.source_code).map((c) => [c.class_name, c.source_code]));
      state.cards = data.cards || [];
      if (prevSources) {
        for (const c of state.cards) {
          if (!c.source_code && prevSources.has(c.class_name)) {
            c.source_code = prevSources.get(c.class_name);
          }
        }
      }
      state.cardsByClass = new Map(state.cards.map((c) => [c.class_name, c]));
      state.drafts = data.drafts || {};
      state.newCards = data.new_cards || {};
      state.submissions = (data.submissions || []).slice().reverse();
      state.cardHistory = data.card_history || {};
      state.defaultAuthor = data.default_author || "";
      state.mode = data.mode || "merryxmas";
      state.modeLabel = data.mode_label || "0.7.3-merryXmas";
      state.hasIsolatedCards = !!data.has_isolated_cards;
      if (!state.hasIsolatedCards) {
        state.showIsolated = false;
        const isoCb = $("toggleShowIsolated");
        if (isoCb) isoCb.checked = false;
      }
      syncVersionUi();
      if (forceRefresh) {
        state.bootVersion = Date.now();
        state.artVersions = {};
        state.sfxVersions = {};
      }
      updateHeaderStats();
      applyFilters();
      if (state.selectedClass) {
        const stillExists = state.cardsByClass.has(state.selectedClass);
        if (!stillExists) {
          state.selectedClass = null;
          state.dirty = false;
          $("emptyInspector").classList.remove("hidden");
          $("inspectorContent").classList.add("hidden");
        } else if (!state.dirty) {
          renderInspector(state.selectedClass);
        }
      }
      if (!silent) toast("已同步最新卡牌与提交状态");
    } catch (err) {
      toast(`加载失败：${err.message}`);
    }
  }

  function updateHeaderStats() {
    const isolatedCards = state.cards.filter((c) => c.is_isolated).length;
    const visibleTotal = state.showIsolated ? state.cards.length : state.cards.length - isolatedCards;
    const set2 = state.cards.filter((c) => c.art.has_set2 && (!c.is_isolated || state.showIsolated)).length;
    const draftCount = Object.keys(state.drafts).length;
    const newCount = Object.keys(state.newCards).length;
    const totalPending = draftCount + newCount;
    const pendingBatches = state.submissions.filter((b) => b.status === "pending" || b.status === "in_progress").length;
    const isoInfo = state.hasIsolatedCards && !state.showIsolated ? `（已隐藏 ${isolatedCards} 张隔离乐曲卡）` : "";

    $("statsLine").textContent =
      `[${state.modeLabel}] 共 ${visibleTotal} 张卡牌${isoInfo} · 第二套已接入 ${set2} 张 · 改卡草稿 ${draftCount} / 新卡草稿 ${newCount} · 待执行批次 ${pendingBatches} 个`;
    $("draftCountBadge").textContent = String(totalPending);
    $("pendingBatchCount").textContent = String(pendingBatches);
    $("btnOpenSubmit").disabled = totalPending === 0;
  }

  function matchesCostFilter(rawCost, costFilter) {
    if (costFilter === "ALL") return true;
    const s = String(rawCost ?? "").trim();
    const upper = s.toUpperCase();
    if (costFilter === "X") return upper === "X" || upper.startsWith("X(") || upper.startsWith("【X】");
    const numMatch = s.match(/-?\d+/);
    const num = numMatch ? parseInt(numMatch[0], 10) : NaN;
    if (costFilter === "UNPLAYABLE") return Number.isFinite(num) && num < 0;
    if (costFilter === "4+") return Number.isFinite(num) && num >= 4;
    const target = parseInt(costFilter, 10);
    return Number.isFinite(num) && num === target;
  }

  function applyFilters() {
    const q = $("searchInput").value.trim().toLowerCase();
    const rarity = $("filterRarity").value;
    const type = $("filterType").value;
    const costFilter = $("filterCost").value;
    const poolFilter = $("filterPool").value;
    const artFilter = $("filterArt").value;
    const revFilter = $("filterReview").value;

    state.filteredCards =
      revFilter === "NEW_ONLY"
        ? []
        : state.cards.filter((card) => {
            if (card.is_isolated && !state.showIsolated) return false;
            const draft = state.drafts[card.class_name];
            if (rarity !== "ALL" && card.rarity !== rarity) return false;
            if (type !== "ALL" && card.card_type !== type) return false;
            if (!matchesCostFilter(card.cost, costFilter)) return false;
            const obtainable = card.in_obtainable_pool !== undefined
              ? !!card.in_obtainable_pool
              : card.pool === "ViridisCardPool";
            if (poolFilter === "OBTAINABLE" && !obtainable) return false;
            if (poolFilter === "TOKEN_OR_DISABLED" && obtainable) return false;
            if (poolFilter === "POOL1" && !card.in_pool1) return false;
            if (poolFilter === "POOL2" && !card.in_pool2) return false;
            if (poolFilter === "BOTH" && !(card.in_pool1 && card.in_pool2)) return false;
            if (poolFilter === "NEITHER" && (card.in_pool1 || card.in_pool2)) return false;
            if (artFilter === "HAS_SET2" && !card.art.has_set2) return false;
            if (artFilter === "NO_SET2" && card.art.has_set2) return false;
            if (artFilter === "SET1_PLACEHOLDER" && !card.art.set1_is_placeholder) return false;
            if (revFilter === "HAS_DRAFT" && !draft) return false;
            if (revFilter === "HAS_STAGED_ART" && (!draft || (draft.art_action !== "set" && draft.art_set1_action !== "set"))) return false;
            if (revFilter === "HAS_SFX" && !(card.sfx && card.sfx.has_sfx)) return false;
            if (revFilter === "HAS_STAGED_SFX" && (!draft || draft.sfx_action !== "set")) return false;
            if (revFilter === "HAS_ANNOTATION") {
              const hasLiveAnn = !!(card.annotation && card.annotation.trim());
              const hasDraftAnn = !!(draft && draft.annotation != null && String(draft.annotation).trim());
              if (!hasLiveAnn && !hasDraftAnn) return false;
            }
            if (revFilter === "POOL_CHANGE" && (!draft || (draft.pool1_target == null && draft.pool2_target == null && !draft.pool_target))) return false;
            if (revFilter === "MULTIPLAYER" && !card.multiplayer_only) return false;

            if (q) {
              const hay = [
                card.title_zhs,
                card.title_eng,
                card.class_name,
                card.snake_name,
                card.desc_zhs_base,
                card.desc_zhs_upgraded,
                card.desc_eng_base,
                card.annotation || "",
                draft?.annotation || "",
                draft?.notes || "",
                (draft?.tags || []).join(" "),
              ]
                .join("\n")
                .toLowerCase();
              if (!hay.includes(q)) return false;
            }
            return true;
          });

    const filteredNewCards = Object.values(state.newCards).filter((nc) => {
      if (rarity !== "ALL" && nc.rarity !== rarity) return false;
      if (type !== "ALL" && nc.card_type !== type) return false;
      if (!matchesCostFilter(nc.cost, costFilter)) return false;
      const ncObtainable = (nc.pool || "ViridisCardPool") === "ViridisCardPool";
      if (poolFilter === "OBTAINABLE" && !ncObtainable) return false;
      if (poolFilter === "TOKEN_OR_DISABLED" && ncObtainable) return false;
      if (revFilter === "HAS_ANNOTATION" && !(nc.annotation && nc.annotation.trim())) return false;
      if (revFilter === "POOL_CHANGE" || revFilter === "MULTIPLAYER") return false;
      if (q) {
        const hay = [nc.title_zhs, nc.title_eng, nc.class_name_hint, nc.description, nc.annotation || "", nc.mechanics_notes].join("\n").toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });

    const baseCardsCount = state.showIsolated
      ? state.cards.length
      : state.cards.filter((c) => !c.is_isolated).length;
    const ncSuffix = filteredNewCards.length ? ` + ${filteredNewCards.length} 张拟新增` : "";
    $("filteredCount").textContent = `${state.filteredCards.length} / ${baseCardsCount} 张${ncSuffix}`;
    renderGallery(filteredNewCards);
  }

  function pickGalleryThumbUrl(card, draft) {
    if (state.artPreviewMode === "set2") {
      if (draft?.art_action === "set") return artUrl("staged2", card.class_name);
      if (draft?.art_action !== "remove" && card.art.has_set2) return artUrl("set2", card.class_name);
    }
    if (draft?.art_set1_action === "set") return artUrl("staged1", card.class_name);
    return artUrl("set1", card.class_name);
  }

  function buildCardBadgesHtml(card, draft) {
    const badges = [];
    if (card.is_isolated) {
      badges.push('<span class="mini-pill pill-isolated">已隔离</span>');
    }
    if (draft?.pool_target === "ViridisCardPool") {
      badges.push('<span class="mini-pill pill-new">拟+角色池</span>');
    } else if (draft?.pool_target === "TokenCardPool") {
      badges.push('<span class="mini-pill pill-remove">拟+Token池</span>');
    }
    if (draft?.pool1_target === true) {
      badges.push('<span class="mini-pill pill-new">拟+池1</span>');
    } else if (draft?.pool1_target === false) {
      badges.push('<span class="mini-pill pill-remove">拟-池1</span>');
    }
    if (draft?.pool2_target === true) {
      badges.push('<span class="mini-pill pill-new">拟+B池</span>');
    } else if (draft?.pool2_target === false) {
      badges.push('<span class="mini-pill pill-remove">拟-B池</span>');
    }

    const obtainable = card.in_obtainable_pool !== undefined
      ? !!card.in_obtainable_pool
      : card.pool === "ViridisCardPool";
    if (obtainable) {
      badges.push(`<span class="mini-pill">可获得</span>`);
    } else {
      const noRef = !(card.referenced_by && card.referenced_by.length);
      badges.push(`<span class="mini-pill">${noRef ? "衍生/停用" : "衍生"}</span>`);
    }
    if (card.art.has_set2 && draft?.art_action !== "remove") {
      badges.push('<span class="mini-pill pill-set2">第二套</span>');
    }
    if (draft?.art_set1_action === "set") {
      badges.push('<span class="mini-pill pill-art1">新第一套</span>');
    } else if (draft?.art_set1_action === "remove") {
      badges.push('<span class="mini-pill pill-remove">待移除第一套</span>');
    }
    if (draft?.art_action === "set") {
      badges.push('<span class="mini-pill pill-art">新第二套</span>');
    } else if (draft?.art_action === "remove") {
      badges.push('<span class="mini-pill pill-remove">待移除第二套</span>');
    }
    if (draft?.sfx_action === "set") {
      badges.push('<span class="mini-pill pill-sfx">🔊 新音效</span>');
    } else if (draft?.sfx_action === "remove") {
      badges.push('<span class="mini-pill pill-remove">待移除音效</span>');
    } else if (card.sfx?.has_sfx) {
      badges.push('<span class="mini-pill pill-sfx">🔊</span>');
    }
    if (draft && draft.annotation != null) {
      badges.push('<span class="mini-pill pill-ann">💬 拟改注释</span>');
    } else if (card.annotation && card.annotation.trim()) {
      badges.push('<span class="mini-pill pill-ann">💬</span>');
    }
    if (draft && (draft.notes?.trim() || Object.values(draft.proposed || {}).some((v) => String(v).trim()))) {
      badges.push('<span class="mini-pill pill-draft">有意见</span>');
    }
    if (card.multiplayer_only) {
      badges.push('<span class="mini-pill">多人</span>');
    }
    return badges.join("");
  }

  function syncCardTileOrFilter(className) {
    const revFilter = $("filterReview").value;
    if (revFilter !== "ALL") {
      applyFilters();
      return;
    }
    const card = getCard(className);
    if (!card) return;
    const tile = document.querySelector(`.card-tile[data-cls="${CSS.escape(className)}"]`);
    if (!tile) return;
    const draft = state.drafts[className];
    const badgesEl = tile.querySelector(".tile-badges");
    if (badgesEl) badgesEl.innerHTML = buildCardBadgesHtml(card, draft);
    const imgEl = tile.querySelector(".tile-thumb-wrap img");
    if (imgEl) {
      const desired = pickGalleryThumbUrl(card, draft);
      if (imgEl.getAttribute("src") !== desired) {
        imgEl.src = desired;
      }
    }
  }

  function renderGallery(filteredNewCards = []) {
    const grid = $("cardGrid");
    const frag = document.createDocumentFragment();

    // Render drafted New Cards first
    for (const nc of filteredNewCards) {
      const tile = document.createElement("div");
      tile.className = `card-tile new-card-tile rarity-${nc.rarity || "Common"}`;
      const v = state.artVersions[nc.temp_id] || state.bootVersion;
      const thumbHtml = nc.has_art_set1
        ? `<img src="/api/art/new1/${encodeURIComponent(nc.temp_id)}?v=${v}" alt="${escapeHtml(nc.title_zhs)}" />`
        : nc.has_art_set2
        ? `<img src="/api/art/new2/${encodeURIComponent(nc.temp_id)}?v=${v}" alt="${escapeHtml(nc.title_zhs)}" />`
        : `<div class="drop-placeholder" style="height:100%;display:grid;place-items:center;"><div style="font-size:28px;">✨</div></div>`;
      const poolTag = nc.pool === "TokenCardPool" ? '<span class="mini-pill pill-pool-token">Token池</span>' : "";
      tile.innerHTML = `
        <div class="tile-thumb-wrap">
          ${thumbHtml}
          <div class="tile-cost">${escapeHtml(nc.cost || "1")}</div>
          <div class="tile-badges">
            <span class="mini-pill pill-new">✨ 拟新增</span>
            ${poolTag}
          </div>
        </div>
        <div class="tile-body">
          <div class="tile-title-row">
            <div class="tile-title" title="${escapeHtml(nc.title_zhs)}">${escapeHtml(nc.title_zhs)}</div>
            <div class="tile-type">${RARITY_LABEL[nc.rarity] || nc.rarity}·${TYPE_LABEL[nc.card_type] || nc.card_type}</div>
          </div>
          <div class="tile-desc">${escapeHtml(nc.description || "点击编辑新卡描述...")}</div>
        </div>
      `;
      tile.addEventListener("click", () => openNewCardModal(nc.temp_id));
      frag.appendChild(tile);
    }

    for (const card of state.filteredCards) {
      const draft = state.drafts[card.class_name];
      const tile = document.createElement("div");
      tile.className =
        `card-tile rarity-${card.rarity}` +
        (card.pool === "TokenCardPool" ? " pool-token" : "") +
        (card.class_name === state.selectedClass ? " selected" : "");
      tile.dataset.cls = card.class_name;

      tile.innerHTML = `
        <div class="tile-thumb-wrap">
          <img loading="lazy" decoding="async" src="${pickGalleryThumbUrl(card, draft)}" alt="${escapeHtml(card.title_zhs)}" />
          <div class="tile-cost">${escapeHtml(cardCostLabel(card))}</div>
          <div class="tile-badges">${buildCardBadgesHtml(card, draft)}</div>
        </div>
        <div class="tile-body">
          <div class="tile-title-row">
            <div class="tile-title" title="${escapeHtml(card.title_zhs)}">${escapeHtml(card.title_zhs)}</div>
            <div class="tile-type">${RARITY_LABEL[card.rarity] || card.rarity}·${TYPE_LABEL[card.card_type] || card.card_type}</div>
          </div>
          <div class="tile-desc">${renderRichText(card.desc_zhs_base)}</div>
        </div>
      `;
      tile.addEventListener("click", () => selectCard(card.class_name));
      frag.appendChild(tile);
    }

    grid.replaceChildren(frag);
  }

  function selectCard(className) {
    if (state.dirty && state.selectedClass && state.selectedClass !== className) {
      saveCurrentDraft(true, state.selectedClass);
    }
    state.selectedClass = className;
    renderInspector(className);
    document.querySelectorAll(".card-tile.selected").forEach((el) => {
      if (el.dataset.cls !== className) el.classList.remove("selected");
    });
    const activeTile = document.querySelector(`.card-tile[data-cls="${CSS.escape(className)}"]`);
    if (activeTile) activeTile.classList.add("selected");
  }

  function getCard(className) {
    return state.cardsByClass.get(className) || state.cards.find((c) => c.class_name === className);
  }

  async function ensureCardSourceCode(className) {
    const card = getCard(className);
    if (!card) return;
    if (typeof card.source_code === "string") {
      if (state.selectedClass === className) {
        $("inspSourceCode").textContent = card.source_code;
      }
      return;
    }
    $("inspSourceCode").textContent = "加载源码中...";
    try {
      const data = await api(`/api/cards/${encodeURIComponent(className)}`);
      card.source_code = data.source_code || "";
      if (state.selectedClass === className) {
        $("inspSourceCode").textContent = card.source_code;
      }
    } catch (err) {
      if (state.selectedClass === className) {
        $("inspSourceCode").textContent = `加载源码失败：${err.message}`;
      }
    }
  }

  function renderInspector(className) {
    const card = getCard(className);
    if (!card) return;
    const draft = state.drafts[className] || null;
    state.dirty = false;

    $("emptyInspector").classList.add("hidden");
    $("inspectorContent").classList.remove("hidden");

    $("inspCost").textContent = cardCostLabel(card);
    $("inspTitleZhs").textContent = card.title_zhs;
    $("inspTitleEng").textContent = card.title_eng;
    $("inspClassName").textContent = card.class_name;
    $("inspSourceLoc").textContent = `${card.source_file}:${card.start_line}`;

    const pills = [
      `稀有度：${RARITY_LABEL[card.rarity] || card.rarity}`,
      `类型：${TYPE_LABEL[card.card_type] || card.card_type}`,
      `目标：${card.target}`,
      `卡池：${card.pool}`,
    ];
    if (card.multiplayer_only) pills.push("多人模式专属");
    if (card.targeted_harvest) pills.push(`定向收获 → ${card.targeted_harvest}`);
    $("inspMetaPills").innerHTML = pills.map((p) => `<span class="meta-pill">${escapeHtml(p)}</span>`).join("");

    $("inspDescBase").innerHTML = renderRichText(card.desc_zhs_base);
    $("inspDescUpgraded").innerHTML = renderRichText(card.desc_zhs_upgraded);
    $("inspKwBase").innerHTML = (card.keywords || [])
      .map((k) => `<span class="kw-chip">${escapeHtml(KW_LABEL[k] || k)}</span>`)
      .join("");
    $("inspKwUpgraded").innerHTML = (card.upgraded_keywords || [])
      .map((k) => `<span class="kw-chip">${escapeHtml(KW_LABEL[k] || k)}</span>`)
      .join("");

    const varEntries = Object.entries(card.dynamic_vars || {});
    if (varEntries.length > 0) {
      $("inspVarsSection").classList.remove("hidden");
      $("inspVarsGrid").innerHTML = varEntries
        .map(([k, v]) => {
          const diff = v.upgrade_delta ? ` → <span class="rt-green">${v.upgraded}</span>` : "";
          return `<span class="var-chip">${escapeHtml(k)}: ${v.base}${diff}</span>`;
        })
        .join("");
    } else {
      $("inspVarsSection").classList.add("hidden");
    }

    $("inspLocKey").textContent = card.loc_key;
    $("inspDescZhsRaw").textContent = card.desc_zhs_raw;
    $("inspDescEngBase").innerHTML = renderRichText(card.desc_eng_base);
    $("inspDescEngUpgraded").innerHTML = renderRichText(card.desc_eng_upgraded);
    ensureCardSourceCode(className);

    // Art section
    const [rw, rh] = card.art.recommended_size || [500, 380];
    $("inspArtSpec").textContent = card.art.is_ancient_aspect
      ? `${rw} × ${rh} · 2:3 先古竖版`
      : `${rw} × ${rh} · 25:19 横版`;

    $("artDropzone1").classList.toggle("ancient-aspect", !!card.art.is_ancient_aspect);
    $("artDropzone").classList.toggle("ancient-aspect", !!card.art.is_ancient_aspect);

    // Choose sensible default active slot if only one slot has a staged image
    if (draft?.art_set1_action === "set" && draft?.art_action !== "set") {
      state.activeArtSlot = "set1";
    } else if (draft?.art_action === "set" && draft?.art_set1_action !== "set") {
      state.activeArtSlot = "set2";
    }

    renderArtSlots(card, draft);
    renderSfxSlot(card, draft);
    renderAnnotationSlot(card, draft);

    // Version-aware pool control & reference info
    renderPoolControl(card, draft);

    // Draft form
    const tags = new Set(draft?.tags || []);
    document.querySelectorAll("#tagPicker .tag-chip").forEach((chip) => {
      chip.classList.toggle("active", tags.has(chip.dataset.tag));
    });
    $("draftNotes").value = draft?.notes || "";
    $("propCost").value = draft?.proposed?.cost || "";
    $("propRarity").value = draft?.proposed?.rarity || "";
    $("propType").value = draft?.proposed?.card_type || "";
    $("propTitle").value = draft?.proposed?.title_zhs || "";
    $("propDesc").value = draft?.proposed?.description || "";

    updateSaveIndicator(draft ? "已保存草稿" : "未修改", draft ? "saved" : "");

    // Per-card submission history
    renderCardMiniHistory(className);
  }

  function setActiveArtSlot(slot) {
    state.activeArtSlot = slot === "set1" ? "set1" : "set2";
    const card = state.selectedClass ? getCard(state.selectedClass) : null;
    if (card) renderArtSlots(card, state.drafts[card.class_name] || null);
  }

  function renderArtSlots(card, draft) {
    $("artSlotSet1").classList.toggle("active-slot", state.activeArtSlot === "set1");
    $("artSlotSet2").classList.toggle("active-slot", state.activeArtSlot === "set2");
    $("pasteTargetHint").innerHTML =
      `💡 当前 <code>Ctrl+V</code> 粘贴目标：<strong>${state.activeArtSlot === "set1" ? "第一套（默认卡绘）" : "第二套（梗图卡绘）"}</strong>（点击左侧或右侧卡框可切换目标）`;

    // --- Set 1 ---
    const img1 = $("imgSet1");
    const tag1 = $("artSet1StatusTag");
    const cap1 = $("capSet1");
    const btnClear1 = $("btnClearStagedArt1");
    const btnRemove1 = $("btnMarkRemoveSet1");
    const act1 = draft?.art_set1_action || "keep";
    tag1.className = "art-status-tag";

    if (act1 === "set") {
      img1.src = artUrl("staged1", card.class_name);
      tag1.textContent = "已暂存新图（待提交）";
      tag1.classList.add("staged");
      cap1.textContent = `暂存第一套：${draft.art_set1_filename || card.snake_name + ".png"}`;
      btnClear1.classList.remove("hidden");
      btnRemove1.classList.add("hidden");
    } else if (act1 === "remove") {
      img1.src = artUrl("set1", card.class_name);
      tag1.textContent = "待恢复占位图";
      tag1.classList.add("remove");
      cap1.textContent = "提交执行后将移除第一套专属卡绘";
      btnClear1.classList.remove("hidden");
      btnRemove1.classList.add("hidden");
    } else if (!card.art.set1_is_placeholder) {
      img1.src = artUrl("set1", card.class_name);
      tag1.textContent = "已生效";
      tag1.classList.add("active");
      cap1.textContent = card.art.set1_ctex.replace(/^mods\/Viridis(?:\.(?:Main|B))?\//, "");
      btnClear1.classList.add("hidden");
      btnRemove1.classList.remove("hidden");
    } else {
      img1.src = artUrl("set1", card.class_name);
      tag1.textContent = "占位图";
      cap1.textContent = "当前为占位图，上传后可直接作为第一套正式卡绘";
      btnClear1.classList.add("hidden");
      btnRemove1.classList.add("hidden");
    }

    // --- Set 2 ---
    const img2 = $("imgSet2");
    const placeholder = $("artDropPlaceholder");
    const tag2 = $("artSet2StatusTag");
    const cap2 = $("capSet2");
    const btnClear2 = $("btnClearStagedArt");
    const btnRemove2 = $("btnMarkRemoveSet2");
    const act2 = draft?.art_action || "keep";
    tag2.className = "art-status-tag";

    if (act2 === "set") {
      img2.src = artUrl("staged2", card.class_name);
      img2.classList.remove("hidden");
      placeholder.classList.add("hidden");
      tag2.textContent = "已暂存新图（待提交）";
      tag2.classList.add("staged");
      cap2.textContent = `暂存第二套：${draft.art_filename || card.snake_name + ".png"}`;
      btnClear2.classList.remove("hidden");
      btnRemove2.classList.add("hidden");
    } else if (act2 === "remove") {
      img2.classList.add("hidden");
      placeholder.classList.remove("hidden");
      tag2.textContent = "待移除第二套";
      tag2.classList.add("remove");
      cap2.textContent = "提交执行后将移除第二套卡绘，回退至第一套";
      btnClear2.classList.remove("hidden");
      btnRemove2.classList.add("hidden");
    } else if (card.art.has_set2) {
      img2.src = artUrl("set2", card.class_name);
      img2.classList.remove("hidden");
      placeholder.classList.add("hidden");
      tag2.textContent = "已生效";
      tag2.classList.add("active");
      cap2.textContent = (card.art.set2_ctex || card.art.set2_source_png || "").replace(/^mods\/Viridis(?:\.(?:Main|B))?\//, "");
      btnClear2.classList.add("hidden");
      btnRemove2.classList.remove("hidden");
    } else {
      img2.classList.add("hidden");
      placeholder.classList.remove("hidden");
      tag2.textContent = "未配置（回退第一套）";
      cap2.textContent = "上传后作为第二套卡绘，在游戏模组配置中可切换";
      btnClear2.classList.add("hidden");
      btnRemove2.classList.add("hidden");
    }

    // --- Crop controls for active staged slot ---
    const cropBox = $("cropControls");
    const cropSlot =
      state.activeArtSlot === "set1" && act1 === "set"
        ? "set1"
        : state.activeArtSlot === "set2" && act2 === "set"
        ? "set2"
        : act1 === "set"
        ? "set1"
        : act2 === "set"
        ? "set2"
        : null;

    if (cropSlot) {
      cropBox.classList.remove("hidden");
      cropBox.dataset.targetSet = cropSlot;
      $("cropTargetLabel").textContent =
        cropSlot === "set1" ? "裁切微调：第一套（默认卡绘）" : "裁切微调：第二套（梗图卡绘）";
      const crop = (cropSlot === "set1" ? draft?.art_set1_crop : draft?.art_crop) || {};
      $("cropFitMode").value = crop.fit_mode || "cover";
      $("cropZoom").value = String(crop.zoom ?? 1);
      $("cropFocusX").value = String(crop.focus_x ?? 0.5);
      $("cropFocusY").value = String(crop.focus_y ?? 0.5);
      syncCropLabels();
    } else {
      cropBox.classList.add("hidden");
    }
  }

  function syncCropLabels() {
    const mode = $("cropFitMode").value;
    $("zoomVal").textContent = `${Number($("cropZoom").value).toFixed(2)}×`;
    $("focusXVal").textContent = `${Math.round(Number($("cropFocusX").value) * 100)}%`;
    $("focusYVal").textContent = `${Math.round(Number($("cropFocusY").value) * 100)}%`;
    $("cropFocusRow").classList.toggle("hidden", mode !== "cover");
  }

  function updateSaveIndicator(text, cls) {
    const el = $("draftSaveStatus");
    el.textContent = text;
    el.className = `save-indicator ${cls || ""}`;
  }

  function sfxUrl(kind, className) {
    const v = state.sfxVersions[className] || state.bootVersion;
    return `/api/sfx/${kind}/${encodeURIComponent(className)}?m=${encodeURIComponent(state.mode)}&v=${v}`;
  }

  function renderSfxSlot(card, draft) {
    const tag = $("sfxStatusTag");
    const meta = $("sfxMetaText");
    const audio = $("sfxAudio");
    const btnClear = $("btnClearStagedSfx");
    const btnRemove = $("btnMarkRemoveSfx");
    const volRow = $("sfxVolumeRow");
    const volInput = $("sfxVolumeDb");
    const volVal = $("sfxVolVal");

    const act = draft?.sfx_action || "keep";
    tag.className = "art-status-tag";
    audio.pause();

    if (act === "set") {
      tag.textContent = "已暂存新音效（待提交）";
      tag.classList.add("staged");
      meta.textContent = `暂存音效：${draft.sfx_filename || card.snake_name + (draft.sfx_ext || "")}`;
      audio.src = sfxUrl("staged", card.class_name);
      audio.classList.remove("hidden");
      btnClear.classList.remove("hidden");
      btnRemove.classList.add("hidden");
      volRow.classList.remove("hidden");
      const db = Number(draft.sfx_volume_db ?? 0);
      volInput.value = String(db);
      volVal.textContent = `${db >= 0 ? "+" : ""}${db.toFixed(1)} dB`;
      audio.volume = Math.min(1, Math.max(0.05, Math.pow(10, db / 20)));
    } else if (act === "remove") {
      tag.textContent = "待移除音效";
      tag.classList.add("remove");
      meta.textContent = "提交执行后将移除该卡的自定义打出音效";
      audio.removeAttribute("src");
      audio.classList.add("hidden");
      btnClear.classList.remove("hidden");
      btnRemove.classList.add("hidden");
      volRow.classList.add("hidden");
    } else if (card.sfx?.has_sfx) {
      tag.textContent = `已生效 (${card.sfx.ext})`;
      tag.classList.add("active");
      const kb = Math.max(1, Math.round((card.sfx.size_bytes || 0) / 1024));
      const db = Number(card.sfx.volume_db ?? 0);
      meta.textContent = `${(card.sfx.asset_path || "").replace(/^mods\/Viridis(?:\.(?:Main|B))?\//, "")} · ${kb} KB · ${db >= 0 ? "+" : ""}${db.toFixed(1)} dB`;
      audio.src = sfxUrl("active", card.class_name);
      audio.classList.remove("hidden");
      btnClear.classList.add("hidden");
      btnRemove.classList.remove("hidden");
      volRow.classList.add("hidden");
      audio.volume = Math.min(1, Math.max(0.05, Math.pow(10, db / 20)));
    } else {
      tag.textContent = "未配置";
      meta.textContent = "未配置自定义打出音效（支持 .ogg / .mp3 / .wav，最大 10MB）";
      audio.removeAttribute("src");
      audio.classList.add("hidden");
      btnClear.classList.add("hidden");
      btnRemove.classList.add("hidden");
      volRow.classList.add("hidden");
    }
  }

  async function uploadCardSfxFile(file) {
    const cls = state.selectedClass;
    if (!cls || !file) return;
    const ext = (file.name || "").split(".").pop()?.toLowerCase();
    if (!["ogg", "mp3", "wav"].includes(ext) && !file.type.startsWith("audio/")) {
      toast("请选择 .ogg / .mp3 / .wav 音频文件");
      return;
    }
    const dataUrl = await new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(reader.result);
      reader.onerror = () => reject(new Error("读取音频文件失败"));
      reader.readAsDataURL(file);
    });
    const btnPick = $("btnPickSfx");
    const prevLabel = btnPick.textContent;
    btnPick.disabled = true;
    btnPick.textContent = "上传中...";
    try {
      const res = await api(`/api/drafts/${encodeURIComponent(cls)}/sfx`, {
        method: "POST",
        body: JSON.stringify({
          data_url: dataUrl,
          filename: file.name || "play_sfx.ogg",
          volume_db: Number($("sfxVolumeDb").value || 0),
        }),
      });
      state.drafts[cls] = res.draft;
      bumpCardSfx(cls);
      updateHeaderStats();
      syncCardTileOrFilter(cls);
      if (state.selectedClass === cls) {
        renderSfxSlot(getCard(cls), res.draft);
        document.querySelectorAll("#tagPicker .tag-chip").forEach((chip) => {
          chip.classList.toggle("active", (res.draft.tags || []).includes(chip.dataset.tag));
        });
        updateSaveIndicator("已暂存打出音效", "saved");
      }
      toast(`已上传打出音效（${res.ext}，${Math.max(1, Math.round(res.size_bytes / 1024))} KB）`);
    } catch (err) {
      toast(`上传音效失败：${err.message}`);
    } finally {
      btnPick.disabled = false;
      btnPick.textContent = prevLabel;
    }
  }

  async function clearOrMarkSfx(mode) {
    const cls = state.selectedClass;
    if (!cls) return;
    try {
      const res = await api(`/api/drafts/${encodeURIComponent(cls)}/sfx?mode=${mode}`, { method: "DELETE" });
      if (res.draft) state.drafts[cls] = res.draft;
      else delete state.drafts[cls];
      bumpCardSfx(cls);
      updateHeaderStats();
      syncCardTileOrFilter(cls);
      if (state.selectedClass === cls) {
        renderSfxSlot(getCard(cls), res.draft || null);
      }
      toast(mode === "remove_existing" ? "已标记为待移除打出音效" : "已撤销暂存音效");
    } catch (err) {
      toast(`操作失败：${err.message}`);
    }
  }

  function renderAnnotationSlot(card, draft) {
    const input = $("cardAnnotationInput");
    const liveAnn = (card.annotation || "").trim();
    const hasDraftAnn = draft && draft.annotation !== null && draft.annotation !== undefined;
    const effAnn = hasDraftAnn ? String(draft.annotation).trim() : liveAnn;
    input.value = effAnn;
    updateAnnotationUiState(card, effAnn, false);
  }

  function updateAnnotationUiState(card, val, markDirty = true) {
    const tag = $("annotationStatusTag");
    const box = $("annotationPreviewBox");
    const preview = $("annotationPreviewText");
    const liveAnn = (card?.annotation || "").trim();
    const curVal = String(val ?? $("cardAnnotationInput").value).trim();

    tag.className = "art-status-tag";
    if (curVal) {
      preview.textContent = curVal;
      box.classList.remove("hidden");
    } else {
      preview.textContent = "";
      box.classList.add("hidden");
    }

    if (curVal !== liveAnn) {
      tag.textContent = curVal ? "待提交修改" : "待清空注释";
      tag.classList.add(curVal ? "staged" : "remove");
    } else if (liveAnn) {
      tag.textContent = "已生效";
      tag.classList.add("active");
    } else {
      tag.textContent = "未配置";
    }

    if (markDirty) {
      state.dirty = true;
      updateSaveIndicator("有未保存修改", "dirty");
    }
  }

  async function applyAnnotationNow() {
    const cls = state.selectedClass;
    if (!cls) return;
    const text = $("cardAnnotationInput").value.trim();
    try {
      const res = await api(`/api/cards/${encodeURIComponent(cls)}/annotation-now`, {
        method: "POST",
        body: JSON.stringify({ annotation: text }),
      });
      if (res.draft) state.drafts[cls] = res.draft;
      else delete state.drafts[cls];
      await loadState(true, false);
      if (state.selectedClass === cls) {
        const card = getCard(cls);
        if (card) renderAnnotationSlot(card, state.drafts[cls] || null);
      }
      toast(text ? "已立即写入自由注释到当前版本" : "已清空该卡自由注释");
    } catch (err) {
      toast(`写入注释失败：${err.message}`);
    }
  }

  function renderPoolControl(card, draft = null, override = null) {
    const refs = card.referenced_by || [];
    $("inspRefSummary").textContent = refs.length
      ? `被引用：${refs.slice(0, 3).join(", ")}${refs.length > 3 ? ` 等 ${refs.length} 处` : ""}`
      : "无其他牌引用（移除后等效停用）";

    const btn1 = $("btnPool1Toggle");
    const btn2 = $("btnPool2Toggle");
    const usesPoolFile = !!card.has_card_pools_file;

    if (usesPoolFile) {
      // B版（修改支）：通过 card_pools.json pool2 控制可获得卡池
      btn1.classList.add("hidden");
      btn2.classList.remove("hidden");
      btn1.dataset.targetVal = "";

      const pool2Target =
        override && "pool2_target" in override ? override.pool2_target : (draft?.pool2_target ?? null);
      const cur2 = !!card.in_pool2;
      const eff2 = pool2Target === null || pool2Target === undefined ? cur2 : !!pool2Target;
      btn2.dataset.targetVal = pool2Target === null || pool2Target === undefined ? "" : String(!!pool2Target);
      btn2.classList.toggle("active", eff2);
      btn2.classList.toggle("pool-btn-warn", pool2Target === false);
      btn2.textContent =
        pool2Target === true
          ? "🌱 可获得卡池：拟加入"
          : pool2Target === false
          ? "📦 可获得卡池：拟移出"
          : cur2
          ? "✅ 可获得卡池：已启用"
          : "⬜ 可获得卡池：未启用（衍生/停用）";

      $("poolTargetHint").textContent =
        pool2Target === true
          ? "当前未在可获得卡池 → 拟加入（写入 assets/data/card_pools.json）。"
          : pool2Target === false
          ? "当前在可获得卡池 → 拟移出（从 assets/data/card_pools.json 移除）。"
          : `当前归属：${cur2 ? "可获得卡池" : "衍生 / 未启用"}（点击按钮可切换）。`;
    } else {
      // A版（主版本）：通过 [RegisterCard(typeof(ViridisCardPool / TokenCardPool))] 控制
      btn1.classList.remove("hidden");
      btn2.classList.add("hidden");
      btn2.dataset.targetVal = "";

      const poolTarget =
        override && "pool_target" in override ? override.pool_target : (draft?.pool_target || "");
      const curPool = card.pool || "ViridisCardPool";
      const effPool = poolTarget || curPool;
      const effObtainable = effPool === "ViridisCardPool";
      btn1.dataset.targetVal = poolTarget || "";
      btn1.classList.toggle("active", effObtainable);
      btn1.classList.toggle("pool-btn-warn", poolTarget === "TokenCardPool");
      btn1.textContent =
        poolTarget === "ViridisCardPool"
          ? "🌿 角色卡池：拟启用 (ViridisCardPool)"
          : poolTarget === "TokenCardPool"
          ? "📦 衍生池：拟停用 (TokenCardPool)"
          : effObtainable
          ? "✅ A版角色卡池：已启用 (ViridisCardPool)"
          : "⬜ 衍生 / 未启用 (TokenCardPool)";

      $("poolTargetHint").textContent = poolTarget
        ? `当前（${curPool}）→ 拟切换至：${poolTarget}。`
        : `当前归属：${curPool}（点击按钮可在角色卡池与 Token 池间切换）。`;
    }
  }

  function collectDraftForm() {
    const card = state.selectedClass ? getCard(state.selectedClass) : null;
    const tags = Array.from(document.querySelectorAll("#tagPicker .tag-chip.active")).map((b) => b.dataset.tag);
    const usesPoolFile = !!card?.has_card_pools_file;
    const poolTarget = !usesPoolFile ? ($("btnPool1Toggle").dataset.targetVal || "") : "";
    const t2Raw = $("btnPool2Toggle").dataset.targetVal;
    const pool2Target = usesPoolFile ? (t2Raw === "true" ? true : t2Raw === "false" ? false : null) : null;

    const liveAnn = (card?.annotation || "").trim();
    const annInput = $("cardAnnotationInput").value.trim();
    const annotation = annInput !== liveAnn ? annInput : null;

    return {
      notes: $("draftNotes").value,
      tags,
      pool_target: poolTarget,
      pool1_target: null,
      pool2_target: pool2Target,
      annotation,
      sfx_volume_db: Number($("sfxVolumeDb").value || 0),
      proposed: {
        cost: $("propCost").value.trim(),
        rarity: $("propRarity").value.trim(),
        card_type: $("propType").value.trim(),
        title_zhs: $("propTitle").value.trim(),
        description: $("propDesc").value.trim(),
      },
    };
  }

  async function saveCurrentDraft(silent = false, targetCls = null) {
    const cls = targetCls || state.selectedClass;
    if (!cls) return;
    const payload = collectDraftForm();
    try {
      const res = await api(`/api/drafts/${encodeURIComponent(cls)}`, {
        method: "PUT",
        body: JSON.stringify(payload),
      });
      if (res.draft) state.drafts[cls] = res.draft;
      else delete state.drafts[cls];
      if (state.selectedClass === cls) {
        state.dirty = false;
        updateSaveIndicator(res.draft ? "已保存草稿" : "未修改", res.draft ? "saved" : "");
      }
      updateHeaderStats();
      syncCardTileOrFilter(cls);
      if (!silent) toast("草稿已保存");
    } catch (err) {
      toast(`保存失败：${err.message}`);
    }
  }

  async function deleteCurrentDraft() {
    const cls = state.selectedClass;
    if (!cls) return;
    try {
      await api(`/api/drafts/${encodeURIComponent(cls)}`, { method: "DELETE" });
      delete state.drafts[cls];
      state.dirty = false;
      bumpCardArt(cls);
      bumpCardSfx(cls);
      updateHeaderStats();
      syncCardTileOrFilter(cls);
      if (state.selectedClass === cls) renderInspector(cls);
      toast("已清除本卡草稿");
    } catch (err) {
      toast(`清除失败：${err.message}`);
    }
  }

  async function uploadCardImageFile(file, targetSet) {
    const cls = state.selectedClass;
    if (!cls || !file) return;
    if (!file.type.startsWith("image/")) {
      toast("请选择图片文件（PNG / JPG / WebP）");
      return;
    }

    const slot = targetSet === "set1" ? "set1" : "set2";
    state.activeArtSlot = slot;

    const dataUrl = await new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(reader.result);
      reader.onerror = () => reject(new Error("读取文件失败"));
      reader.readAsDataURL(file);
    });

    try {
      const res = await api(`/api/drafts/${encodeURIComponent(cls)}/art`, {
        method: "POST",
        body: JSON.stringify({
          target_set: slot,
          data_url: dataUrl,
          filename: file.name || "pasted.png",
          fit_mode: "cover",
          focus_x: 0.5,
          focus_y: 0.5,
          zoom: 1.0,
        }),
      });
      state.drafts[cls] = res.draft;
      bumpCardArt(cls);
      updateHeaderStats();
      syncCardTileOrFilter(cls);
      if (state.selectedClass === cls) {
        renderArtSlots(getCard(cls), res.draft);
        document.querySelectorAll("#tagPicker .tag-chip").forEach((chip) => {
          chip.classList.toggle("active", (res.draft.tags || []).includes(chip.dataset.tag));
        });
        const label = slot === "set1" ? "第一套卡绘" : "第二套卡绘";
        updateSaveIndicator(`已暂存${label}`, "saved");
      }
      const label = slot === "set1" ? "第一套卡绘" : "第二套卡绘";
      toast(`已上传并预览${label}（${res.width}×${res.height}）`);
    } catch (err) {
      toast(`上传失败：${err.message}`);
    }
  }

  let recropTimer = null;
  function scheduleRecrop() {
    syncCropLabels();
    clearTimeout(recropTimer);
    recropTimer = setTimeout(async () => {
      const cls = state.selectedClass;
      if (!cls) return;
      const targetSet = $("cropControls").dataset.targetSet || state.activeArtSlot || "set2";
      try {
        const res = await api(`/api/drafts/${encodeURIComponent(cls)}/art/recrop`, {
          method: "POST",
          body: JSON.stringify({
            target_set: targetSet,
            fit_mode: $("cropFitMode").value,
            zoom: Number($("cropZoom").value),
            focus_x: Number($("cropFocusX").value),
            focus_y: Number($("cropFocusY").value),
          }),
        });
        if (res.draft) state.drafts[cls] = res.draft;
        bumpCardArt(cls);
        if (state.selectedClass === cls) {
          if (targetSet === "set1") {
            $("imgSet1").src = artUrl("staged1", cls);
          } else {
            $("imgSet2").src = artUrl("staged2", cls);
          }
        }
        syncCardTileOrFilter(cls);
      } catch (err) {
        toast(`裁切预览失败：${err.message}`);
      }
    }, 140);
  }

  async function clearOrMarkArt(targetSet, mode) {
    const cls = state.selectedClass;
    if (!cls) return;
    const slot = targetSet === "set1" ? "set1" : "set2";
    try {
      const res = await api(`/api/drafts/${encodeURIComponent(cls)}/art?target_set=${slot}&mode=${mode}`, {
        method: "DELETE",
      });
      if (res.draft) state.drafts[cls] = res.draft;
      else delete state.drafts[cls];
      bumpCardArt(cls);
      updateHeaderStats();
      syncCardTileOrFilter(cls);
      if (state.selectedClass === cls) {
        renderArtSlots(getCard(cls), res.draft || null);
      }
      const label = slot === "set1" ? "第一套卡绘" : "第二套卡绘";
      toast(mode === "remove_existing" ? `已标记为待移除${label}` : `已撤销${label}暂存`);
    } catch (err) {
      toast(`操作失败：${err.message}`);
    }
  }

  function renderCardMiniHistory(className) {
    const panel = $("cardHistoryPanel");
    const list = $("cardHistoryList");
    const rows = state.cardHistory[className] || [];
    if (!rows.length) {
      panel.classList.add("hidden");
      return;
    }
    panel.classList.remove("hidden");
    list.innerHTML = rows
      .map((r) => `
        <div class="history-item-card" style="margin-bottom:0;cursor:pointer;" data-bid="${escapeHtml(r.batch_id)}">
          <div style="display:flex;justify-content:space-between;align-items:center;gap:6px;">
            <strong>${escapeHtml(r.title || r.batch_id)}${modeBadgeHtml(r.mode, r.mode_label)}</strong>
            <span class="status-badge status-${escapeHtml(r.status)}">${STATUS_LABEL[r.status] || r.status}</span>
          </div>
          <div style="font-size:11px;color:var(--text-muted);margin-top:2px;">
            <code>${escapeHtml(r.batch_id)}</code>${r.applied_by ? ` · 执行者：${escapeHtml(r.applied_by)}` : ""}
          </div>
          ${r.notes ? `<div style="margin-top:4px;color:#cbd7ce;">${escapeHtml(r.notes.slice(0, 120))}</div>` : ""}
          ${r.agent_note ? `<div style="margin-top:4px;color:var(--green);">🤖 ${escapeHtml(r.agent_note)}</div>` : ""}
        </div>
      `)
      .join("");
    list.querySelectorAll("[data-bid]").forEach((el) => {
      el.addEventListener("click", () => {
        openHistoryModal();
        openBatchDetail(el.dataset.bid);
      });
    });
  }

  // Modal helpers
  function openModal(id) { $(id).classList.remove("hidden"); }
  function closeModal(id) { $(id).classList.add("hidden"); }

  // New Card Modal (create / edit / optional art)
  function openNewCardModal(tempId = null) {
    state.editingNewCardId = tempId;
    const nc = tempId ? state.newCards[tempId] : null;
    $("newCardModalTitle").textContent = nc
      ? `✨ 编辑拟新增卡牌 (${state.modeLabel})：${nc.title_zhs}`
      : `✨ 添加新卡（${state.modeLabel} · 结构化描述）`;
    $("ncTitleZhs").value = nc?.title_zhs || "";
    $("ncTitleEng").value = nc?.title_eng || "";
    $("ncClassName").value = nc?.class_name_hint || "";
    $("ncCost").value = nc?.cost || "1";
    $("ncPool").value = nc?.pool || "ViridisCardPool";
    $("ncRarity").value = nc?.rarity || "Common";
    $("ncType").value = nc?.card_type || "Skill";
    $("ncTarget").value = nc?.target || "Self";
    $("ncDesc").value = nc?.description || "";
    $("ncAnnotation").value = nc?.annotation || "";
    $("ncNotes").value = nc?.mechanics_notes || "";

    const kws = new Set(nc?.keywords || []);
    document.querySelectorAll("#ncKeywordPicker .tag-chip").forEach((ch) => {
      ch.classList.toggle("active", kws.has(ch.dataset.kw));
    });

    $("btnDeleteNewCard").classList.toggle("hidden", !nc);
    $("ncArtSection").classList.toggle("hidden", !nc);
    if (nc) renderNewCardArtPreviews(nc);
    openModal("newCardModal");
  }

  function renderNewCardArtPreviews(nc) {
    const v = state.artVersions[nc.temp_id] || state.bootVersion;
    if (nc.has_art_set1) {
      $("ncImg1").src = `/api/art/new1/${encodeURIComponent(nc.temp_id)}?v=${v}`;
      $("ncImg1").classList.remove("hidden");
      $("ncPh1").classList.add("hidden");
      $("btnNcClear1").classList.remove("hidden");
    } else {
      $("ncImg1").classList.add("hidden");
      $("ncPh1").classList.remove("hidden");
      $("btnNcClear1").classList.add("hidden");
    }
    if (nc.has_art_set2) {
      $("ncImg2").src = `/api/art/new2/${encodeURIComponent(nc.temp_id)}?v=${v}`;
      $("ncImg2").classList.remove("hidden");
      $("ncPh2").classList.add("hidden");
      $("btnNcClear2").classList.remove("hidden");
    } else {
      $("ncImg2").classList.add("hidden");
      $("ncPh2").classList.remove("hidden");
      $("btnNcClear2").classList.add("hidden");
    }
  }

  async function saveNewCardDraft() {
    const title_zhs = $("ncTitleZhs").value.trim();
    if (!title_zhs) {
      toast("请填写中文卡名");
      return;
    }
    const keywords = Array.from(document.querySelectorAll("#ncKeywordPicker .tag-chip.active")).map((b) => b.dataset.kw);
    const pool = $("ncPool").value || "ViridisCardPool";
    const payload = {
      title_zhs,
      title_eng: $("ncTitleEng").value.trim(),
      class_name_hint: $("ncClassName").value.trim(),
      cost: $("ncCost").value.trim() || "1",
      pool,
      rarity: $("ncRarity").value,
      card_type: $("ncType").value,
      target: $("ncTarget").value,
      keywords,
      description: $("ncDesc").value.trim(),
      annotation: $("ncAnnotation").value.trim(),
      mechanics_notes: $("ncNotes").value.trim(),
    };
    try {
      const isEdit = !!state.editingNewCardId;
      const url = isEdit
        ? `/api/new-cards/${encodeURIComponent(state.editingNewCardId)}`
        : "/api/new-cards";
      const res = await api(url, {
        method: isEdit ? "PUT" : "POST",
        body: JSON.stringify(payload),
      });
      const saved = res.new_card;
      state.newCards[saved.temp_id] = saved;
      state.editingNewCardId = saved.temp_id;
      updateHeaderStats();
      applyFilters();
      if (!isEdit) {
        $("ncArtSection").classList.remove("hidden");
        $("btnDeleteNewCard").classList.remove("hidden");
        $("newCardModalTitle").textContent = `✨ 编辑拟新增卡牌：${saved.title_zhs}`;
        renderNewCardArtPreviews(saved);
        toast("已保存新卡草稿（可继续上传卡绘，或关闭后阶段性提交）");
      } else {
        closeModal("newCardModal");
        toast("已更新新卡草稿");
      }
    } catch (err) {
      toast(`保存新卡失败：${err.message}`);
    }
  }

  async function deleteNewCardDraft() {
    const tid = state.editingNewCardId;
    if (!tid) return;
    try {
      await api(`/api/new-cards/${encodeURIComponent(tid)}`, { method: "DELETE" });
      delete state.newCards[tid];
      state.editingNewCardId = null;
      closeModal("newCardModal");
      updateHeaderStats();
      applyFilters();
      toast("已删除该新卡草稿");
    } catch (err) {
      toast(`删除失败：${err.message}`);
    }
  }

  async function uploadNewCardArt(file, targetSet) {
    const tid = state.editingNewCardId;
    if (!tid || !file) return;
    const dataUrl = await new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(reader.result);
      reader.onerror = () => reject(new Error("读取图片失败"));
      reader.readAsDataURL(file);
    });
    try {
      const res = await api(`/api/new-cards/${encodeURIComponent(tid)}/art`, {
        method: "POST",
        body: JSON.stringify({ target_set: targetSet, data_url: dataUrl }),
      });
      state.newCards[tid] = res.new_card;
      bumpCardArt(tid);
      renderNewCardArtPreviews(res.new_card);
      applyFilters();
      toast(`已为新卡上传${targetSet === "set1" ? "第一套" : "第二套"}卡绘`);
    } catch (err) {
      toast(`上传失败：${err.message}`);
    }
  }

  async function clearNewCardArt(targetSet) {
    const tid = state.editingNewCardId;
    if (!tid) return;
    try {
      const res = await api(`/api/new-cards/${encodeURIComponent(tid)}/art?target_set=${targetSet}`, { method: "DELETE" });
      if (res.new_card) {
        state.newCards[tid] = res.new_card;
        renderNewCardArtPreviews(res.new_card);
        applyFilters();
      }
      toast("已清除新卡暂存图");
    } catch (err) {
      toast(`清除失败：${err.message}`);
    }
  }

  async function openSubmitModal() {
    if (state.dirty) await saveCurrentDraft(true);
    const entries = Object.values(state.drafts);
    const newEntries = Object.values(state.newCards);
    if (!entries.length && !newEntries.length) {
      toast("暂无已保存草稿或拟新增卡牌");
      return;
    }

    $("submitFormBody").classList.remove("hidden");
    $("submitResultBody").classList.add("hidden");
    $("submitModalFoot").classList.remove("hidden");
    $("btnConfirmSubmit").disabled = false;
    $("btnConfirmSubmit").textContent = "确认提交批次";
    const modeBadge = $("submitModeBadge");
    if (modeBadge) {
      modeBadge.textContent = state.modeLabel;
      modeBadge.className = `mode-pill mode-pill-${state.mode}`;
    }
    $("batchTitle").value = "";
    $("batchAuthor").value = localStorage.getItem("viridis_studio_author") || state.defaultAuthor || "";
    $("batchGlobalNotes").value = "";

    const list = $("submitChecklist");
    const draftHtml = entries
      .map((d) => {
        const parts = [];
        if (d.pool1_target === true) parts.push("🌿 加入牌池1");
        if (d.pool1_target === false) parts.push("📦 移出牌池1");
        if (d.pool2_target === true) parts.push("🌱 加入B版可获得池");
        if (d.pool2_target === false) parts.push("📦 移出B版可获得池");
        if (d.pool_target === "TokenCardPool") parts.push("📦 移入 Token 池（停用）");
        if (d.pool_target === "ViridisCardPool") parts.push("🌿 移入角色卡池");
        if (d.annotation !== null && d.annotation !== undefined) {
          parts.push(String(d.annotation).trim() ? "💬 自由注释" : "💬 清空注释");
        }
        if (d.art_set1_action === "set") parts.push("🖼️ 新第一套卡绘");
        if (d.art_set1_action === "remove") parts.push("🗑️ 恢复第一套占位");
        if (d.art_action === "set") parts.push("🖼️ 新第二套卡绘");
        if (d.art_action === "remove") parts.push("🗑️ 移除第二套卡绘");
        if (d.sfx_action === "set") parts.push(`🔊 新打出音效 (${d.sfx_ext || ""})`);
        if (d.sfx_action === "remove") parts.push("🔇 移除打出音效");
        if (d.tags?.length) parts.push(`标签: ${d.tags.join("/")}`);
        if (d.notes?.trim()) parts.push(d.notes.trim().slice(0, 80));
        return `
          <label class="check-item">
            <input type="checkbox" data-kind="draft" value="${escapeHtml(d.class_name)}" checked />
            <div>
              <div class="check-item-title">${escapeHtml(d.title_zhs)} <code>${escapeHtml(d.class_name)}</code></div>
              <div class="check-item-meta">${escapeHtml(parts.join(" · ") || "结构化字段修改")}</div>
            </div>
          </label>
        `;
      })
      .join("");

    const newHtml = newEntries
      .map((nc) => {
        const parts = [
          `${nc.cost || "1"}费`,
          RARITY_LABEL[nc.rarity] || nc.rarity,
          TYPE_LABEL[nc.card_type] || nc.card_type,
          nc.pool === "TokenCardPool" ? "Token池" : "角色池",
        ];
        if (nc.annotation) parts.push("💬 含自由注释");
        if (nc.has_art_set1) parts.push("🖼️ 附第一套图");
        if (nc.has_art_set2) parts.push("🖼️ 附第二套图");
        if (nc.description) parts.push(nc.description.slice(0, 60));
        return `
          <label class="check-item" style="border-color:rgba(142,176,86,0.45);">
            <input type="checkbox" data-kind="new_card" value="${escapeHtml(nc.temp_id)}" checked />
            <div>
              <div class="check-item-title">✨ [新增] ${escapeHtml(nc.title_zhs)}${nc.class_name_hint ? ` <code>${escapeHtml(nc.class_name_hint)}</code>` : ""}</div>
              <div class="check-item-meta">${escapeHtml(parts.join(" · "))}</div>
            </div>
          </label>
        `;
      })
      .join("");

    list.innerHTML = newHtml + draftHtml;
    openModal("submitModal");
  }

  async function confirmSubmitBatch() {
    if (state.submitting) return;
    const selectedClasses = Array.from(
      document.querySelectorAll('#submitChecklist input[data-kind="draft"]:checked')
    ).map((cb) => cb.value);
    const selectedNewIds = Array.from(
      document.querySelectorAll('#submitChecklist input[data-kind="new_card"]:checked')
    ).map((cb) => cb.value);
    if (!selectedClasses.length && !selectedNewIds.length) {
      toast("请至少勾选一项修改或新增卡牌");
      return;
    }
    const author = $("batchAuthor").value.trim();
    if (author) localStorage.setItem("viridis_studio_author", author);

    const btn = $("btnConfirmSubmit");
    state.submitting = true;
    btn.disabled = true;
    btn.textContent = "提交中...";
    try {
      const res = await api("/api/submissions", {
        method: "POST",
        body: JSON.stringify({
          title: $("batchTitle").value.trim(),
          author,
          global_notes: $("batchGlobalNotes").value.trim(),
          class_names: selectedClasses,
          new_card_ids: selectedNewIds,
        }),
      });
      state.lastSubmittedBatchId = res.batch.batch_id;
      $("resBatchId").textContent = res.batch.batch_id;
      $("resAgentPrompt").value = res.agent_prompt;
      $("submitFormBody").classList.add("hidden");
      $("submitModalFoot").classList.add("hidden");
      $("submitResultBody").classList.remove("hidden");

      const hasArt = (res.batch.items || []).some(
        (it) =>
          it.art_action === "set" ||
          it.art_action === "remove" ||
          it.art_set1_action === "set" ||
          it.art_set1_action === "remove" ||
          it.sfx_action === "set" ||
          it.sfx_action === "remove" ||
          it.annotation !== null && it.annotation !== undefined ||
          it.pool2_target !== null && it.pool2_target !== undefined
      );
      $("btnApplyArtNow").classList.toggle("hidden", !hasArt);

      for (const cls of selectedClasses) {
        bumpCardArt(cls);
        bumpCardSfx(cls);
      }
      await loadState(true, false);
      toast(`已提交批次 ${res.batch.batch_id}`);
    } catch (err) {
      toast(`提交失败：${err.message}`);
    } finally {
      state.submitting = false;
      btn.disabled = false;
      btn.textContent = "确认提交批次";
    }
  }

  async function applyBatchArtNow(batchId) {
    if (!batchId) return;
    try {
      const res = await api(`/api/submissions/${encodeURIComponent(batchId)}/apply-art-now`, { method: "POST" });
      await loadState(true, true);
      toast(`已接入 ${res.applied_count} 项卡绘/音效资源（记得重新打包 Viridis.pck）`);
      if (state.selectedBatchId === batchId) openBatchDetail(batchId);
    } catch (err) {
      toast(`接入失败：${err.message}`);
    }
  }

  function openHistoryModal() {
    renderHistorySidebar();
    openModal("historyModal");
    if (state.submissions.length) {
      openBatchDetail(state.submissions[0].batch_id);
    } else {
      $("historyBatchDetail").innerHTML = '<div class="empty-history">暂无阶段性提交记录</div>';
    }
  }

  function renderHistorySidebar() {
    const el = $("historyBatchList");
    if (!state.submissions.length) {
      el.innerHTML = '<div class="empty-history">暂无提交批次</div>';
      return;
    }
    el.innerHTML = state.submissions
      .map((b) => `
        <div class="batch-row${b.batch_id === state.selectedBatchId ? " active" : ""}" data-bid="${escapeHtml(b.batch_id)}">
          <div class="batch-row-top">
            <div class="batch-row-title">${escapeHtml(b.title || b.batch_id)}${modeBadgeHtml(b.mode, b.mode_label)}</div>
            <span class="status-badge status-${escapeHtml(b.status)}">${STATUS_LABEL[b.status] || b.status}</span>
          </div>
          <div class="batch-row-sub">
            <code>${escapeHtml(b.batch_id)}</code> · 改 ${b.item_count}${b.new_card_count ? ` / 新 ${b.new_card_count}` : ""} / 图 ${b.art_count}${b.author ? ` · ${escapeHtml(b.author)}` : ""}
            <div>${escapeHtml((b.created_at || "").replace("T", " ").slice(0, 19))}</div>
          </div>
        </div>
      `)
      .join("");
    el.querySelectorAll(".batch-row").forEach((row) => {
      row.addEventListener("click", () => openBatchDetail(row.dataset.bid));
    });
  }

  async function openBatchDetail(batchId) {
    state.selectedBatchId = batchId;
    document.querySelectorAll(".batch-row").forEach((r) => {
      r.classList.toggle("active", r.dataset.bid === batchId);
    });
    const detail = $("historyBatchDetail");
    detail.innerHTML = '<div class="empty-history">加载中...</div>';
    try {
      const data = await api(`/api/submissions/${encodeURIComponent(batchId)}`);
      const b = data.batch;
      const itemsHtml = (b.items || [])
        .map((it) => {
          const propEntries = Object.entries(it.proposed || {}).filter(([, v]) => String(v).trim());
          const propHtml = propEntries.length
            ? `<div style="margin-top:6px;font-size:12px;"><strong>建议字段：</strong>${propEntries
                .map(([k, v]) => `<code>${escapeHtml(k)}=${escapeHtml(v)}</code>`)
                .join(" ")}</div>`
            : "";
          const art1Html =
            it.art_set1_action === "set" && it.art_set1_file
              ? `<div style="margin-top:8px;display:flex;align-items:center;gap:10px;">
                   <img src="/api/art/batch/${encodeURIComponent(b.batch_id)}/${encodeURIComponent(it.snake_name + "_set1_preview.png")}"
                        onerror="this.src='/api/art/batch/${encodeURIComponent(b.batch_id)}/${encodeURIComponent(it.snake_name + "_set1.png")}'"
                        style="width:110px;border-radius:6px;border:1px solid var(--border);" />
                   <div style="font-size:12px;color:var(--text-muted);">
                     <div>第一套卡绘：<code>${escapeHtml(it.art_set1_file)}</code></div>
                     ${it.art_set1_applied ? `<div style="color:var(--green);">✅ 已写入 ${escapeHtml(it.art_set1_applied.ctex_path || "")}</div>` : ""}
                   </div>
                 </div>`
              : it.art_set1_action === "remove"
              ? '<div style="margin-top:6px;font-size:12px;color:var(--red);">🗑️ 请求移除第一套专属卡绘</div>'
              : "";
          const artHtml =
            it.art_action === "set" && it.art_file
              ? `<div style="margin-top:8px;display:flex;align-items:center;gap:10px;">
                   <img src="/api/art/batch/${encodeURIComponent(b.batch_id)}/${encodeURIComponent(it.snake_name + "_preview.png")}"
                        onerror="this.src='/api/art/batch/${encodeURIComponent(b.batch_id)}/${encodeURIComponent(it.snake_name + ".png")}'"
                        style="width:110px;border-radius:6px;border:1px solid var(--border);" />
                   <div style="font-size:12px;color:var(--text-muted);">
                     <div>第二套卡绘：<code>${escapeHtml(it.art_file)}</code></div>
                     ${it.art_applied ? `<div style="color:var(--green);">✅ 已写入 ${escapeHtml(it.art_applied.ctex_path || "")}</div>` : ""}
                   </div>
                 </div>`
              : it.art_action === "remove"
              ? '<div style="margin-top:6px;font-size:12px;color:var(--red);">🗑️ 请求移除第二套卡绘</div>'
              : "";
          const agentNote = it.agent_note
            ? `<div style="margin-top:6px;font-size:12px;color:var(--green);">🤖 执行回执：${escapeHtml(it.agent_note)}</div>`
            : "";
          const sfxHtml =
            it.sfx_action === "set" && it.sfx_file
              ? `<div style="margin-top:8px;">
                   <div style="font-size:12px;color:var(--text-muted);margin-bottom:4px;">
                     🔊 打出音效：<code>${escapeHtml(it.sfx_file)}</code>（${Number(it.sfx_volume_db || 0) >= 0 ? "+" : ""}${Number(it.sfx_volume_db || 0).toFixed(1)} dB）
                     ${it.sfx_applied ? `<span style="color:var(--green);">✅ 已写入 ${escapeHtml(it.sfx_applied.asset_path || "")}</span>` : ""}
                   </div>
                   <audio controls preload="metadata" style="width:100%;height:32px;"
                          src="/api/sfx/batch/${encodeURIComponent(b.batch_id)}/${encodeURIComponent(it.sfx_file.split("/").pop())}"></audio>
                 </div>`
              : it.sfx_action === "remove"
              ? '<div style="margin-top:6px;font-size:12px;color:var(--red);">🔇 请求移除自定义打出音效</div>'
              : "";
          const poolParts = [];
          if (it.pool1_target === true) poolParts.push("牌池1：加入");
          else if (it.pool1_target === false) poolParts.push("牌池1：移出");
          if (it.pool2_target === true) poolParts.push("牌池2：加入");
          else if (it.pool2_target === false) poolParts.push("牌池2：移出");
          const poolHtml = poolParts.length
            ? `<div style="margin-top:6px;font-size:12px;color:#ffbe80;">📦 双牌池调整：${escapeHtml(poolParts.join(" · "))}</div>`
            : it.pool_target
            ? `<div style="margin-top:6px;font-size:12px;color:#ffbe80;">📦 卡池切换：<code>${escapeHtml(it.current_pool || "")}</code> → <code>${escapeHtml(it.pool_target)}</code></div>`
            : "";
          const annHtml =
            it.annotation !== null && it.annotation !== undefined
              ? `<div style="margin-top:6px;font-size:12px;color:#b7dc7f;">💬 自由注释：${
                  String(it.annotation).trim() ? escapeHtml(it.annotation) : "（清空注释）"
                }</div>`
              : "";
          return `
            <div class="history-item-card">
              <div style="display:flex;justify-content:space-between;align-items:center;gap:8px;">
                <strong>${escapeHtml(it.title_zhs)} <code>${escapeHtml(it.class_name)}</code></strong>
                <span class="status-badge status-${escapeHtml(it.status || b.status)}">${STATUS_LABEL[it.status || b.status] || it.status}</span>
              </div>
              <div style="font-size:11.5px;color:var(--text-muted);margin-top:2px;">${escapeHtml(it.source_file)} · ${escapeHtml(it.current_summary || "")}</div>
              ${poolHtml}
              ${it.notes ? `<div style="margin-top:6px;white-space:pre-wrap;font-size:12.5px;">${escapeHtml(it.notes)}</div>` : ""}
              ${annHtml}
              ${propHtml}
              ${art1Html}
              ${artHtml}
              ${sfxHtml}
              ${agentNote}
            </div>
          `;
        })
        .join("");

      const newCardsHtml = (b.new_cards || [])
        .map((nc) => `
          <div class="history-item-card" style="border-color:rgba(142,176,86,0.45);">
            <div style="display:flex;justify-content:space-between;align-items:center;gap:8px;">
              <strong>✨ [新增] ${escapeHtml(nc.title_zhs)}${nc.title_eng ? ` (${escapeHtml(nc.title_eng)})` : ""}${nc.class_name_hint ? ` <code>${escapeHtml(nc.class_name_hint)}</code>` : ""}</strong>
              <span class="status-badge status-${escapeHtml(nc.status || b.status)}">${STATUS_LABEL[nc.status || b.status] || nc.status}</span>
            </div>
            <div style="font-size:11.5px;color:var(--text-muted);margin-top:2px;">
              ${escapeHtml(nc.cost || "1")}费 · ${escapeHtml(nc.rarity || "Common")} · ${escapeHtml(nc.card_type || "Skill")} · 目标 ${escapeHtml(nc.target || "Self")} · ${escapeHtml(nc.pool || "ViridisCardPool")}
            </div>
            ${nc.keywords?.length ? `<div style="margin-top:4px;font-size:11.5px;color:var(--gold);">关键词：${escapeHtml(nc.keywords.join("、"))}</div>` : ""}
            ${nc.description ? `<div style="margin-top:6px;white-space:pre-wrap;font-size:12.5px;">${escapeHtml(nc.description)}</div>` : ""}
            ${nc.annotation ? `<div style="margin-top:5px;font-size:12px;color:#b7dc7f;">💬 自由注释：${escapeHtml(nc.annotation)}</div>` : ""}
            ${nc.mechanics_notes ? `<div style="margin-top:5px;white-space:pre-wrap;font-size:12px;color:var(--text-muted);">补充：${escapeHtml(nc.mechanics_notes)}</div>` : ""}
            ${nc.agent_note ? `<div style="margin-top:6px;font-size:12px;color:var(--green);">🤖 执行回执：${escapeHtml(nc.agent_note)}</div>` : ""}
          </div>
        `)
        .join("");

      const hasArt = (b.items || []).some(
        (it) =>
          it.art_action === "set" ||
          it.art_action === "remove" ||
          it.art_set1_action === "set" ||
          it.art_set1_action === "remove" ||
          it.sfx_action === "set" ||
          it.sfx_action === "remove" ||
          (it.annotation !== null && it.annotation !== undefined) ||
          (it.pool2_target !== null && it.pool2_target !== undefined)
      );
      detail.innerHTML = `
        <div style="display:flex;justify-content:space-between;align-items:flex-start;gap:12px;margin-bottom:10px;">
          <div>
            <h3 style="margin:0 0 4px;">${escapeHtml(b.title)}${modeBadgeHtml(b.mode, b.mode_label)}</h3>
            <div style="font-size:12px;color:var(--text-muted);">
              <code>${escapeHtml(b.batch_id)}</code>${b.author ? ` · 提交者：<strong>${escapeHtml(b.author)}</strong>` : ""} · 提交于 ${escapeHtml(b.created_at || "")}
              ${b.applied_by ? ` · 执行者：<strong>${escapeHtml(b.applied_by)}</strong> (${escapeHtml(b.applied_at || "")})` : ""}
            </div>
          </div>
          <span class="status-badge status-${escapeHtml(b.status)}">${STATUS_LABEL[b.status] || b.status}</span>
        </div>
        ${b.global_notes ? `<div class="panel-card" style="padding:9px 11px;font-size:12.5px;"><strong>全局备注：</strong>${escapeHtml(b.global_notes)}</div>` : ""}
        ${b.agent_summary ? `<div class="success-banner"><strong>🤖 智能体执行摘要：</strong>${escapeHtml(b.agent_summary)}</div>` : ""}
        <div style="display:flex;gap:8px;flex-wrap:wrap;margin-bottom:12px;">
          <button class="btn btn-sm btn-primary" id="btnCopyHistPrompt">📋 复制智能体执行指令</button>
          ${hasArt ? '<button class="btn btn-sm btn-secondary" id="btnHistApplyArt">🎨 立即转换接入本批第一/二套卡绘</button>' : ""}
        </div>
        ${newCardsHtml}
        ${itemsHtml}
      `;

      $("btnCopyHistPrompt").addEventListener("click", async () => {
        await navigator.clipboard.writeText(data.agent_prompt);
        toast("已复制智能体执行指令");
      });
      const applyBtn = $("btnHistApplyArt");
      if (applyBtn) {
        applyBtn.addEventListener("click", () => applyBatchArtNow(b.batch_id));
      }
    } catch (err) {
      detail.innerHTML = `<div class="empty-history">加载失败：${escapeHtml(err.message)}</div>`;
    }
  }

  function stepSelectedCard(delta) {
    if (!state.filteredCards.length) return;
    const idx = state.filteredCards.findIndex((c) => c.class_name === state.selectedClass);
    const nextIdx = idx === -1 ? 0 : (idx + delta + state.filteredCards.length) % state.filteredCards.length;
    selectCard(state.filteredCards[nextIdx].class_name);
  }

  function bindEvents() {
    // Art preview mode toggle
    document.querySelectorAll("#artPreviewSwitch .seg-btn").forEach((btn) => {
      btn.addEventListener("click", () => {
        state.artPreviewMode = btn.dataset.mode;
        document.querySelectorAll("#artPreviewSwitch .seg-btn").forEach((b) =>
          b.classList.toggle("active", b.dataset.mode === state.artPreviewMode)
        );
        applyFilters();
      });
    });

    document.querySelectorAll("#versionModeSwitch .seg-btn").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const mode = btn.dataset.mode === "b" ? "b" : "main";
        if (mode === state.mode) return;
        try {
          if (state.dirty && state.selectedClass) {
            await saveCurrentDraft(true, state.selectedClass);
          }
          await api("/api/mode", { method: "POST", body: JSON.stringify({ mode }) });
          state.mode = mode;
          state.selectedClass = null;
          state.dirty = false;
          state.showIsolated = false;
          const isoCb = $("toggleShowIsolated");
          if (isoCb) isoCb.checked = false;
          $("emptyInspector").classList.remove("hidden");
          $("inspectorContent").classList.add("hidden");
          await loadState(false, true);
          toast(`已切换到 ${state.modeLabel}`);
        } catch (err) {
          toast(`切换版本失败：${err.message}`);
        }
      });
    });

    $("toggleShowIsolated")?.addEventListener("change", (e) => {
      state.showIsolated = !!e.target.checked;
      updateHeaderStats();
      applyFilters();
    });

    $("btnRefresh").addEventListener("click", () => loadState(false, true));
    $("btnAddNewCard").addEventListener("click", () => openNewCardModal(null));
    $("btnSaveNewCard").addEventListener("click", saveNewCardDraft);
    $("btnDeleteNewCard").addEventListener("click", deleteNewCardDraft);
    document.querySelectorAll("#ncKeywordPicker .tag-chip").forEach((ch) => {
      ch.addEventListener("click", () => ch.classList.toggle("active"));
    });
    $("btnNcPick1").addEventListener("click", () => $("ncFile1").click());
    $("btnNcPick2").addEventListener("click", () => $("ncFile2").click());
    $("ncFile1").addEventListener("change", (e) => {
      const f = e.target.files?.[0];
      if (f) uploadNewCardArt(f, "set1");
      e.target.value = "";
    });
    $("ncFile2").addEventListener("change", (e) => {
      const f = e.target.files?.[0];
      if (f) uploadNewCardArt(f, "set2");
      e.target.value = "";
    });
    $("btnNcClear1").addEventListener("click", () => clearNewCardArt("set1"));
    $("btnNcClear2").addEventListener("click", () => clearNewCardArt("set2"));

    $("btnHistory").addEventListener("click", openHistoryModal);
    $("btnOpenSubmit").addEventListener("click", openSubmitModal);
    $("btnConfirmSubmit").addEventListener("click", confirmSubmitBatch);
    $("btnCopyPrompt").addEventListener("click", async () => {
      await navigator.clipboard.writeText($("resAgentPrompt").value);
      toast("已复制智能体执行指令");
    });
    $("btnApplyArtNow").addEventListener("click", () => applyBatchArtNow(state.lastSubmittedBatchId));

    document.querySelectorAll("[data-close]").forEach((btn) => {
      btn.addEventListener("click", () => closeModal(btn.dataset.close));
    });
    document.querySelectorAll(".modal-backdrop").forEach((bg) => {
      bg.addEventListener("click", (e) => {
        if (e.target === bg) bg.classList.add("hidden");
      });
    });

    // Filters (debounced search + clean select change)
    let searchTimer = null;
    $("searchInput").addEventListener("input", () => {
      clearTimeout(searchTimer);
      searchTimer = setTimeout(applyFilters, 120);
    });
    ["filterRarity", "filterType", "filterCost", "filterPool", "filterArt", "filterReview"].forEach((id) => {
      $(id).addEventListener("change", applyFilters);
    });
    $("btnClearSearch").addEventListener("click", () => {
      $("searchInput").value = "";
      applyFilters();
    });

    // Inspector nav
    $("btnPrevCard").addEventListener("click", () => stepSelectedCard(-1));
    $("btnNextCard").addEventListener("click", () => stepSelectedCard(1));

    // Free annotation input & actions
    $("cardAnnotationInput").addEventListener("input", () => {
      const card = state.selectedClass ? getCard(state.selectedClass) : null;
      if (card) updateAnnotationUiState(card, $("cardAnnotationInput").value, true);
    });
    $("btnApplyAnnotationNow").addEventListener("click", applyAnnotationNow);
    $("btnClearAnnotation").addEventListener("click", () => {
      $("cardAnnotationInput").value = "";
      const card = state.selectedClass ? getCard(state.selectedClass) : null;
      if (card) updateAnnotationUiState(card, "", true);
    });

    // Version-aware pool toggle buttons
    document.querySelectorAll("#poolTargetRow .pool-btn").forEach((btn) => {
      btn.addEventListener("click", () => {
        const card = state.selectedClass ? getCard(state.selectedClass) : null;
        if (!card) return;
        const usesPoolFile = !!card.has_card_pools_file;
        if (usesPoolFile) {
          const cur = !!card.in_pool2;
          const t2Raw = $("btnPool2Toggle").dataset.targetVal;
          const curTarget = t2Raw === "true" ? true : t2Raw === "false" ? false : null;
          const eff = curTarget === null ? cur : curTarget;
          const next = !eff;
          renderPoolControl(card, null, { pool2_target: next === cur ? null : next });
        } else {
          const curPool = card.pool || "ViridisCardPool";
          const curTarget = $("btnPool1Toggle").dataset.targetVal || "";
          const effPool = curTarget || curPool;
          const nextPool = effPool === "ViridisCardPool" ? "TokenCardPool" : "ViridisCardPool";
          renderPoolControl(card, null, { pool_target: nextPool === curPool ? "" : nextPool });
        }
        state.dirty = true;
        updateSaveIndicator("有未保存修改", "dirty");
      });
    });

    // Draft form dirty tracking
    document.querySelectorAll("#tagPicker .tag-chip").forEach((chip) => {
      chip.addEventListener("click", () => {
        chip.classList.toggle("active");
        state.dirty = true;
        updateSaveIndicator("有未保存修改", "dirty");
      });
    });
    ["draftNotes", "propCost", "propRarity", "propType", "propTitle", "propDesc"].forEach((id) => {
      $(id).addEventListener("input", () => {
        state.dirty = true;
        updateSaveIndicator("有未保存修改", "dirty");
      });
    });
    $("btnSaveDraft").addEventListener("click", () => saveCurrentDraft(false));
    $("btnDeleteDraft").addEventListener("click", deleteCurrentDraft);

    // Art upload: Set 1 & Set 2 click, drag-drop, clipboard paste
    function bindDropzone(dzId, inputId, btnPickId, slot) {
      const dz = $(dzId);
      const fileInput = $(inputId);
      $(btnPickId).addEventListener("click", () => {
        setActiveArtSlot(slot);
        fileInput.click();
      });
      dz.addEventListener("click", () => setActiveArtSlot(slot));
      dz.addEventListener("dblclick", () => {
        setActiveArtSlot(slot);
        fileInput.click();
      });
      fileInput.addEventListener("change", (e) => {
        const f = e.target.files?.[0];
        if (f) uploadCardImageFile(f, slot);
        fileInput.value = "";
      });
      dz.addEventListener("dragover", (e) => {
        e.preventDefault();
        dz.classList.add("dragover");
      });
      dz.addEventListener("dragleave", () => dz.classList.remove("dragover"));
      dz.addEventListener("drop", (e) => {
        e.preventDefault();
        dz.classList.remove("dragover");
        const f = e.dataTransfer?.files?.[0];
        if (f) uploadCardImageFile(f, slot);
      });
    }

    bindDropzone("artDropzone1", "artFileInput1", "btnPickArt1", "set1");
    bindDropzone("artDropzone", "artFileInput", "btnPickArt", "set2");

    window.addEventListener("paste", (e) => {
      if (!state.selectedClass) return;
      const items = e.clipboardData?.items || [];
      for (const item of items) {
        if (item.type.startsWith("image/")) {
          const f = item.getAsFile();
          if (f) {
            e.preventDefault();
            uploadCardImageFile(f, state.activeArtSlot || "set2");
            return;
          }
        }
      }
    });

    // Crop controls
    ["cropFitMode", "cropZoom", "cropFocusX", "cropFocusY"].forEach((id) => {
      $(id).addEventListener("input", scheduleRecrop);
      $(id).addEventListener("change", scheduleRecrop);
    });

    $("btnClearStagedArt1").addEventListener("click", () => clearOrMarkArt("set1", "clear_staged"));
    $("btnMarkRemoveSet1").addEventListener("click", () => clearOrMarkArt("set1", "remove_existing"));
    $("btnClearStagedArt").addEventListener("click", () => clearOrMarkArt("set2", "clear_staged"));
    $("btnMarkRemoveSet2").addEventListener("click", () => clearOrMarkArt("set2", "remove_existing"));

    // Play SFX upload, drag-drop, volume slider
    const sfxDz = $("sfxDropzone");
    const sfxInput = $("sfxFileInput");
    $("btnPickSfx").addEventListener("click", () => sfxInput.click());
    sfxInput.addEventListener("change", (e) => {
      const f = e.target.files?.[0];
      if (f) uploadCardSfxFile(f);
      sfxInput.value = "";
    });
    sfxDz.addEventListener("dragover", (e) => {
      e.preventDefault();
      sfxDz.classList.add("dragover");
    });
    sfxDz.addEventListener("dragleave", () => sfxDz.classList.remove("dragover"));
    sfxDz.addEventListener("drop", (e) => {
      e.preventDefault();
      sfxDz.classList.remove("dragover");
      const f = e.dataTransfer?.files?.[0];
      if (f) uploadCardSfxFile(f);
    });
    $("btnClearStagedSfx").addEventListener("click", () => clearOrMarkSfx("clear_staged"));
    $("btnMarkRemoveSfx").addEventListener("click", () => clearOrMarkSfx("remove_existing"));
    $("sfxVolumeDb").addEventListener("input", () => {
      const db = Number($("sfxVolumeDb").value || 0);
      $("sfxVolVal").textContent = `${db >= 0 ? "+" : ""}${db.toFixed(1)} dB`;
      $("sfxAudio").volume = Math.min(1, Math.max(0.05, Math.pow(10, db / 20)));
      state.dirty = true;
      updateSaveIndicator("有未保存修改", "dirty");
    });

    // Keyboard shortcuts
    window.addEventListener("keydown", (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s") {
        if (state.selectedClass) {
          e.preventDefault();
          saveCurrentDraft(false);
        }
      } else if (e.altKey && e.key === "ArrowLeft") {
        e.preventDefault();
        stepSelectedCard(-1);
      } else if (e.altKey && e.key === "ArrowRight") {
        e.preventDefault();
        stepSelectedCard(1);
      }
    });
  }

  bindEvents();
  loadState(true);
})();
