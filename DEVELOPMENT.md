# 小松绿开发说明

[玩家说明](README.md) · [版本记录](CHANGELOG.md) · [玩法手册](design/栽培机制Spec.md) · [图片规范](design/IMAGE_ASSETS.md)

本项目构建一个名为 `Viridis` 的模组。主支从单版 0.6.1 Demo 演进而来，使用 `Fusion` 稳定 ID。主支切换至 0.6.6 时与 `solo` 内容一致。以下命令从仓库根目录执行。

## 本地构建

准备 PowerShell 7、.NET 9 SDK 和 Python 3.10 或更新版本。请确认 `dotnet --list-sdks` 中有 9.0 SDK，且 `python --version` 可用。项目使用 [global.json](global.json) 选择 SDK。

需要本机游戏和 RitsuLib 的程序集。以下为 Windows 默认 Steam 库示例，按实际位置调整两个路径。游戏数据目录应含 `sts2.dll`、`GodotSharp.dll` 和 `0Harmony.dll`，RitsuLib 根目录应含 `compat` 与 `shared`。

```powershell
$steamApps = 'C:\Program Files (x86)\Steam\steamapps'
$game = Join-Path $steamApps 'common\Slay the Spire 2'
$env:STS2_DATA_DIR = Join-Path $game 'data_sts2_windows_x86_64'
$env:STS2_RITSULIB_DIR = Join-Path $steamApps 'workshop\content\2868840\3747602295'
./build.ps1
python -B -X utf8 tests/solo_checks.py
```

本版使用游戏 0.115.0 和 RitsuLib 0.6.26 的 `compat/0.114.0` 目录构建。兼容层目录名与游戏版本号可以不同。其他安装环境可用 `./build.ps1 -RitsuLibTarget '目录名'` 指定已安装的兼容层。若 dotnet 不在 PATH，可把 `STS2_DOTNET` 设为 dotnet 可执行文件的完整路径。

[构建脚本](build.ps1) 编译 Release DLL，将 [assets](assets/) 打包为单个 PCK，再复制清单和安装说明。输出位于 `dist/Viridis/`。脚本不向游戏目录写入文件。

### 安装与核验

退出游戏并移走旧版模组目录后，使用同一 PowerShell 会话执行以下命令。

```powershell
$target = Join-Path $game 'mods\Viridis'
New-Item -ItemType Directory -Path $target -Force | Out-Null
foreach ($name in 'Viridis.dll', 'Viridis.pck', 'Viridis.json', 'README.txt') {
    Copy-Item -LiteralPath (Join-Path 'dist/Viridis' $name) -Destination $target -Force
}
python -B -X utf8 tools/verify_solo.py "$target"
```

校验工具逐项比对资源、引用、卡牌注册、双语键、单人奖励池、DLL、清单和安装说明。验证已安装目录前，先用同一份源码完成本地构建。分发时只打包这四个文件，保留顶层 `Viridis/` 文件夹。

## 无游戏环境的检查

自动检查可以在不安装游戏的环境中执行。资源检查只需要 Python，最后一项模拟测试还需要 .NET 9 SDK。

```powershell
python -B -X utf8 tools/pck_pack.py dist/Viridis/Viridis.pck Viridis assets
python -B -X utf8 tools/verify_solo.py --assets-only
python -B -X utf8 tests/solo_checks.py
```

`--assets-only` 会跳过对本地 Release DLL 和分发目录副本的比对。模拟测试将部分生产代码与游戏替身一起编译，覆盖图鉴设置、考子和反踩、回能、栽培时序及树脂活力。完整模组的加载、动画和存档仍需游戏内验证。

## 代码导航

| 任务 | 文件或目录 |
| --- | --- |
| 注册、角色与初始遗物 | [ModEntry.cs](src/ModEntry.cs) · [角色](src/Characters/ViridisCharacter.cs) · [遗物](src/Relics/) |
| 牌面数值、打出与升级 | [Cards](src/Cards/) · [Powers](src/Powers/) |
| 栽培、收获与倒计时 | [CultivateSystem.cs](src/Cultivate/CultivateSystem.cs) · [CultivateFieldPower.cs](src/Cultivate/CultivateFieldPower.cs) |
| 同接、考子和反踩 | [Hype](src/Hype/) · [事件补丁](src/Patches/HypePatches.cs) |
| 卡池与文本 | [名单](assets/data/card_pools.json) · [简中](assets/localization/zhs/) · [英文](assets/localization/eng/) |
| 卡绘和图鉴 | [设置](src/Config/ViridisSettings.cs) · [图鉴补丁](src/Patches/CompendiumAllSeenPatch.cs) · [图片规范](design/IMAGE_ASSETS.md) |

## 维护要点

- 先按中文标题找到文本键和注册类。改名保留稳定 ID，数值、升级、关键词、悬浮提示和两种语言的普通及智能描述一起检查。
- 0.7.2 注册了 121 个卡牌 ID，含 2 个界面选择项。`pool2` 名单有 111 项。按名单、单人限制及普通、罕见、稀有三档筛选，常规奖励共 84 张。三种统计口径不可互换。新增或移出卡牌时复核 [校验脚本](tools/verify_solo.py) 中的预期值。
- 图鉴偏好通过 RitsuLib 保存到 `demo_settings.json`。缺少新字段时兼容旧开关。升级时保留用户设置，避免覆盖发现进度。
- 版本当前固定为 **0.7.2**。日常修改、构建、提交和推送均沿用现有版本。仅在项目维护者明确要求升版时，同步更新 [模组清单](Viridis.json)、[程序集版本](Viridis.csproj)、首页、安装说明和更新记录。
- 编译产物、素材暂存库、游戏程序集、本地配置与日志不入库。旧工作台和双版构建命令仅适用于[历史工程](https://github.com/wwaterr/sts2-viridis/tree/3e56fcec97554c3fc02d315a96214d3423830423)。

## 实机复核

1. 确认角色注册、首回合手套和能量球正常。栽培牌只在手牌后排显示，悬停可看详情。左侧没有栽培抽屉或点击热区，战斗结束后双排手牌完成清理。
2. 检查普通、永久与先古栽培，覆盖满手、额外收获、连续生长以及「工作量不饱和」栽培自身后结束回合。
3. 检查完全格挡多段攻击、体力流失、两种层数抵消，以及「树脂！！！」击杀与未击杀两种情况。
4. 检查能量图标、图鉴重新打开及重启后的显示模式、梗图回退和隔离乐曲开关。
