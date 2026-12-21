# 小松绿 0.6.1 单人版

这份构建把三套独立的卡牌放到同一个角色头像下。在标准单人新局点选小松绿，再选 A、B 或 C。开局后由已选角色决定卡池、姿态、同接计数器和栽培区，切换头像无需重启。

| 牌组 | 注册牌 | 单人奖励候选 | 梗图异画 | 玩法 |
| --- | ---: | ---: | ---: | --- |
| A | 113 | 85 | 9 | 栽培与收获 |
| B | 151 | 90 | 14 | 姿态、遗传与附魔 |
| C | 137 | 85 | 10 | 栽培、姿态和自动出牌联动 |

注册数包括基础牌、衍生牌和选择项。奖励数取自全解锁的标准单人测试，实际候选还受解锁进度和局内条件影响。B 版新增的 12 张牌沿用占位图。C 版 137 张牌都有默认图，《继承经验值》和《黄刺玫》均使用新版插画。

C 版的注册数包含 18 张隔离的乐曲牌。百科中的显示开关只控制这些牌是否可见，不改变奖励池。《歌回124》仍由相关卡牌正常生成。

## 安装

1. 确认已启用 [RitsuLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3747602295)。本包在游戏 0.114.0 和 RitsuLib 0.6.16 上验证。
2. 退出游戏。如有旧包，请先把整个旧 `Viridis` 文件夹移到 `mods` 外备份，避免残留旧文件。
3. 把完整的 [dist/Viridis](../../dist/Viridis) 文件夹放进游戏的 `mods`。确认 `mods/Viridis/Viridis.json` 旁边有 4 个 DLL 和 3 个 PCK。
4. 标准单人新开一局。存档跨版本续玩和联机尚未验证，旧局建议保留原包继续。

## 从源码构建

需要 .NET 9 SDK、Python 3.10 或更高版本、PowerShell，以及本地游戏和 RitsuLib 的程序集。可选用 `STS2_DOTNET` 指定 dotnet 的完整路径。在仓库根目录执行以下命令，路径按实际安装位置填写。

```powershell
$env:STS2_DATA_DIR = 'D:\SteamLibrary\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64'
$env:STS2_RITSULIB_DIR = 'D:\SteamLibrary\steamapps\workshop\content\2868840\3747602295'
.\mods\Viridis.ABC\build.ps1
```

脚本默认输出到 `dist/Viridis`，也可用 `-OutputDir` 指定空目录。它不会写入游戏目录。编译目标默认从游戏的 `release_info.json` 读取，也可通过 `-RitsuLibTarget 0.114.0` 手动指定兼容层。

```powershell
python -X utf8 tools/check_abc.py
```

校验会用现有源码和资源核对三份 PCK，检查注册名称、中英文文本、C 版默认卡图、动画片段及场景引用。仅验证打包时无需游戏 DLL。游戏内的选人、动画触发和战斗结果需要另行测试。

## 代码与资源

- `mods/Viridis`、`mods/Viridis.Main`、`mods/Viridis.B` 沿用原始双版项目。`tools/abc_bridge.py` 在 `obj/bridge` 内生成 A、B 的编译输入。它为 B 分配独立编号，再应用 `Bridge` 中的补丁，处理同局注册、共用面板、动画通知和回合结束补丁的参数兼容。补丁上下文发生冲突时会中止构建。
- `mods/Viridis.C` 单独维护 C 的逻辑、卡池、文本和图片。红豆杉叠加、桑葚每回合结算、13 张自动出牌的失效目标处理均在这里维护。修改 B 不会自动生成一份新的 C。
- `Loader` 挂载三份 PCK 并注册三套内容程序集。`ViridisMain.pck` 包含通用角色动画及按模组编号合并的中英文文本。`ViridisB.pck` 保留脚边小鸟，`ViridisC.pck` 独立保存 C 版卡池和卡图。
- `Shared` 和 `Motion` 提供战斗动作、叶绿素、动态选人背景、商店和三幕休息场景。B、C 的叶绿素会根据黑听、黑子、考子和竹芋双态切换表情与特效。A 保留日常陪飞与同接反馈。
- 原有的 `mods/Viridis/build.ps1` 仍用于历史双版。单独构建旧版时可加 `-NoStage`，避免向三版目录写入旧文件。
