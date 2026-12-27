# Viridis Card Studio 阶段性修改提交 `batch_20261227_181525_arisa-inwonderland`

- **目标版本**：0.7.3-merryXmas (`merryxmas`)
- **标题**：阶段性提交（0.7.3-merryXmas · 调整 3 张）
- **提交者**：Arisa-inWonderland
- **提交时间**：2026-12-27T18:15:25+08:00
- **状态**：`pending`
- **现有卡牌调整**：3 张 · **新增卡牌**：0 张
- **第一套卡绘变更**：0 张 · **第二套卡绘变更**：0 张
- **描述规则**：`【升级前】（升级后）《升2级，如果有》`

## 现有卡牌修改清单

### 1. 冻干蟑螂粉 (`SporePowder`)
- **源码定位**：`src/Cards/CommonCards2.cs` · 当前：`1费 / Common / Attack / ViridisCardPool`
- **修改意见**：

> Damage: 7 → 10

### 2. 永久下放！ (`PermanentDemotion`)
- **源码定位**：`src/Cards/ReworkCards2.cs` · 当前：`1费 / Common / Attack / ViridisCardPool`
- **修改意见**：

> Damage: 9 → 12

### 3. 已回旋 (`Boomerang`)
- **源码定位**：`src/Cards/ImportedCards.cs` · 当前：`1费 / Common / Skill / ViridisCardPool`
- **建议字段调整**：
  - `cost`: 0

## 智能体执行步骤

1. 查看完整 JSON：`python tools/card_studio/apply_batch.py --show batch_20261227_181525_arisa-inwonderland`
2. 认领批次：`python tools/card_studio/apply_batch.py --claim batch_20261227_181525_arisa-inwonderland --agent <你的名称>`
3. 自动接入现有卡牌的第一套/第二套卡绘、音效、自由注释与牌池：`python tools/card_studio/apply_batch.py --apply-art batch_20261227_181525_arisa-inwonderland`
4. 按 `0.7.3-merryXmas` 分支完成现有卡牌调整与新增卡牌的 C# 类（`src/Cards/*.cs`）、中英文本地化（`assets/localization/{zhs,eng}/cards.json`）及附带卡绘接入
5. 运行 `build.ps1` 编译、打包并执行 `python -B -X utf8 tools/verify_solo.py` 校验资源与双语文本
6. 回写执行结果并刷新交互页面：`python tools/card_studio/apply_batch.py --complete batch_20261227_181525_arisa-inwonderland --agent <你的名称> --summary "..."`
