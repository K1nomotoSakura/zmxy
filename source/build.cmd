@echo off
setlocal
pushd "%~dp0.."
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "REFS=/reference:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll"
"%FX%\csc.exe" /nologo /codepage:65001 /lib:"%FX%\WPF" %REFS% /out:source\MakeDemo.exe source\MakeDemo.cs source\Scenery.cs || exit /b 1
source\MakeDemo.exe || exit /b 1
"%FX%\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /platform:x64 /win32icon:source\logo.ico /out:Launcher.exe /lib:"%FX%\WPF" %REFS% source\Launcher.cs source\Library.cs source\Scenery.cs
if errorlevel 1 exit /b 1
"%FX%\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /platform:x64 /win32icon:source\logo.ico /out:Coop.exe source\Coop.cs source\RoomUI.cs source\Library.cs source\DirectNet.cs source\UdpLink.cs
set result=%errorlevel%
popd
exit /b %result%

