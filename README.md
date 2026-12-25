# 造梦西游本地启动器 v1.7.0

Windows 本地启动器及第三代双人联机工具。两端分别运行 Ruffle，房主管理联机存档。支持物理网卡直连和兼容模式。

## 下载与联机

[下载 v1.7.0 完整包](https://github.com/K1nomotoSakura/zmxy/releases/tag/v1.7.0)。请把 Release 中的 **4 个分卷**（从 `zmxy-v1.7.0-win64-full.zip.001` 到 `.004`）全部下载到同一目录，保留原名，用 7-Zip 或 Bandizip 打开 `.001` 并解压一次。也可按发布页说明在 Windows 命令提示符中合并后解压。GitHub 自动生成的 Source code 压缩包仅包含源码。

完整包包含三代本体、Ruffle 和 Python。一、二代需自行导入。解压后运行「一键配置.cmd」，再打开 Launcher.exe。双方均需使用 v1.7.0，不要用旧版加入新版房间。

已有 TCP 穿透时，选穿透模式，双方 UDP 端口填 0 即可。混合模式由 TCP 承载完整消息，UDP 并行加速按键。打洞需双方主动开启并提供 STUN 地址，可能暴露公网地址。TCP 断开后仍需重开房间。更多细节见 [双人联机说明](双人联机.txt)。

## 构建

在 Windows 10 或 11 x64 上准备 .NET Framework 4.8 和 Haxe 4.3.7，在仓库根目录的命令提示符运行

~~~bat
source\build.cmd
cd source
haxe -main Sync -swf ..\runtime\Sync.swf -D swf-header=940:590:24:000000 -swf-version 32
cd ..
~~~

第一步生成 Launcher.exe、Coop.exe、检查用 SWF 和图标。第二步生成双端联机用的 Sync.swf。

## 运行所需文件

源码仓库不含游戏本体、个人存档或预编译运行环境。已有同版本完整包时，可将以下目录放回对应位置，再运行「一键配置.cmd」。

- runtime/ruffle 和 runtime/python 分别提供播放器与 Python。完整包采用 Windows x64 嵌入式 Python。
- games/3/run 和 games/3/compat 放置本地游戏资源和兼容入口。网页模式还需要 games/3/deploy/www/www.4399.com/ruffle。
- data 由运行时管理，单人及房主联机存档请单独备份。

详见 [使用说明](使用说明.txt) 和 [双人联机](双人联机.txt)。上述两份说明针对完整包。联机时只向可信好友分享房间码，房主会传送整个联机存档。

## 代码与依赖

- source 包含 C# 启动器、联机大厅、网络传输、Haxe 同步层和工具箱脚本。
- runtime/local3 包含本机服务及存档工具。第三方来源与许可见 [NOTICE](runtime/local3/NOTICE.txt) 和 [LICENSE](runtime/local3/LICENSE)。
