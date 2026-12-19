# Viridis Card Studio 使用指南

**Viridis Card Studio** 是随本仓库附带的本地交互式卡牌评审与卡绘上传工具，用于浏览全部小松绿卡牌、记录修改意见、上传/裁切第一套与第二套卡绘，并通过 **Git 分布式批次文件** 交给任意编码智能体（或维护者）批量执行并同步回页面。

## 双版本工作约定

工作台的主版和 B 版与游戏设置相互独立。切换前保存草稿，旧标签页如提示版本已变化，请重新加载。两版草稿、暂存图、音频和快照分别在 <code>studio_data/local/main/</code> 和 <code>studio_data/local/b/</code>。旧版未标记的本地资料保留原处，确认归属后再迁入相应目录，避免覆盖新记录。

批次中的 <code>mode</code> 必须和工作台选择一致。主版源码在 mods/Viridis.Main，资源在 mods/Viridis/assets。B 版源码与资源在 mods/Viridis.B。对旧批次先核对来源，再在正确版本重新提交。缺少原图或音频时补齐后重试。应用失败时先检查差异，不要直接标记完成。

---

## 1. 环境准备

- **Python 3.10+**
- **Pillow**（用于图片裁切与 `.ctex` 转换）：
  ```powershell
  pip install pillow
  ```

---

## 2. 启动工作台

在仓库根目录执行：

```powershell
# Windows PowerShell（自动在默认浏览器打开 http://127.0.0.1:8765/）
.\start_card_studio.ps1

# 或跨平台直接运行 Python：
python tools/card_studio/server.py --port 8765 --open
```

---

## 3. 日常使用流程

1. **浏览与检视卡牌**
   - 左侧画廊支持按卡名/描述/修改意见搜索，按稀有度、类型、卡绘与草稿状态筛选；顶部可切换「**预览第一套 / 预览第二套**」。
   - 点击任意卡牌，右侧面板展示完整信息：升级前后描述、关键词、动态数值（`DynamicVars`）、原始本地化模板与对应 C# 源码。
2. **上传/替换第一套或第二套卡绘**
   - 右侧「卡绘上传与对比」包含 **第一套（默认卡绘）** 与 **第二套（梗图卡绘）** 两个卡框，均支持点击上传、拖拽图片及 `Ctrl+V` 直接粘贴剪贴板图片（点击左/右卡框可切换粘贴目标）。
   - 上传后自动按标准比例预览（普通牌 `500×380`，先古牌 `832×1248`），可通过滑块实时调整适配模式、缩放与焦点。
   - 游戏内可在 **RitsuLib 模组设置 → 小松绿 Viridis → 卡绘方案** 中随时切换第一套与第二套卡绘（缺图自动回退第一套）。
3. **上传打出音效（Play SFX）**
   - 右侧「打出音效」支持拖拽或点击上传 `.ogg` / `.mp3` / `.wav` 音频文件，内置播放器即时试听并支持 `-12 dB ~ +6 dB` 音量增益微调；B 版接入并打包后可在游戏内播放，主版仅供素材准备和试听（遵循游戏音量设置）。
4. **核对归属与保存修改意见**
   - 主版和衍生牌由代码注册。只有 B 版角色池卡牌允许修改 pool2 名单。工具拒绝清空名单，因为空名单会让游戏放行全部卡牌。
   - 勾选分类标签、填写修改意见（及可选的结构化字段），按 `Ctrl+S` 或点击「💾 保存草稿」。草稿保存在本地 `studio_data/local/<mode>/drafts.json`（已 `.gitignore`，不会污染 Git）。
5. **添加新卡（结构化描述）**
   - 点击顶部「**＋ 添加新卡**」，填写中文卡名、费用、卡池、稀有度、类型、目标、关键词勾选以及 `【升级前】（升级后）` 格式的效果描述（保存后还可附带上传第一套/第二套卡绘）。
   - 拟新增的卡牌会以虚线高亮卡片置顶显示在画廊中，点击可随时修改或删除，提交批次时会自动一并打包进 `new_cards`。
6. **阶段性提交**
   - 点击右上角「**🚀 阶段性提交**」，确认标题与提交者署名（默认读取 `git config user.name`），勾选要提交的卡牌后确认。
   - 工具会在 `studio_data/submissions/` 下生成带时间戳与署名后缀的独立批次文件（`batch_<时间>_<署名>_<版本>_<唯一编号>.json`、`.md` 与 `art/*.png`），并给出**一键可复制的智能体执行指令**。

---

## 4. 多人 Git 协作方式

本工具采用 **分布式批次文件** 协作模式：

- **自动忽略本地状态**：`.gitignore` 已忽略 `studio_data/local/<mode>/drafts.json`、`studio_data/local/<mode>/staging_art/`、`studio_data/local/<mode>/catalog_snapshot.json` 与 `studio_data/submissions/index.json`；工作台与脚本启动时会自动扫描所有 `batch_*.json`，多人并行提交互不冲突。
- **提交修改建议 PR**：
  ```powershell
  git checkout -b studio/my-card-feedback
  git add studio_data/submissions/batch_<时间>_<署名>_<版本>_<唯一编号>*
  git commit -m "studio: submit card feedback batch"
  git push -u origin studio/my-card-feedback
  ```
- **由智能体或维护者执行批次**：
  - 将生成的「智能体执行指令」直接发给 Antigravity / Claude Code / Codex / Cursor 等任意编码智能体，按 [AGENT_WORKFLOW.md](AGENT_WORKFLOW.md) 执行即可：
    1. `python tools/card_studio/apply_batch.py --show <batch_id>` 查看批次
    2. `python tools/card_studio/apply_batch.py --apply-art <batch_id>` 自动转换并接入第一套/第二套卡绘
    3. 修改 `批次 source_file 指向的卡牌源码` 与 `localization/{zhs,eng}/cards.json`，运行 `python tools/check_loc.py`、编译与打包
    4. `python tools/card_studio/apply_batch.py --complete <batch_id> --agent <名称> --summary "..."` 回写执行结果
  - 执行完成后，任何人在工作台点击「**↻ 同步最新**」即可看到更新后的卡牌数据、卡绘与批次执行回执。

---

## 5. 目录结构一览

```text
start_card_studio.ps1               # Windows 一键启动脚本
tools/card_studio/
  ├── README.md                     # 本使用指南
  ├── AGENT_WORKFLOW.md             # 跨智能体标准执行协议
  ├── server.py                     # 本地 Web 服务与 API
  ├── catalog.py                    # 卡牌 C#/本地化/CTEX 实时解析与图片处理
  ├── apply_batch.py                # 智能体批次查看、卡绘接入与状态回写 CLI
  └── web/                          # 前端页面（index.html / style.css / app.js）
studio_data/submissions/            # 进 Git 的阶段性提交批次（batch_*）
```
