# SecondLife · 清溪渡口

[获批规划快照](docs/Plan.md)

[开发进度](docs/Progress.md) · 渡口开发场景，验证固定时钟、居民任务、模型接入和暂停恢复。默认 500 名测试居民有独立状态，按所在街区显示居民，每页最多 100 人。当前采用 Godot 正交三维场景与程序合成音效。美术与长期社会模拟仍在开发，食物、寿命和物价为测试参数。

![清溪渡口开发版实机画面](docs/Waterfront.png)

## 启动

当前 Mac 可直接运行 `./Play.command`。新机器需要安装 .NET 8 SDK 和 Godot 4.4.1 .NET 版。Windows 或 macOS 在仓库根目录执行 `dotnet build Game`，用 Godot .NET 打开 Game/project.godot 并按 F6 运行 Town.tscn，或用 F5 运行项目。

点击地面或用方向键移动。走近居民，点击输入框并按回车说话。默认模式显示固定回复，不访问网络。世界每运行 30 秒、模型暂停和正常退出时保存到 Godot 用户目录的 demo.db。模型模式使用独立的 town.db。关闭后不计时。

## 渡口两日试玩

- 顶部选择渡口、茶铺、集市、工坊、东巷、西巷、田间或河湾。沿道路每 5 秒走一段。点击居民靠近，金色标记表示当前对象。换页可找同区其他人。
- 每天可在渡口向营业的船家卸货一次，得 12 文。茶铺或集市可向有余粮的营业者买饭，初始每份 5 文，之后按每日供需浮动。吃饭降低饥饿。东巷或西巷可入睡，睡眠持续 20 分钟，期间镇上照常运行，无法操控或跳过。
- 固定回复模式可对成年居民输入「明早来茶铺帮忙，八十文」或「明早去河湾钓鱼吗」（不带引号）。次日七时到对应街区，帮工完成后靠近本人点击付薪。真实模型可决定是否接受和赴约。对话和赴约判断均消耗模型请求。
- 约定栏显示当前居民的约定。模型模式中借出或合伙需到场并点击交付，按显示金额一次支付。借款人有还款意愿和足够现钱时可点还款。交易会写入存档。可协商改到次日另一整点。借款人愿意还款但手头不足时，按可用金额部分偿还，约定栏显示余额。

## 迁徙、传承与建设

模型规划可以选择迁居、返乡、传话、伐木、筹建铺面或水磨、施工、磨粉、加入商会和赊粮等行动。材料、在场人员、意愿和现钱会影响结果。固定回复演示主要用于对话和时钟验证，默认居民不会主动提出这些计划。

玩家饥饿达到 72 或达到当前测试寿命后，时钟暂停。可以选择符合条件的在世子女，或转世到另一户人家。前者延续子女自己的经历，后者从零岁开始。选择后沿用同一存档，继续原来的城镇时间。旧版数据库升级前另存完整 SQLite 备份，版本 0 另保留第 100 槽快照。

## 设置与存档

右上角“设置与诊断”可控制游戏音量、居民姓名和模型并发。每两秒更新帧耗时 P95。还可查看模型积压、计费、粮价、人口与图纸数。打开窗口时世界照常运行。模型、价格及预算仍用下方环境变量配置。

“备份当前进度”保存独立数据库。“恢复最近备份”需再次点击确认，先备份现状，再恢复最近一次手动快照。自动升级副本为 *.upgrade.db，恢复前副本为 *.before-restore.db，均在当前世界旁边。费用账本独立，不随回档重置。请妥善保管含对话内容的备份。

## 本地开发包

`.tools/build/SecondLife-macOS.zip` 解压后运行 SecondLife.app。Windows 包需解压整个目录并保留 exe、pck 和数据目录。在 .tools/build 也可找到 SecondLife-macOS.pkg（安装到 /Applications）和 SecondLife-Setup-x64.exe（按用户安装，开始菜单启动，可通过系统卸载）。仅供开发测试，macOS 使用本机临时签名，未经公证，Windows 未签名。测试时可附加 `-- --memory` 使用内存存档。

在当前 Mac 上运行 `./Tests/Export.command` 可重新导出并验证。需要项目内的 .NET 8、Godot 4.4.1 .NET、对应版本官方模板包中解到 .tools/templates 的 macos.zip、windows_release_x86_64.exe 和控制台模板。另需 .tools/makensis/3.13 下的 NSIS、macOS 的 pkgbuild、ditto 和 codesign。脚本验证 macOS 本机启动及 Windows 文件结构。实际 Windows 运行仍待验收。

## 模型开发接口

设置 SL_MODEL 为模型名后启动。默认连接本机 Ollama 的 http://127.0.0.1:11434/api/generate 。其他服务可设置 SL_ENDPOINT 为完整的 HTTPS Chat Completions 地址，SL_API_KEY 仅从进程环境读取。请勿将密钥写入仓库。远程服务会收到人物状态和对话。

当前只供开发测试。模型模式默认每次启动最多发起 20 次请求，可通过 SL_MAX_REQUESTS 修改。失败请求也计数，重新启动重置。次数限制与每日预算同时生效。500 人每现实小时排入 1,000 个后台任务，另计对话。SL_CONCURRENCY 控制并发数（默认 4，范围 1～16）。同一居民串行，玩家对话按发送顺序优先，每连续三次对话后给可运行的后台任务一次机会。无效回复、请求超时或服务不可用时世界暂停。恢复服务后按重试。睡眠、赴约判断也使用同一模型和预算。

