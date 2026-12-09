# Viridis Card Studio 阶段性修改提交 `batch_20261210_011257_arisa-inwonderland`

- **标题**：阶段性提交（调整 10 张）
- **提交者**：Arisa-inWonderland
- **提交时间**：2026-12-10T01:12:57+08:00
- **状态**：`pending`
- **现有卡牌调整**：10 张 · **新增卡牌**：0 张
- **第一套卡绘变更**：0 张 · **第二套卡绘变更**：4 张

## 现有卡牌修改清单

### 1. 不要叶绿素了😭 (`NoMoreChlorophyll`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards1.cs` · 当前：`0费 / Common / Skill / ViridisCardPool`
- **修改意见**：

> 调整字号使每行字都不换行

### 2. 周表 (`WeeklySchedule`)
- **源码定位**：`mods/Viridis/Cards/StarterCards.cs` · 当前：`1费 / Basic / Skill / ViridisCardPool`
- **修改意见**：

> 定义新词条：消耗性X。每次打出X减一，减至0时消耗。
> 效果统一改为：从“厕纸”和“晚上好！”中选择一张打出。消耗性7。
> 升级后：0费。

### 3. 永久下放！ (`PermanentDemotion`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards2.cs` · 当前：`1费 / Common / Attack / ViridisCardPool`
- **分类标签**：音效
- **修改意见**：

> Damage: 8→ 11
- **打出音效**：新增/替换 → `studio_data/submissions/batch_20261210_011257_arisa-inwonderland/sfx/permanent_demotion.mp3`（音量增益：`+6.0 dB`）

### 4. 头部大主播 (`TopStreamer`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards1.cs` · 当前：`1费 / Common / Skill / ViridisCardPool`
- **分类标签**：卡绘
- **第二套卡绘**：新增/替换 → `studio_data/submissions/batch_20261210_011257_arisa-inwonderland/art/top_streamer.png`（裁切参数：`{"fit_mode": "cover", "focus_x": 0.5, "focus_y": 0.5, "zoom": 1.0}`）

### 5. 林黛绿 (`LinDaiLv`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards1.cs` · 当前：`1费 / Common / Skill / ViridisCardPool`
- **建议字段调整**：
  - `cost`: 0

### 6. 纪录片已报备 (`DocumentaryFiled`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards2.cs` · 当前：`3费 / Common / Skill / ViridisCardPool`
- **分类标签**：卡绘
- **修改意见**：

> 打出后和下2回合开始时，获得【15】（19）点格挡。将一张红sc放入抽牌堆。
- **第二套卡绘**：新增/替换 → `studio_data/submissions/batch_20261210_011257_arisa-inwonderland/art/documentary_filed.png`（裁切参数：`{"fit_mode": "cover", "focus_x": 0.5, "focus_y": 0.5, "zoom": 1.0}`）

### 7. 红sc (`RedSuperChat`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards2.cs` · 当前：`-1费 / Status / Status / TokenCardPool`
- **分类标签**：卡绘

### 8. 唉管人痴 (`VtuberAppreciationStream`)
- **源码定位**：`mods/Viridis/Cards/NewHypeCards.cs` · 当前：`0费 / Uncommon / Skill / ViridisCardPool`
- **分类标签**：卡绘

### 9. Day0 (`Day0`)
- **源码定位**：`mods/Viridis/Cards/NewCards2.cs` · 当前：`0费 / Rare / Skill / ViridisCardPool`
- **分类标签**：卡绘
- **第二套卡绘**：新增/替换 → `studio_data/submissions/batch_20261210_011257_arisa-inwonderland/art/day0.png`（裁切参数：`{"fit_mode": "cover", "focus_x": 0.56, "focus_y": 0.38, "zoom": 1.1}`）

### 10. 看着像某种竹芋 (`LooksLikeCalathea`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards2.cs` · 当前：`1费 / Ancient / Power / ViridisCardPool`
- **分类标签**：卡绘
- **修改意见**：

> 完整描述：处于黑听姿态时，攻击伤害翻倍，视为同时处于lv4考子姿态和lv4黑子姿态。打出与栽入：失去所有考子和反踩，并【回复等量生命】（获得等量再生）。
> 效果订正：此能力只影响姿态。考子、反踩层数本身带来的效果仍按照实际层数计算
- **第二套卡绘**：新增/替换 → `studio_data/submissions/batch_20261210_011257_arisa-inwonderland/art/looks_like_calathea.png`（裁切参数：`{"fit_mode": "cover", "focus_x": 0.5, "focus_y": 0.5, "zoom": 1.0}`）

## 智能体执行步骤

1. 查看完整 JSON：`python tools/card_studio/apply_batch.py --show batch_20261210_011257_arisa-inwonderland`
2. 认领批次：`python tools/card_studio/apply_batch.py --claim batch_20261210_011257_arisa-inwonderland --agent <你的名称>`
3. 自动接入现有卡牌的第一套/第二套卡绘：`python tools/card_studio/apply_batch.py --apply-art batch_20261210_011257_arisa-inwonderland`
4. 按清单完成现有卡牌调整（含卡池切换 `ViridisCardPool` ↔ `TokenCardPool`）与新增卡牌的 C# 类、中英文本地化及附带卡绘接入
5. 校验本地化、编译 `Viridis.dll`、打包并校验 `Viridis.pck`
6. 回写执行结果并刷新交互页面：`python tools/card_studio/apply_batch.py --complete batch_20261210_011257_arisa-inwonderland --agent <你的名称> --summary "..."`
