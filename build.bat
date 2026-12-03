@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo Error: .NET Framework 4.0 csc.exe not found.
    exit /b 1
)

echo Building QuickWifiTray.exe...
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:app.ico /out:QuickWifiTray.exe /reference:System.Windows.Forms.dll,System.Drawing.dll,System.dll QuickWifiTray.cs

if %ERRORLEVEL% NEQ 0 (
    echo Build failed!
    exit /b %ERRORLEVEL%
)

echo Build succeeded: QuickWifiTray.exe
endlocal