状态栏每秒更新并发数、待办峰值、最老未完成任务的年龄、当前逾期数和今日费用。待办包含执行中的请求。开发期按运行中的世界秒计时，对话满 5 秒、后台满 300 秒标记逾期，任务继续保留。部分请求失败时取消其余在途请求，未结算的费用仍可能占用预算。

### 每日预算

远程模型须设置 SL_DAILY_LIMIT（每日金额）、SL_INPUT_PRICE 和 SL_OUTPUT_PRICE（每百万输入、输出词元单价）。使用同一币种和非负十进制数，小数点用英文句点。本机回环地址默认免计费，设置 SL_DAILY_LIMIT 后同样要求两项单价。配置缺失时暂停，补齐后重启并重试。

按本机日期在 Godot 用户目录 usage.db 共享账本，换模型和读档保留用量。发送前按提示 UTF-8 字节数加 128 估算输入，输出上限为 512 词元。按服务商返回用量结算，超时或缺少用量时保留预估额。余额不足时暂停，次日可重试。估算可能偏离实际账单，不能保证服务商扣费上限。

## 百年创世开发入口

模型模式设置整数 SL_WORLD_SEED 后启动，每个种子使用独立的 history-种子.db。SL_START_AGE 选择非负起始年龄（默认 18），首次创建时固定。未指定种子时保留原开发场景。已有种子直接读档，中断后使用同一种子继续。

完整首轮预计 132 次请求（地理、130 期历史、生平），与游玩共享 SL_MAX_REQUESTS，默认 20 次会中途暂停。计费模式另需 SL_GENESIS_LIMIT，按种子跨日累计，与每日上限同时生效。重启可调整额度。远程模型会收到生成的区域、家庭、近期史事、角色个人见闻和最近六轮本人对话。正式付费前请核对价格和预算。

## 验证

`dotnet run --project Tests` 使用固定回复和模拟 HTTP，按测试场景推进逻辑时间，不是持续一小时的硬件性能测试。Mac 可用 `./Play.command --headless --quit-after 5 -- --smoke` 做无窗口检查，使用内存存档，成功输出 TOWN_READY。

macOS 可运行 `python3 Tests/GenesisSmoke.py`，使用临时回环 HTTP 模拟服务和内存存档验证客户端创世，成功输出 GENESIS_READY。

### 0.3.0 开发包与本机推理

游戏内打开「见闻与账簿」查看议案、本世约定、个人收支和对话。支持 JSON Schema 的 Chat Completions 服务可设置 `SL_JSON_SCHEMA=1` 限定输出结构。默认关闭，Ollama 原生接口不使用此开关。

本机 Mac 已准备 .tools 内的 llama.cpp 与 Qwen2.5-1.5B-Instruct Q4_K_M。它们不随游戏发布。下列命令只供开发测试，使用回环地址、临时服务与内存世界，直接请求本机模型，不计入游玩预算。两个参数依次是加速游戏日数和串行问候次数。

```sh
./Tests/LocalModel.command 2 0
./Tests/LocalModel.command 0 100
SL_LIVE_SECONDS=3600 ./Tests/LocalModel.command 0 0
```

真实时钟模式每秒推进一次，按 8 路容量持续派发，结束再排空队列。它只运行模拟核心。窗口性能、音频和长时间交互需另验。

在已准备导出模板和 NSIS 的 Mac 上运行 `./Tests/Export.command`，四份产物与校验清单位于 .tools/build。Windows 测试机将两个 Windows 文件与清单放在同一目录后执行 `./Tests/WindowsAcceptance.ps1 -Build C:\SecondLifeBuild`。脚本在临时目录启动便携包并保留日志，不执行安装。签名版加 `-RequireSignature`。签名、安装升级、存档保留与卸载仍需独立验收。

### 0.4.1 验收入口

- `dotnet run --project Tests -- --year` 以合成丰歉和投票验证全年资金、库存、轮换赶集和政权交接。只在独立测试程序中推进时间。
- `./Play.command --resolution 1920x1080 --audio-driver Dummy --quit-after 1600 -- --market-test` 使用独立内存世界和固定回复。预热 120 帧后采样 1,200 帧，核对同屏 100 人，检查 MARKET_SAMPLE 及退出状态。导出的游戏也可传入同样参数。
- 导出后执行 `./Tests/VerifyPackages.command` 比对两个 ZIP 与安装包的游戏文件、版本、macOS 双架构和应用签名。Windows 原生运行仍需在目标机复测。

![清溪集市实机](docs/Market.png)

在已准备本地模型的 Mac 上复现严格连续测试，保持交流供电。下面的命令临时保持系统唤醒，使用独立端口和内存世界，覆盖该端口上一次的测试日志。

```sh
SL_STRICT_CLOCK=1 SL_LIVE_PORT=18420 SL_LIVE_SECONDS=3600 caffeinate -is ./Tests/LocalModel.command 0 0 > .tools/llm/hour.log 2>&1
python3 Tests/AuditHour.py .tools/llm/hour.log .tools/llm/secondary/server.log
```

验收脚本核对 60 个分钟采样、1,000 次服务端调用、UTC 与单调计时差，以及相邻完成间隔。10 秒间隔是本次匀速负载的连续性检查阈值。
