# Viridis Card Studio 使用指南

**Viridis Card Studio** 是随本仓库（`0.7.3-merryXmas`）附带的本地交互式卡牌评审与资产工作台，用于浏览全部小松绿卡牌、记录修改意见、编辑自由注释与卡池归属、上传/裁切第一套与第二套卡绘及打出音效，并生成结构化批次文件交给编码智能体批量执行。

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
   - 右侧「打出音效」支持拖拽或点击上传 `.ogg` / `.mp3` / `.wav` 音频文件，内置播放器即时试听并支持 `-12 dB ~ +6 dB` 音量增益微调；提交并打包后游戏内打出该牌时会自动播放（遵循游戏音量设置）。
4. **控制卡池（启用 / 停用）与保存修改意见**
   - 在右侧「所属卡池切换」可直接选择 **置于角色卡池 (`ViridisCardPool`)** 或 **置于 Token 池 (`TokenCardPool`)**；页面会自动扫描全仓库引用并提示该牌是否被其他牌引用（无引用时移入 Token 池即等效停用）。
   - 勾选分类标签、填写修改意见（推荐使用 `【升级前】（升级后）《升2级，如果有》` 描述规则标注多级升级数值，及可选的结构化字段），按 `Ctrl+S` 或点击「💾 保存草稿」。草稿保存在本地 `studio_data/drafts.json`（已 `.gitignore`，不会污染 Git）。
5. **添加新卡（结构化描述）**
   - 点击顶部「**＋ 添加新卡**」，填写中文卡名、费用、卡池、稀有度、类型、目标、关键词勾选以及 `【升级前】（升级后）《升2级，如果有》` 格式的效果描述（保存后还可附带上传第一套/第二套卡绘）。
   - 拟新增的卡牌会以虚线高亮卡片置顶显示在画廊中，点击可随时修改或删除，提交批次时会自动一并打包进 `new_cards`。
5. **阶段性提交**
   - 点击右上角「**🚀 阶段性提交**」，确认标题与提交者署名（默认读取 `git config user.name`），勾选要提交的卡牌后确认。
   - 工具会在 `studio_data/submissions/` 下生成带时间戳与署名后缀的独立批次文件（`batch_<时间>_<署名>.json`、`.md` 与 `art/*.png`），并给出**一键可复制的智能体执行指令**。

---

## 4. 多人 Git 协作方式（零冲突）

本工具采用 **分布式批次文件** 协作模式：

- **自动忽略本地状态**：`.gitignore` 已忽略 `studio_data/drafts.json`、`studio_data/staging_art/`、`studio_data/catalog_snapshot.json` 与 `studio_data/submissions/index.json`；工作台与脚本启动时会自动扫描所有 `batch_*.json`，多人并行提交互不冲突。
- **提交修改建议 PR**：
  ```powershell
  git checkout -b studio/my-card-feedback
  git add studio_data/submissions/batch_<时间>_<署名>*
  git commit -m "studio: submit card feedback batch"
  git push -u origin studio/my-card-feedback
  ```
- **由智能体或维护者执行批次**：
  - 将生成的「智能体执行指令」直接发给 Antigravity / Claude Code / Codex / Cursor 等任意编码智能体，按 [AGENT_WORKFLOW.md](AGENT_WORKFLOW.md) 执行即可：
    1. `python tools/card_studio/apply_batch.py --show <batch_id>` 查看批次
    2. `python tools/card_studio/apply_batch.py --apply-art <batch_id>` 自动转换并接入第一套/第二套卡绘
    3. 修改 `src/Cards/*.cs` 与 `assets/localization/{zhs,eng}/cards.json`，运行 `build.ps1` 编译打包并执行 `python -B -X utf8 tools/verify_solo.py` 校验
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
