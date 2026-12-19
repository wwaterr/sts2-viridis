# 小松绿 Viridis

小松绿是《杀戮尖塔 2》的自定义角色。她的战斗围绕“栽培”展开：把牌放进栽培区，等几个回合后收获一张更强的牌。当前版本 **0.3.1**，支持简体中文与英文。

## 直接安装（测试者）

仓库内保留了一份当前构建的可安装副本：[`dist/Viridis`](dist/Viridis)。把整个 `Viridis` 文件夹复制到游戏目录的 `mods` 下即可，不需要自己编译。每次运行 `mods/Viridis/build.ps1` 都会同步更新这份文件，开发时可用 `-NoStage` 跳过。

## 卡牌与插画统计

| 版本 | 注册总数 | 角色池 | 衍生池 | 第一套专图 | 第一套占位 | 梗图卡绘 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 主版 | 113 | 108 | 5 | 70 | 43 | 9 |
| B 版 | 139 | 131 | 8 | 45 | 94 | 12 |

按每版带 RegisterCard 的类统计，包含衍生和选择用牌。实际奖励还受解锁条件与牌池筛选影响。卡绘按能匹配该版注册牌的打包纹理计数，梗图卡绘单列，不叠加到第一套。可用 `python tools/card_studio/check_counts.py` 复核。

## 当前内容

- **栽培**：选一张牌放入栽培区，等待 1 至 3 个你的回合开始后收获。等待时间按原牌基础费用计算，0 费与 X 费牌按 1 回合计算。收获通常给一张稀有度更高、费用相同或更低的牌；先古牌改为获得两张同名先古牌。
- **同接**：回合内每打出一张牌增加 1 点，回合结束时清零。部分卡牌和状态会围绕同接产生伤害、能量或金币。
- **关键词**：卡面描述里的金色词条可以在卡牌悬浮提示中查看说明，包括栽培、生长、同接、考子、反踩、串子、枯萎、裸子植物等。
- **角色配套**：专属初始遗物、欧洛巴斯升级遗物、药水、卡池、角色选择界面和战斗能量球。
- **卡绘套装**：模组设置里可以在第一套卡绘和“梗图卡绘”之间切换；两套都缺图时使用占位图。
- **本地化**：简体中文与英文文本同步维护；新增文本通过 `tools/check_loc.py` 校验键名对齐。

## 安装

1. 在 Steam 创意工坊订阅并启用 [RitsuLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3747602295)。
2. 退出游戏。在 Steam 中打开游戏的「浏览本地文件」，把 [`dist/Viridis`](dist/Viridis) 里的整个 `Viridis` 文件夹放到游戏目录的 `mods` 文件夹下。
3. 确认 `mods/Viridis/` 下直接放着 `Viridis.dll`、`ViridisMain.dll`、`ViridisB.dll`、`ViridisMain.pck`、`ViridisB.pck` 和 `Viridis.json`。更新旧版时这些文件一起替换。
4. 启动游戏，在模组列表启用 Viridis。
5. 在游戏的模组设置里打开「小松绿 Viridis → 版本选择」，选择主版本或 B 版分支，切换后重启游戏。

RitsuLib 版本按游戏版本选择：游戏 0.114 使用 RitsuLib 0.6.16 或更新版本；游戏 0.115 使用 RitsuLib 0.6.21 或更新版本。0.6.15 的关键补丁不兼容 0.114，不要继续使用。模组清单里的最低游戏版本仍为 0.113.0。

## 主版本与 B 版分支

模组自带两套内容。B 版分支包含另一套卡牌、事件、卡图和音效。两套内容使用同一角色与卡牌 ID，启动时只会加载其中一套，不会同时注册。

- 在模组设置里切换版本，配置写入 `mods/Viridis/ViridisMode.cfg`，重启游戏后生效；默认是主版本。
- 主版本适合继续现有存档。B 版删改卡牌较多，切换后建议新建存档；切回主版本时，B 版存档可能无法继续。
- 两个版本共用 `Viridis.json`、加载器 DLL 和设置页；资源分别放在 `ViridisMain.pck` 与 `ViridisB.pck` 中。

## 第一次玩小松绿

- **看收获时间。** 原牌会从原牌堆移入栽培区，你的回合开始时倒计时减 1。倒计时归零时按收获规则生成新牌加入手牌；手牌已满时产物进入弃牌堆。
- **规划费用。** 高费牌等待更久，但收获目标也更高。低费牌周转快，适合配合生长、枯萎和收获触发。
- **留意同接。** 同接只在当前回合有效。需要用它打伤害、换能量或触发金币时，先把同接叠起来，再打出消耗同接的牌。
- **查看关键词。** 卡面描述中的金色词条都有悬浮说明；规则细节以游戏内提示和[栽培机制说明](design/栽培机制Spec.md)为准。

