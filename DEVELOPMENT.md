# 开发与构建 · v1.8.0

本项目在 Windows 10/11 x64、.NET Framework 4.8、Haxe 4.3.7 上开发。仓库仅含项目自身源码与注明许可的本地服务，无原版游戏素材和个人存档。完整的游戏联机需自行具备合法、匹配的资源；不要将这些文件提交到 Git。

## 源码构建

在 PowerShell 中执行：

~~~powershell
git clone --branch feature/host-world-180 https://github.com/K1nomotoSakura/zmxy.git
Set-Location zmxy
.\source\build.cmd
if ($LASTEXITCODE -ne 0) { throw 'C# 构建失败' }
haxe -cp source -main Sync -swf runtime\Sync.swf -D swf-header=940:590:24:000000 -swf-version 32
if ($LASTEXITCODE -ne 0) { throw 'Haxe 构建失败' }
~~~

`source/build.cmd` 从项目代码编译 Launcher.exe、Coop.exe，并生成原创图标与不含原版内容的播放测试 SWF。Haxe 构建的是本项目自有同步桥，不包含原版游戏。

## 运行目录

如果使用 v1.8.0 launcher-only 启动器组件，已附对应运行时，不需要重复准备；源码构建时可自行从各项目官方发行渠道取得相同版本的第三方软件，并保持以下路径：

| 路径 | 内容 |
| --- | --- |
| `runtime/python/` | Python 3.14.11 Windows x64 嵌入式发行版，`python.exe` 位于该目录 |
| `runtime/ruffle/` | Ruffle 0.8.0 Windows x64 桌面版（项目校验 SHA-256：`9F92A16C183B947778E51A95AD2CFB0D4CC35C27D0B51D0DDACD5F6F21546EBA`） |
| `games/3/deploy/www/www.4399.com/ruffle/` | Ruffle Web 0.8.0 自托管构建，仅网页存档模式需要 |
| `games/3/run/` | 用户自己合法取得并有权使用的匹配原版游戏资源，须保留原目录结构 |
| `games/3/compat/` | 用户依法获得或自行准备的匹配兼容入口，联机所需 |
| `games/3/deploy/www/www.4399.com/` | 可选本地网页模式资源；仓库已包含独立的 offline.html 管理页面，不含 offline.swf 或游戏素材 |

请不要覆盖项目的源码、本地服务、原创同步桥或已存在的个人存档。资源校验值与内存补丁相互绑定，不能通过单改校验值解决不兼容。项目不提供本体下载或游戏资源提取工具。

执行 `.\一键配置.cmd --check` 检查运行环境，随后打开 `.\Launcher.exe`。未提供本体时可运行「测试播放」，不能进入原版三代或联机。切换到双人模式前要确认两边资源版本一致。

## 代码结构

- `source/Launcher.cs`、`Library.cs`：启动器、资源目录、调用播放器。
- `source/Scenery.cs`、`MakeDemo.cs`：原创界面与播放测试内容。
- `source/RoomUI.cs`、`DirectNet.cs`：联机界面、物理网卡直连。
- `source/Coop.cs`、`UdpLink.cs`：TCP/TLS、UDP 输入、去重及连接生命周期。
- `source/Sync.hx`、`MobSync.hx`、`LootSync.hx`：本地预测、房主状态、怪物、战利品、切关同步。
- `runtime/local3/`：本机 Python 服务、同步桥接与兼容处理；不会在磁盘改写用户原始游戏 SWF。

## 回归测试

在独立目录运行，不使用正式存档。若缺少游戏文件，真实游戏专用测试应跳过或报告资源缺失，不能将其视作通过。

~~~powershell
$csc = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /codepage:65001 /define:DIRECT_TEST /main:UdpLinkTests /out:UdpLinkTests.exe source\Coop.cs source\RoomUI.cs source\Library.cs source\DirectNet.cs source\UdpLink.cs source\UdpLinkTests.cs
if ($LASTEXITCODE -ne 0) { throw '传输测试编译失败' }
.\UdpLinkTests.exe
if ($LASTEXITCODE -ne 0) { throw '传输测试失败' }
.\runtime\python\python.exe -I -B -c "import sys,unittest;sys.path.insert(0,'runtime/local3');unittest.main(module=None,argv=['tests','test_offline_server','test_guest_world'])"
~~~

测试代码覆盖回环传输、乱序与重放、UDP 回退、模拟 STUN、本地存档服务、资源校验。用合法资源做真实双端测试时，可先由房主与好友在同一台机器使用 `127.0.0.1`、相同 TCP 端口以及 UDP=0，跑通纯 TCP 后再开启 UDP。保留 24 Hz 游戏逻辑，关闭旧程序后再升级。不要使用本机 HTTP 服务作为公网端口。

v1.8.0 兼容握手为 8、物理直连握手为 9、游戏消息 proto=180，邀请前缀 ZM18。新增不兼容协议时须同步调整两端。

## 提交与发布

先在功能分支开发，检查 diff 与测试结果，再向 main 发起合并请求。仅发布项目本身与许可允许再分发的依赖项，禁止打包游戏 SWF、媒体资源、个人存档、密钥或日志；源码构建、本地 QA、公共发布目录分开。完整游戏目录不是发布物。
