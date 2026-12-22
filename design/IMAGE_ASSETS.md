# 卡图制作与接入

[返回开发说明](../DEVELOPMENT.md) · [参考图目录](https://github.com/wwaterr/sts2-viridis/tree/3e56fcec97554c3fc02d315a96214d3423830423/mods/Viridis/art_source/references/intake-2026-11-22) · [旧版卡面提示词](https://github.com/wwaterr/sts2-viridis/blob/3e56fcec97554c3fc02d315a96214d3423830423/design/卡面提示词.txt)

## 画布

| 用途 | 比例 | 建议母图 | 游戏纹理 |
| --- | --- | --- | --- |
| 常规横版卡图 | 25∶19 | 1000 × 760 | 500 × 380 |
| 先古竖版卡图 | 2∶3 | 832 × 1248 或等比更大 | 832 × 1248 |

每张牌交付一幅完整插画。卡框、费用、牌名和效果文字由游戏绘制。普通插画导出为不透明 RGB PNG，再转换为游戏纹理。不同画幅先按比例裁切，避免横向压缩人物。缩小后检查面部、手、主要动作以及有意保留的画内文字。

## 角色和构图

角色出镜时，先核对参考目录内的 `character_references/viridis_character_model_sheet.png`、`viridis_turnaround.png` 与 `viridis_action_pose.png`。重点保留灰绿短发、额前中央一根细黄挑染、粉红眼睛和安静的表情。检查贝雷帽上的向日葵与煎蛋徽章。粉丝「叶绿素」的设定见 `leaf_creature_model_sheet.png`。

可用 `illustrations/giant_pinecone.png` 参考夸张的体量关系，`creature_encounter.png` 参考人物和同伴互动，`counter_scene.png` 参考室内用光。纯植物卡可以只画植物。旧提示词中的牌名和动作可能已经变化，例如「树脂护壳」现名「树脂！！！」，请按现版效果选构图。

## 文件映射

1. 在 [中文卡牌表](../assets/localization/zhs/cards.json) 查找牌名，确认注册类和稳定 ID。例子为「树脂！！！」、`ResinShell`、`VIRIDIS_CARD_FUSION_RESIN_SHELL`。
2. 以类名的小写蛇形命名。默认卡绘为 [assets/images/cards/resin_shell.ctex](../assets/images/cards/resin_shell.ctex)。第二套放到 [cards_alt](../assets/images/cards_alt/)，缺图时回退到第一套。
3. 将 PNG 母图放在运行时资源目录之外。转换时可查阅[历史纹理工具](https://github.com/wwaterr/sts2-viridis/blob/3e56fcec97554c3fc02d315a96214d3423830423/tools/png_to_ctex.py)，先确认输入尺寸和输出路径。主支只打包 `assets/` 下的文件。
4. 重新构建，在手牌、图鉴放大和栽培区缩略图中核对裁切，并分别测试两套卡绘。