完整的栽培规则、特殊产物和卡牌设计可查阅[栽培机制说明](design/栽培机制Spec.md)和[小松绿卡牌设计手册](design/小松绿-卡牌设计手册.md)。

## 当前状态与已知问题

- 0.3.1 安装包是用当前游戏 **v0.115.0**、RitsuLib **0.6.21** 环境构建的，但 0.115 的实机回归尚未完成；使用前请先更新 RitsuLib 并自行确认。
- `characters.json` 仍缺少四个称谓相关键，个别事件文本中的角色称谓可能直接显示为本地化键名。相关字段见[角色文本](mods/Viridis/assets/localization/zhs/characters.json)。
- 角色文本中的初始牌组修改器仍写着“以 10 张空白卡开始”，当前初始牌组已不是这个配置，后续需要同步修正。
- 卡图、动画、多人目标和部分状态图标仍在逐项确认；B 版的卡画与音效也属于测试内容。

## 从源码构建

在 Windows 上准备 PowerShell、PATH 中的 .NET 9 SDK、Python 3，以及游戏和 RitsuLib。构建脚本需要显式传入游戏数据目录、RitsuLib 目录和游戏 mods 目录。

```powershell
$steamApps = Read-Host 'Steam 库的 steamapps 文件夹'
$gameDir = Join-Path $steamApps 'common\Slay the Spire 2'

python tools/check_loc.py
.\mods\Viridis\build.ps1 -Deploy `
  -Sts2Dir (Join-Path $gameDir 'data_sts2_windows_x86_64') `
  -RitsuLibDir (Join-Path $steamApps 'workshop\content\2868840\3747602295') `
  -ModsDir (Join-Path $gameDir 'mods')
```

`build.ps1` 会构建加载器、主版本和 B 版，打包两份 PCK，并默认把六个运行文件同步到 [`dist/Viridis`](dist/Viridis)。开发时加 `-NoStage` 可以只构建、不更新安装包；加 `-Deploy` 会同时把文件复制到游戏的 `mods/Viridis/`。加载器输出到 `mods/Viridis/bin/Release/net9.0/`，主版本与 B 版 DLL 分别输出到 `mods/Viridis/bin/Main/`、`mods/Viridis/bin/B/`，PCK 输出到 `mods/Viridis/bin/`。

如果 .NET 不在 PATH 中，可以设置 `$env:STS2_DOTNET` 指向 `dotnet.exe`；工作区根目录的 `global.json` 可能锁定 SDK 版本，必要时从工作区外执行构建。

## 开发与美术资料

| 要做的事 | 从这里开始 |
| --- | --- |
| 修改主版本卡牌、遗物、药水或栽培结算 | [主版本源码](mods/Viridis.Main/) |
| 修改 B 版分支内容 | [B 版源码](mods/Viridis.B/) |
| 修改加载器、版本选择或公共设置 | [加载器源码](mods/Viridis/) |
| 预览卡牌、卡图、音效与批次草稿 | [Card Studio](tools/card_studio/) · `start_card_studio.ps1` |
| 调整卡图、头像、地图标记和 UI 图标 | [图片尺寸与接入步骤](design/IMAGE_ASSETS.md) |
| 修改持铲动作，从关键帧重建游戏资源 | [战斗动画制作说明](mods/Viridis/art_source/characters/viridis/shovel-fullbody/README.md) |
| 查阅游戏数据或定位原版参考图 | [调研资料](refs/README.md) · [美术索引](ART_INDEX.md) |
| 查阅栽培规则与卡牌设计 | [栽培机制说明](design/栽培机制Spec.md) · [卡牌设计手册](design/小松绿-卡牌设计手册.md) |

改动通过 PR 合入 `main`。提交前运行 `python tools/check_loc.py` 和 `build.ps1`，确认本地化、双版本构建与 `dist/Viridis` 同步；Release DLL 需要本机游戏和 RitsuLib 程序集才能构建。提交时保留源文件；构建生成的 DLL、PCK 和测试包由构建脚本统一生成，不要手工修改 `dist`。提取的游戏原画与反编译源码仅供本地开发参考，请勿传播。

## 版本记录

- **0.3.1**：主版本与 B 版分支隔离，加入游戏内模式切换；新增 `dist/Viridis` 直接安装包；工作台支持双版本源码；第二套卡绘改名为“梗图卡绘”，调整部分卡图所属套装。
- **0.3.0**：卡池重构，扩充先古牌与关键词体系，加入同接和直播相关机制，补齐中英文文案、状态图标、战斗界面与卡图。
- **0.2.1**：早期公开版本。
