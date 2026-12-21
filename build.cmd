@echo off
rem Builds "Crab Fight.exe" and its one-click installer with the C# compiler that comes with Windows.
cd /d "%~dp0"
set CSC="%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -optimize+ -unsafe -platform:x64 -target:winexe -win32manifest:src\app.manifest -win32icon:src\crab.ico
%CSC% -out:"Crab Fight.exe" src\Version.cs src\Fight.cs src\Brain.cs src\Json.cs src\Settings.cs src\Trainer.cs src\Coach.cs src\Canvas.cs src\Show.cs src\Painter.cs src\Picture.cs src\Overlay.cs || exit /b 1
if not exist fighters.dat copy src\starter.dat fighters.dat >nul
%CSC% -out:CrabFightSetup.exe "-resource:Crab Fight.exe,Crab Fight.exe" -resource:src\starter.dat,fighters.dat src\Version.cs src\Setup.cs
