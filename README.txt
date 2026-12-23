小松绿 Viridis Demo  0.7.2
《杀戮尖塔 2》自定义角色 · 标准单人试玩 · 简体中文 / English

安装
1. 在创意工坊订阅并启用 RitsuLib，完成后退出游戏。
   https://steamcommunity.com/sharedfiles/filedetails/?id=3747602295
2. 在 Steam 中浏览游戏本地文件。如果装过旧版，先把旧的 mods/Viridis 文件夹移到游戏目录之外。请勿混用单版与旧 A/B/ABC 文件。
3. 把整个 Viridis 文件夹放到游戏的 mods 目录。检查以下文件在同一层。
   mods/Viridis/Viridis.json
   mods/Viridis/Viridis.dll
   mods/Viridis/Viridis.pck
   mods/Viridis/README.txt
4. 在模组列表中启用「小松绿 Viridis Demo」，按提示重启游戏，新开标准单人局。

若下载的文件里只有 src、assets 和 build.ps1 等源码，请按 DEVELOPMENT.md 构建，再使用 dist/Viridis 文件夹。

开局提示
园丁手套会让你在每场战斗首回合额外抽 1 张牌并栽培 1 张手牌。可以先选一张暂时用不上的 1 费牌。倒计时在回合结束时减少，归零后下回合开始进入待收获区。可直接打出或拖入手牌。栽培手牌时，也可以直接点选上排的待收获牌重新栽培。剩余产物在回合结束时收获至弃牌堆。

打出牌通常能增加同接。考子在回合开始时提供同接，每次受到伤害时获得反踩层数一半的同接，逐次向下取整，完全格挡也有效。两者逐层抵消。

设置与排查
在「模组设置 → 小松绿」切换卡绘、栽培产物范围和图鉴显示。更改图鉴选项后请重新打开图鉴。隔离乐曲卡有独立的显示开关。
如果依然看到版本选择，检查是否加载了其他位置的旧版。游戏目录里只保留一套小松绿。
本包不含 RitsuLib。构建环境为 Windows、游戏 0.115.0、RitsuLib 0.6.26。旧对局与联机兼容性尚未验证。

更新记录与反馈
https://github.com/wwaterr/sts2-viridis
反馈时请注明版本、卡名、升级状态、相关层数和复现步骤。
