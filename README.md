# MaaAutomatesDailies

**MAD · MAA 值日生** 是一个 Windows 上的《明日方舟》国服日常脚本。到点后，它检查 MAA 和游戏更新，启动指定的 MuMu 安卓实例，调用 MaaCore 跑完日常，再关闭模拟器。定时执行由 Windows 任务计划程序负责。

## 开始使用

准备一台已登录 Windows 的 x64 电脑，安装 **64 位 CPython 3.10 或更高的 3.x 版本**、MuMu 模拟器和 Windows x64 版 MAA。以下命令使用已实测的 Python 3.13。MuMu 的安装目录需要包含 `mumu-cli.exe` 和 `adb.exe`。脚本使用 Python 标准库、Windows 自带的 `curl.exe` 和 MAA 安装包里的 Python 接口。[MAA 下载](https://github.com/MaaAssistantArknights/MaaAssistantArknights/releases/latest) · [MuMu 官网](https://mumu.163.com/)

在要运行的 MuMu 实例里安装**鹰角官服安卓客户端**，手动登录并进入游戏首页。把模拟器设为横屏 16:9，推荐 **1920×1080**。使用默认作战配置前，先在游戏里确认 `1-7` 可以代理指挥。运行日常时请退出 MAA 桌面程序，让脚本独占该实例。[明日方舟官方下载](https://ak.hypergryph.com/download)

### 1. 填写本机路径

在 PowerShell 中执行。

```powershell
git clone https://github.com/JohnSmith-dink/MaaAutomatesDailies.git
cd MaaAutomatesDailies
Copy-Item config.example.json config.local.json
notepad config.local.json
```

| 字段 | 填什么 |
| --- | --- |
| `maa_dir` | 已解压的 MAA 目录，里面应能看到 `MAA.exe`、`MaaCore.dll` 和 `Python` 文件夹。更新时需要能写入该目录及其上一级。 |
| `mumu_dir` | 同时包含 `mumu-cli.exe` 和 `adb.exe` 的目录，通常名为 `nx_main`。 |
| `instance` | MuMu 多开实例的数字编号。用下面的命令列出所有实例，按名称找到目标编号。 |

```powershell
$config = Get-Content -Raw -Encoding UTF8 .\config.local.json | ConvertFrom-Json
& (Join-Path $config.mumu_dir 'mumu-cli.exe') info -v all
```

### 2. 检查配置，跑第一遍

```powershell
py -3.13 .\run_daily.py --check
py -3.13 .\run_daily.py
```

第一条会联网查询版本、启动 MuMu，并用本机的 MaaCore 校验任务参数；模拟器会留在运行状态。第二条会应用更新并执行日常。首次大版本更新可能需要下载完整 APK 和游戏内资源。若游戏要求重新登录，请在 MuMu 里完成验证，进入首页后再运行第二条。

### 3. 每天自动运行

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\register-task.ps1
Get-ScheduledTaskInfo -TaskName MAA-Arknights-Daily
```

默认每天按 **Windows 本地时间 12:30** 触发。电脑需要开机，设置任务的 Windows 用户需要保持登录。任务启用了错过后补跑，失败时每隔 15 分钟重试一次，最多两次。手动触发可用 `Start-ScheduledTask -TaskName MAA-Arknights-Daily`，暂停定时可用 `Disable-ScheduledTask -TaskName MAA-Arknights-Daily`。

注册前可在脚本命令末尾加上 `-WhatIf` 预览时间、解释器和工作目录。安装了多套 Python 时，可以用 `-PythonPath 'C:\Tools\Python313\python.exe'` 指定其中一套。

## 默认会做什么

| 顺序 | 行为 |
| --- | --- |
| 更新与唤醒 | 检查 MAA 官方稳定版、识别资源和任务补丁，校验 MAA 安装包的 SHA-256。再向鹰角查询游戏版本，必要时覆盖安装官方 APK，由游戏完成热更新。 |
| 公开招募 | 最多招募 4 次，自动确认三星和四星，保留支援机械、资深和高级资深标签，不使用加急许可。 |
| 基建 | 收取产出并换班，无人机用于贸易站订单。 |
| 理智作战 | 用现有理智刷 `1-7`，普通理智药、临期理智药和源石的使用量均为零。 |
| 信用与领奖 | 访问好友，领取信用并购物，优先招聘许可；最后领取每日和每周任务奖励。 |
| 收尾 | 核对游戏内资源版本，记录结果，退出 MAA 工作进程并关闭目标实例。有其他实例运行时保留 MuMu 启动器。 |

要换关卡，编辑 [daily_tasks.json](daily_tasks.json) 的 `Fight.stage`。调整公招次数用 `Recruit.times`。脚本按这个文件里的顺序执行任务，和 MAA 桌面界面的勾选项相互独立。建议在当日任务开始前修改，续跑会核对设备和任务配置。[MAA 任务参数说明](https://docs.maa.plus/zh-cn/protocol/integration.html)

## 运行记录与续跑

日志和状态保存在当前 Windows 用户的 `%LOCALAPPDATA%\MAA-Daily` 下。官服游戏日以**北京时间 04:00** 为界。

| 位置 | 用途 |
| --- | --- |
| `logs\<游戏日>.log` | 查看版本、任务进度和具体报错。 |
| `runs\mumu-<编号>\<游戏日>\tasks.json` | 记录 MAA 已确认完成的任务。失败后再次运行会重新唤醒游戏，接着处理未完成的任务。 |
| `runs\mumu-<编号>\<游戏日>\success.json` | 确认整轮日常完成；`shutdown_finished_at` 记录关停完成时间。 |

同一游戏日再次启动，已完成的日常会自动跳过。如果只差关停，重试会补上这一步。续跑以整项任务为单位，中途退出时，正在执行的那一项可能从头再跑。每个 Windows 用户一次运行一个实例。更换账号或重建同编号实例时，应留意该编号已有的进度记录。

MAA 整包升级时，脚本会迁移 `config` 和 `data` 目录。完整的旧安装保存在安装目录旁的 `.<原目录名>.maa-daily-backup\installation`，可从中取回额外的自定义文件。

游戏操作与画面识别由 [MaaAssistantArknights](https://github.com/MaaAssistantArknights/MaaAssistantArknights) 提供，识别资源来自 [MaaResource](https://github.com/MaaAssistantArknights/MaaResource)。本仓库提供调用这些组件的脚本和任务配置。
