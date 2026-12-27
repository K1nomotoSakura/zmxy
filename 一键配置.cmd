@echo off
setlocal
chcp 65001 >nul
pushd "%~dp0" || exit /b 1
echo 正在检查 Windows 运行环境和本地播放器...
if not exist "%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll" (
    echo 请使用带有 .NET Framework 4.8 的 64 位 Windows 10 或 Windows 11。
    goto failed
)
if not exist "Launcher.exe" (
    echo 缺少 Launcher.exe，请先完整解压压缩包。
    goto failed
)
echo 正在验证随包 Python 和三代运行模块...
"runtime\python\python.exe" -I -B -c "import sys;sys.path.insert(0,'runtime/local3');import host,ssl,json,secrets,base64,guest_world;from pathlib import Path;compile(Path('runtime/local3/sync.py').read_bytes(),'sync.py','exec');p=Path('games/3/run/gamefile.swf');p.is_file() and guest_world.prepare(p.read_bytes(),True);print('Python',sys.version.split()[0],'OK')"
if errorlevel 1 (
    echo 随包 Python、联机模块或三代本体版本不匹配，请重新解压同版完整包。
    goto failed
)
start "" /wait "Launcher.exe" --setup
if errorlevel 1 (
    echo 请检查运行目录是否可写，并从原始压缩包恢复 runtime 文件夹。
    goto failed
)
"runtime\ruffle\ruffle.exe" --version
if errorlevel 1 goto failed
echo 配置完成，已准备好三个篇章目录和本地存档目录。
if /i not "%~1"=="--check" start "" "Launcher.exe"
popd
exit /b 0
:failed
echo 配置失败，原有游戏文件和存档未被删除。
if /i not "%~1"=="--check" pause
popd
exit /b 1
