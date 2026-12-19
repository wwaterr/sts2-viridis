# Viridis Card Studio · 智能体协同执行协议 (`AGENT_WORKFLOW.md`)

本文档定义 **任何编码智能体**（Antigravity、Claude Code、Codex、Cursor 等）如何接收来自 **Viridis Card Studio** 页面的阶段性提交批次，执行卡牌代码/本地化修改与第二套卡绘更新，并将执行结果回写刷新到交互页面。

## 双版本工作约定

工作台的主版和 B 版与游戏设置相互独立。切换前保存草稿，旧标签页如提示版本已变化，请重新加载。两版草稿、暂存图、音频和快照分别在 <code>studio_data/local/main/</code> 和 <code>studio_data/local/b/</code>。旧版未标记的本地资料保留原处，确认归属后再迁入相应目录，避免覆盖新记录。

批次中的 <code>mode</code> 必须和工作台选择一致。主版源码在 mods/Viridis.Main，资源在 mods/Viridis/assets。B 版源码与资源在 mods/Viridis.B。对旧批次先核对来源，再在正确版本重新提交。缺少原图或音频时补齐后重试。应用失败时先检查差异，不要直接标记完成。

---

## 1. 数据目录约定

交互页面所有持久化数据统一位于仓库根目录下的 `studio_data/`：

| 路径 | 作用 |
|---|---|
| `studio_data/local/<mode>/drafts.json` | 用户尚未提交的草稿修改意见（已 `.gitignore`，仅供本地页面读写） |
| `studio_data/submissions/index.json` | 本地缓存索引（已 `.gitignore`，脚本会自动扫描所有 `batch_*.json` 动态构建，避免多人 Git 冲突） |
| `studio_data/submissions/<batch_id>.json` | 单个批次的结构化完整内容（`batch_<时间>_<署名>_<版本>_<唯一编号>.json`，含逐卡当前快照、修改意见、第一/二套卡绘路径与裁切参数，进 Git） |
| `studio_data/submissions/<batch_id>.md` | 同批次的可读 Markdown 清单 |
| `studio_data/submissions/<batch_id>/art/<snake>.png` | 随批次归档的第二套卡绘原图 |
| `studio_data/local/<mode>/catalog_snapshot.json` | 最新卡牌目录快照（由 `--complete` / `--export-catalog` 自动重建） |

---

## 2. 第一套 / 第二套卡绘规则与模组配置

以下卡绘路径以主版为例。B 版将 mods/Viridis/ 替换为 mods/Viridis.B/。

- **第一套（默认卡绘）**：
  - 源图 PNG：`mods/Viridis/art_source/cards/<set1_stem>.png`
  - 运行时纹理：`mods/Viridis/assets/images/cards/<set1_stem>.ctex`
  - 对于继承 `PlaceholderArtCard` / `AncientPlaceholderArtCard` 的卡牌，只要存在 `assets/images/cards/<snake>.ctex`，[CardArtSetPatch.cs](../../mods/Viridis.Main/Patches/CardArtSetPatch.cs) 会自动在运行时切换使用该第一套新图，无需修改卡牌基类。
- **第二套（梗图卡绘）**：
  - 源图 PNG：`mods/Viridis/art_source/cards_alt/<snake>.png`
  - 运行时纹理：`mods/Viridis/assets/images/cards_alt/<snake>.ctex`
  - 标准尺寸：普通牌 `500 × 380` RGB（25:19）；先古牌 `832 × 1248` RGB（2:3）。
- **自定义出牌音效（Play SFX）**：
  - 源音频：`mods/Viridis.B/art_source/audio/cards/<snake>.{ogg,mp3,wav}`
  - 运行时音频：`mods/Viridis.B/assets/audio/cards/<snake>.{ogg,mp3,wav}` 与可选音量表 `sfx_meta.json`
  - 由 [CardPlaySfxPatch.cs](../../mods/Viridis.B/Patches/CardPlaySfxPatch.cs) 在打出卡牌时自动播放并遵循游戏主音量/音效音量设置；`--apply-art <batch_id>`（别名 `--apply-assets`）会自动处理批次中的音效安装与移除。
