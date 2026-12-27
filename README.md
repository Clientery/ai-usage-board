# AI Usage Board（AI 用量看板）

轻量、注重隐私的本机 AI 用量与系统监控工具，提供 **Windows 桌面「用量看板」** 与 **浏览器完整看板** 双端视图，实时汇总 Codex、Antigravity 与 Gemini Pro 用量及限额重置倒计时。

## 功能亮点

- **双端看板**：自带 Windows 桌面悬浮「用量看板」与浏览器完整网页看板（`http://127.0.0.1:31867/`）。
- **多渠道额度与重置时间**：追踪 Codex、Antigravity 与 Gemini Pro 的用量统计，清晰展示 **5 小时** / **每周** 各自剩余比例与重置时间。
- **桌面贴心交互**：
  - 系统托盘后台常驻，随时唤起或退出。
  - 多屏边缘磁吸，拖动时按住 `Alt` 键可临时跳过吸附。
  - 分区秒级倒计时与独立刷新。
- **本机硬件监控**：实时显示 CPU、内存、GPU、显存与网速状态。

## 环境要求

- Windows 10 / 11（64 位）
- Node.js 22+（需加入系统 `PATH`，或通过 `LEDGER_NODE` 指定可执行文件路径）

## 快速上手

### 方式 A：下载 Release 压缩包（解压即用）

1. 前往 Releases 页面下载最新 ZIP 并解压到本地目录。
2. 双击 **`用量看板.exe`** 启动桌面悬浮看板，或双击 **`一键打开看板.bat`** 直接在浏览器中打开完整看板。

### 方式 B：从源码自行编译

无需安装 Visual Studio，脚本会直接调用 Windows 内置的 .NET Framework 4.x 编译器：

```powershell
git clone https://github.com/Clientery/ai-usage-board.git
cd ai-usage-board
.\build-panel.ps1
```

编译成功后会在当前目录生成 `用量看板.exe`，双击即可运行。

## 可选：Chrome 扩展配置

仓库附带 `gemini-main` 与 `gemini-small` 两个轻量 Chrome 扩展，用于将 Gemini 网页端的用量百分比与重置时间同步至本机看板：

1. 打开 Chrome 地址栏进入 `chrome://extensions/`，开启右上角「开发者模式」。
2. 点击「加载已解压的扩展程序」，分别选择 `gemini-main/` 或 `gemini-small/` 目录。
3. 扩展 **仅匹配** `https://gemini.google.com/usage`（及 `/u/0/usage`）页面，**不读取聊天内容、历史记录或 Cookie**。

## 可选环境变量

所有数据路径均提供跨机通用默认值，也可按需通过环境变量覆盖：

| 环境变量 | 说明 | 默认值 |
| --- | --- | --- |
| `LEDGER_NODE` | 自定义 `node.exe` 的完整路径 | 自动从系统 `PATH` 查找 `node.exe` |
| `LEDGER_CODEX_DIR` | Codex 会话日志目录 | `~/.codex/sessions` |
| `LEDGER_AGY_BIN` | Antigravity CLI 可执行文件路径 | `%LOCALAPPDATA%\agy\bin\agy.exe` |
| `LEDGER_FLOW_STATE` | 可选的 Flow 插件 `state.json` 路径 | 空（禁用） |
| `LEDGER_GEMLATCH_REPORTS` | 可选的报告 JSON 目录路径 | 空（禁用） |
| `LEDGER_GEMLATCH_EVENTS` | 可选的事件 JSONL 文件路径 | 空（禁用） |

## 隐私与安全说明

- 本地服务 **仅监听回环地址** `127.0.0.1:31867`，拒绝跨站与未授权请求。
- 所有缓存与快照数据仅保存在本机 `data/` 目录下（已在 `.gitignore` 中忽略）。
- 不上传任何遥测数据，不读取对话正文、提示词、工具参数或浏览器 Cookie。

## 许可证

基于 [MIT License](LICENSE) 开源。
