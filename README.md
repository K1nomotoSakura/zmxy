# 造梦西游本地启动器 · 开发交接 · v1.8.0 实验版

Windows x64 启动器，当前可运行《造梦西游 3》单人和双人模式。一、二代只有导入入口。双人模式中，两台电脑各自运行 Ruffle 和原版 24 帧逻辑，由房主负责选关、存档和状态校正。网络上传输按键、事件和状态，画面与声音由本机生成。

**首次接手建议先跑通 v1.8.0 的纯 TCP 双端，再改一个模块。** 这样遇到不同步时，可以先排除穿透和 UDP 的影响。

[下载 v1.7.0 参考包](https://github.com/K1nomotoSakura/zmxy/releases/tag/v1.7.0) · [对应源码](https://github.com/K1nomotoSakura/zmxy/tree/v1.7.0) · [玩家说明](使用说明.txt) · [双人联机与更新记录](双人联机.txt)

## 本版的联机边界

双方需使用同一版本。房主的 Flash 实例承担游戏逻辑和存档，客机在本机渲染并预测操作。玩家角色阵亡不会关闭房主进程。P1 阵亡后 P2 可继续战斗，结算操作仍归房主。游戏窗口和大厅都要保持运行。

- [sync.py](runtime/local3/sync.py) 在联机启动时校验随包游戏。只有加入方使用 `--replica`。[guest_world.py](runtime/local3/guest_world.py) 只修改内存副本，保留磁盘上的游戏文件。两端均通过原版加载路径提前加载年兽素材。单人路径不经过该模块。
- 客机停用常规刷怪计时、拦路点自动放行、第一关飞鸟和年兽的独立生成，以及基础怪物 AI 和本地扣血。房主每个逻辑帧发送完整怪物表和拦路点。客机按关卡和网络 ID 匹配，缺怪时调用原版工厂。收到死亡后再执行原生死亡流程。换本体后需要重新确认所有方法与偏移，不能只换校验值。
- [Sync.hx](source/Sync.hx) 仅在收到本关有效胜利选择、旧帧处理完毕且结算页仍缺失时，补走一次原版胜利流程。不会凭本地计时宣布通关。
- 特殊召唤、独立关卡脚本、弹道、部分复活道具和特效仍依赖本地游戏。完整怪物表会增加带宽。公网丢包、长局和全部 Boss 需要继续实测。该设计没有独立常驻服务器，房主关闭游戏会中断会话。

## 1. 从空目录到能运行

### 准备两个目录

先确认自己的 GitHub 账号有这个私有仓库的访问权限。能浏览代码、打开上面的 Release 并下载附件即可开始。推送分支需要写权限。若链接显示 404，先核对登录账号和仓库邀请。

- **参考版**用来对照问题。把 Release 中的 `zmxy-v1.7.0-win64-full.zip.001` 到 `.004` 四卷放在同一目录，用 7-Zip 或 Bandizip 打开 `.001`，解压一次。保留解压得到的 `离线启动器` 原样。可先运行其中的 `一键配置.cmd` 和 `Launcher.exe`。
- **开发版**用 Git 克隆，所有修改放在这里。GitHub 的 Source code 压缩包与 Git 工作树均不带游戏本体、Python 和 Ruffle。完整包内的 `source` 是发布时快照，直接覆盖开发目录会冲掉后续修改。

下面的命令使用 **Windows PowerShell**。在准备放项目的父目录中运行。先把 `$bundle` 改成参考版里能看到 `Launcher.exe` 的目录。

~~~powershell
git clone https://github.com/K1nomotoSakura/zmxy.git
Set-Location zmxy
git switch -c dev/first-change
$bundle = 'D:\zmxy-release\离线启动器'
$dirs = @(
  'runtime\python',
  'runtime\ruffle',
  'games\3\run',
  'games\3\compat',
  'games\3\deploy\www\www.4399.com\ruffle'
)
foreach ($dir in $dirs) {
  $from = Join-Path $bundle $dir
  if (!(Test-Path -LiteralPath $from -PathType Container)) { throw "缺少 $from" }
  if (Test-Path -LiteralPath $dir) { throw "目标已存在，请先检查 $dir" }
  Copy-Item -LiteralPath $from -Destination $dir -Recurse -ErrorAction Stop
}
git status --short
~~~

这段复制命令用于首次克隆。复制后 Git 应无改动。若要复现发布时的版本，可在新克隆后把建分支命令改成 `git switch -c repro/v1.7.0 v1.7.0`。无需复制参考版的存档、可执行文件或 `runtime/local3`。

### 编译并启动

开发环境为 Windows 10/11 x64、.NET Framework 4.8（含 WPF 和 Framework64 下的 C# 编译器）、Haxe 4.3.7。把 `haxe.exe` 所在目录加入 PATH。启动器使用包内 Python，配置脚本不安装 Haxe。以下命令均从仓库根目录开始，编译前先关掉开发版游戏和大厅。

~~~powershell
haxe --version
.\source\build.cmd
if ($LASTEXITCODE -ne 0) { throw 'C# 构建失败' }
haxe -cp source -main Sync -swf runtime\Sync.swf -D swf-header=940:590:24:000000 -swf-version 32
if ($LASTEXITCODE -ne 0) { throw 'Haxe 构建失败' }
.\一键配置.cmd --check
if ($LASTEXITCODE -ne 0) { throw '运行环境检查失败' }
.\Launcher.exe
~~~

| 修改了什么 | 重新运行哪一步 | 产物或生效方式 |
| --- | --- | --- |
| C# 界面、传输、游戏入口 | `source\build.cmd` | 生成 `Launcher.exe`、`Coop.exe`、`runtime/check.swf` 和图标 |
| 任意 Haxe 同步代码 | 上面的 `haxe` 命令 | 生成 `runtime/Sync.swf`。只运行 C# 构建会继续加载旧 SWF |
| `runtime/local3/*.py` | 关闭对应游戏和本地服务后重开 | 由随包 Python 直接加载 |
| 新增 C# 文件 | 同时修改 [build.cmd](source/build.cmd) | 两个程序各自显式列出编译文件 |

`--check` 只检查环境，不会验证双人同步。若提示播放器损坏，先从同版完整包恢复 Ruffle，并核对 [Library.cs](source/Library.cs) 中的校验逻辑。不要随意替换游戏 SWF，兼容入口和内存补丁依赖特定版本。

## 2. 第一次联调，先在本机开两个大厅

用开发目录下的独立测试档，先关闭已有游戏。普通大厅会读写该目录的正式联机档。需要保留进度时先备份 `data`。

1. 启动两次 `Coop.exe`，房主选“创建世界”，好友选“加入世界”。两边都选“穿透 / 虚拟局域网”，在“设置 UDP”里填 `0`，不勾选打洞。
2. 房主监听 `127.0.0.1`，TCP 填一个空闲端口，如 `28630`，创建房间并复制房间码。
3. 客机的好友地址填 `127.0.0.1`，TCP 同样填 `28630`，粘贴房间码并加入。重建房间后必须重新复制房间码。
4. 两个 Ruffle 窗口都显示在线后，房主选择双人并进入第一关。聚焦客机，用 WASD 移动、J 攻击、K 连跳，F8 对比 FAST 和 SYNC。
5. 对照双方怪物数量、拾取者和背包。房主点“下一关”，确认双方进入同一关后，再试失败重开和返回地图。
6. 第二轮双方把 UDP 填为另一个空闲端口，如 `28631`。观察大厅是否显示 TCP+UDP。也可故意让客机填一个未监听的 UDP 端口，确认 TCP 仍能继续游戏。

本机回环只验证程序行为。真实穿透时，房主填本机监听端口，好友填穿透域名和外部端口。已有单条 TCP 隧道时双方 UDP 填 `0`。留空表示沿用 TCP 的端口号。两种网络协议各自需要可达的路径。

## 3. 从现象找到代码

~~~text
房主 Ruffle ↔ 房主 sync.py ↔ 房主 Coop.exe
                                  ↕ TCP/TLS，另可用 UDP 提前送达输入
客机 Ruffle ↔ 客机 sync.py ↔ 客机 Coop.exe
~~~

每台电脑上，Ruffle 通过本机 HTTP 与 Python 交换数据，C# 通过标准输入输出连接 Python。联机时请求的 `launcher.swf` 由 [sync.py](runtime/local3/sync.py) 映射到 `runtime/Sync.swf`，后者再请求 `original.swf` 加载 `games/3/compat/launcher.swf`。其余游戏资源主要从 `games/3/run` 读取。调试联机优先从这个入口追踪。

| 现象或改动 | 首先查看 | 关键位置 |
| --- | --- | --- |
| 入口识别、选择版本、播放器启动 | [Launcher.cs](source/Launcher.cs)、[Library.cs](source/Library.cs) | `Entry`、`Prepare`、`LocalSite` |
| 开房、粘贴邀请、网卡或地址错误 | [RoomUI.cs](source/RoomUI.cs)、[DirectNet.cs](source/DirectNet.cs) | `Lobby`、`GetDirect`、`GetPunch` |
| TLS 证书错误、存档传输、进程退出 | [Coop.cs](source/Coop.cs) | `Room`、`Guest.Connect`、`Match.Run` |
| UDP 不通、重复按键、穿透回退 | [UdpLink.cs](source/UdpLink.cs) | `InputLane`、`UdpLink.Negotiate`、`StunDiscovery` |
| 连跳被拉回、技能响应迟 | [Sync.hx](source/Sync.hx) | `sampleInput → applyRemote → accept → retainArc → fix` |
| 房主有怪，客机缺怪或多怪 | [MobSync.hx](source/MobSync.hx)、[Sync.hx](source/Sync.hx) | `identify`、`apply`、`create`、`syncMonsters` |
| 双方掉落不同、拾取重复 | [LootSync.hx](source/LootSync.hx) | `capture`、`apply`、`grant`、`finishFrame` |
| 结算卡住、切关后失去控制 | [Sync.hx](source/Sync.hx) | `beginLevel`、`waitLevel`、`playResult`、`detach` |
| 单人服务、时装、Boss 掉落开关 | [host.py](runtime/local3/host.py)、[outfit.py](runtime/local3/outfit.py)、[boss_drop.py](runtime/local3/boss_drop.py) | 区分资源缺失、路径映射和加载时补丁 |
| 工具箱文字和字体 | [toolbox_zh.py](source/toolbox_zh.py)、[toolbox_font.py](source/toolbox_font.py) | 独立资源处理脚本，常规构建不会自动运行 |

### 修改联机时要保留的行为

- **输入有两条路径，只执行一次。** TCP/TLS 始终传送完整可靠流。可选 UDP 提前发送纯按键批次，按顺序去重。菜单、存档、怪物、掉落和结算仍走 TCP。改输入 JSON 字段时同时检查 `InputLane.Classify`，否则可能仍能玩，实际却只走 TCP。
- **区分角色预测和游戏结果。** FAST 对照按键序号和跳跃历史，SYNC 等待房主状态。比较同一时刻的轨迹，避免拿旧高度直接覆盖当前二段跳。不要为补帧重复调用整段战斗逻辑，伤害、音效和拾取都有副作用。
- **切关有独立编号。** 重试同一关也会增加 `epoch`。房主等待客机确认关卡，客机等本关首帧。丢弃过时战斗帧前，先处理其中已确认的拾取。不要简单清空整个队列。
- **版本号分层。** v1.8.0 的兼容握手为 `8`，物理直连为 `9`，游戏消息 `proto` 为 `180`，邀请前缀为 `ZM18`。若变更不兼容格式，同步检查 `DirectGreeting`、收发两端和测试样例。双方使用相同构建。
- **保持 24 Hz。** 原版游戏的物理、动作和计时依赖帧推进。直接提高 SWF 帧率会改变游戏速度。

## 4. 回归测试与排障

### 仓库自带的测试

以下 PowerShell 命令从根目录运行。传输测试只使用本机回环；Python 测试覆盖离线服务及存档处理。两者都不替代实际双人战斗。

~~~powershell
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /codepage:65001 /define:DIRECT_TEST /main:UdpLinkTests /out:UdpLinkTests.exe source\Coop.cs source\RoomUI.cs source\Library.cs source\DirectNet.cs source\UdpLink.cs source\UdpLinkTests.cs
if ($LASTEXITCODE -ne 0) { throw '传输测试编译失败' }
.\UdpLinkTests.exe
if ($LASTEXITCODE -ne 0) { throw '传输测试失败' }
.\runtime\python\python.exe -I -B -c "import sys,unittest;sys.path.insert(0,'runtime/local3');unittest.main(module=None,argv=['tests','test_offline_server','test_guest_world'])"
~~~

[UdpLinkTests.cs](source/UdpLinkTests.cs) 覆盖输入重放、丢失、乱序、IPv4/IPv6 回环、禁用 UDP、端口冲突、不可达和模拟 STUN。[离线服务测试](runtime/local3/test_offline_server.py) 使用临时数据。**正式构建不要定义 `DIRECT_TEST` 或 `pairtest`。** 原开发机的双实例自动操作脚本和验收日志未随仓库发布。若需要复现那套自动化，请向维护者索取 `170合并验收/测试脚本`，并单独准备测试存档。

### 排障顺序

| 症状 | 首先确认 |
| --- | --- |
| 远程证书无效 | 房间码是否来自仍在监听的房间，公网映射是否指向这台房主。不要关闭证书校验 |
| TCP 连得上但 UDP 无加速 | 检查双方 UDP 端口设定与映射，再看大厅的 UDP RTT 和提前输入批次。回环下 TCP 可能先到 |
| RTT 正常，ACK 升高 | ACK 还包含输入采样、队列和游戏帧等待。对照 FAST/SYNC，记录双方是否失焦、暂停或打开背包 |
| MOBS DIFF / LOOT DIFF / HERO DIFF | 记录双方关卡、波次、角色、物品名和首次分歧时间。先保留房主备份，避免覆盖正确进度 |
| 切关或重试卡住 | 对比双方 LOAD、READY 的关卡编号与 epoch，查看旧帧是否挡住结算操作。详细帧跟踪需要测试构建 |

传输异常时查看 `data/host-net.log` 和 `data/guest-net.log`。报告问题时附双方版本、网络模式、复现步骤、期望结果和实际结果。分享前去掉房间码、邀请、地址、令牌和存档内容。

## 5. 数据边界和后续工作

- 单人存档位于 `data/game3/saves/`。房主联机档位于 `data/sync3/host/saves/127.0.0.1/launcher.swf/zmxy3_offline.sol`。关闭游戏后再备份。连接时会把**整个联机档的全部档位**给客机，客机正常退出时清理临时档。只邀请可信好友。
- `8765`、`8783` 和 `8860–8889` 是本机服务端口，勿映射到公网。可选 IPv4 打洞须双方主动开启，STUN 服务和对方会获知公网端点。没有默认 STUN 服务，打洞失败时保留 TCP。
- **已知限制**包括特殊 Boss 多阶段技能、宠物与任务回调、同名装备的随机属性和堆叠物品归属。优先补“同名两件、两人分别拾取、立即切关”的回归用例。当前 TCP 断开仍需重开房间，UDP 回退不能恢复已中断的对局。
- 仓库包含启动器与同步层源码，**不包含完整原版 AS3 工程**。若要追踪原生怪物工厂或装备内部行为，需另备匹配版本的游戏源码资料。原开发机的参考归档是 `Zaomeng-Xiyou-3-main.zip`，其中的 `src_gamefile/scripts/` 可用于查阅反编译文本。第三方服务代码的来源和许可见 [NOTICE](runtime/local3/NOTICE.txt) 与 [LICENSE](runtime/local3/LICENSE)。

## 6. 提交与发布

1. 在功能分支提交，先看 `git status --short` 和 `git diff --cached --stat`。[.gitignore](.gitignore) 默认忽略未列出的路径；新测试目录、文档或资源若没有出现，用 `git check-ignore -v 文件路径` 检查规则。
2. 有写权限时用 `git push -u origin HEAD` 推送当前分支，再向 `main` 发起合并请求。说明是否修改了协议、双方是否需同时升级，以及跑过哪些测试。
3. 发布前从干净目录构建，补齐上面的运行资源，更新版本和说明。只打包发布文件，排除 `data/`、`.git/`、测试程序、密钥和日志。把源码提交打标签，完整包放私有 Release，并写明分卷、校验值和兼容版本。