- **游戏内切换**：由 [ViridisSettings.cs](../../mods/Viridis.Main/Config/ViridisSettings.cs) 注册至 RitsuLib 模组设置（`卡绘方案`：`第一套（默认卡绘）` / `第二套（梗图卡绘）`），并由 [CardArtSetPatch.cs](../../mods/Viridis.Main/Patches/CardArtSetPatch.cs) 在运行时根据配置切换。若某张牌尚未配置第二套卡绘，自动回退显示第一套。

---

## 3. 智能体标准执行流程（6 步）

当用户向你发送某批次编号（如 `batch_20261205_194000`）或要求执行最新提交时，严格按以下步骤执行：

### 步骤 1：查看待处理批次
```powershell
python tools/card_studio/apply_batch.py --list
python tools/card_studio/apply_batch.py --show latest
# 或指定批次号：
python tools/card_studio/apply_batch.py --show <batch_id>
```

### 步骤 2：认领批次（标记为 `in_progress`）
```powershell
python tools/card_studio/apply_batch.py --claim <batch_id> --agent "<你的智能体名称>"
```

### 步骤 3：自动处理本批次中的第一套与第二套卡绘
如果批次中存在第一套（`art_set1_action`）或第二套（`art_action`）卡绘变更，直接运行内置脚本自动按对应裁切参数转为标准尺寸（普通 `500×380` / 先古 `832×1248`）、保存 PNG 并转换为 `.ctex` 写入对应资产目录：
```powershell
python tools/card_studio/apply_batch.py --apply-art <batch_id>
```

### 步骤 4：按逐卡意见执行卡牌代码与本地化调整
根据批次 JSON/Markdown 中的 `items` 与 `new_cards`：
1. **牌池调整**：仅 B 版角色卡支持 pool2_target，通过 --apply-art 更新。主版和衍生牌的注册类型只读，不能依据工作台勾选改变注册或玩法。
2. **现有卡牌数值/描述调整**：根据 `source_file`、`start_line`、`loc_key`、`notes` 和 `proposed` 更新 `批次 source_file 指向的卡牌源码` 与 `对应版本资产目录下的 localization/{zhs,eng}/cards.json`。
3. **新增卡牌（`new_cards`）**：
   - 按每条新卡的结构化属性（`title_zhs`、`title_eng`、`class_name_hint`、`pool`、`cost`、`rarity`、`card_type`、`target`、`keywords`）与效果描述（`description`、`mechanics_notes`）新增卡牌类与中英文本地化键；
   - 若附带 `art_set1_file` / `art_set2_file`，调用 `catalog.install_card_art(...)` 将其转换并写入 `art_source/cards[_alt]/` 与 `assets/images/cards[_alt]/`。
4. 若涉及能力或关键词文案，同步检查 `powers.json` 与 `card_keywords.json`。

### 步骤 5：校验、编译、打包与部署
```powershell
# 1. 本地化校验（要求 0 错误 0 警告）
python tools/check_loc.py

# 2. 编译加载器和双版本内容，打包两份 PCK
.\mods\Viridis\build.ps1 -Sts2Dir "<Sts2Dir>" -RitsuLibDir "<RitsuLibDir>" -Deploy

# 3. 验证两份包的目录与资源内容
python tools/check_packs.py mods/Viridis/bin
```

### 步骤 6：回写执行结果并刷新交互页面内容
执行完毕后，务必调用 `--complete` 将批次状态标记为 `applied`、写入单卡回执并刷新 `studio_data/local/<mode>/catalog_snapshot.json`：
```powershell
python tools/card_studio/apply_batch.py --complete <batch_id> `
  --agent "<你的智能体名称>" `
  --summary "已完成本批次卡牌数值/描述调整与第二套卡绘接入，编译和打包校验通过。" `
  --card-note ClassNameA="伤害调整为 10(13)，已接入第二套卡绘" `
  --card-note ClassNameB="耗能调整为 1(0)，同步更新中英文描述"
```

完成后，交互式页面点击「同步最新」（或刷新页面）即可立即呈现最新的卡牌数值、描述、C# 源码、已生效的第二套卡绘以及本批次执行回执。
