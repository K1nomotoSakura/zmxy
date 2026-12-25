# 造梦西游本地启动器 v1.6.11

Windows 本地启动器及第三代双人联机工具。两端分别运行 Ruffle，房主管理联机存档。支持物理网卡直连和兼容模式。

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
