# Viridis Card Studio 阶段性修改提交 `batch_20261207_233517_arisa-inwonderland`

- **标题**：阶段性提交（调整 1 张）
- **提交者**：Arisa-inWonderland
- **提交时间**：2026-12-07T23:35:17+08:00
- **状态**：`pending`
- **现有卡牌调整**：1 张 · **新增卡牌**：0 张
- **第一套卡绘变更**：0 张 · **第二套卡绘变更**：1 张

## 现有卡牌修改清单

### 1. 永久下放！ (`PermanentDemotion`)
- **源码定位**：`mods/Viridis/Cards/ReworkCards2.cs` · 当前：`1费 / Common / Attack / ViridisCardPool`
- **分类标签**：卡绘, 音效
- **第二套卡绘**：新增/替换 → `studio_data/submissions/batch_20261207_233517_arisa-inwonderland/art/permanent_demotion.png`（裁切参数：`{"fit_mode": "cover", "focus_x": 0.5, "focus_y": 0.5, "zoom": 1.0}`）
- **打出音效**：新增/替换 → `studio_data/submissions/batch_20261207_233517_arisa-inwonderland/sfx/permanent_demotion.mp3`（音量增益：`+0.0 dB`）

## 智能体执行步骤

1. 查看完整 JSON：`python tools/card_studio/apply_batch.py --show batch_20261207_233517_arisa-inwonderland`
2. 认领批次：`python tools/card_studio/apply_batch.py --claim batch_20261207_233517_arisa-inwonderland --agent <你的名称>`
3. 自动接入现有卡牌的第一套/第二套卡绘：`python tools/card_studio/apply_batch.py --apply-art batch_20261207_233517_arisa-inwonderland`
4. 按清单完成现有卡牌调整（含卡池切换 `ViridisCardPool` ↔ `TokenCardPool`）与新增卡牌的 C# 类、中英文本地化及附带卡绘接入
5. 校验本地化、编译 `Viridis.dll`、打包并校验 `Viridis.pck`
6. 回写执行结果并刷新交互页面：`python tools/card_studio/apply_batch.py --complete batch_20261207_233517_arisa-inwonderland --agent <你的名称> --summary "..."`
