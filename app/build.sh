#!/usr/bin/env bash
# Builds dist/HotspotShare.exe and runs the checks. Usage: bash build.sh <folder for the test pictures>
set -e; cd "$(dirname "$0")"; mkdir -p ../dist "$1"; export MSYS_NO_PATHCONV=1
F='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'; M='C:\Windows\System32\WinMetadata'
R="-nologo -optimize -platform:x64 -codepage:65001 -r:$F\\WPF\\PresentationCore.dll -r:$F\\WPF\\PresentationFramework.dll -r:$F\\WPF\\WindowsBase.dll -r:$F\\System.Xaml.dll -r:$F\\System.Runtime.dll -r:$F\\System.Windows.Forms.dll -r:$F\\System.Drawing.dll -r:$F\\System.Management.dll -r:$F\\System.ServiceProcess.dll -r:$F\\System.Runtime.InteropServices.WindowsRuntime.dll -r:$M\\Windows.Networking.winmd -r:$M\\Windows.Foundation.winmd -resource:MainWindow.xaml,MainWindow.xaml -resource:WinDivert.dll,WinDivert.dll -resource:WinDivert64.sys,WinDivert64.sys -resource:WinDivert-LICENSE.txt,LICENSE.txt"
CSC=/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe
ICON=""; [ -f app.ico ] && ICON="-win32icon:app.ico"
$CSC $R -target:winexe -win32manifest:app.manifest $ICON -out:"${OUT:-../dist/HotspotShare.exe}" App.cs Hotspot.cs TtlFix.cs Driver.cs Motion.cs Qr.cs Log.cs
$CSC $R -target:exe -main:Test -out:test.exe Test.cs App.cs Hotspot.cs TtlFix.cs Driver.cs Motion.cs Qr.cs Log.cs
./test.exe "$1"; ls -la ../dist
