@echo off
set CSC="C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist %CSC% (
    echo Error: .NET Framework 4.x C# compiler not found at %CSC%
    pause
    exit /b 1
)
%CSC% /nologo /target:winexe /optimize+ /out:"%~dp0XboxControllerStudio.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "%~dp0src\XboxControllerStudio.cs"
if %ERRORLEVEL% neq 0 (
    echo Build failed.
    pause
    exit /b 1
)
echo Build succeeded: XboxControllerStudio.exe
