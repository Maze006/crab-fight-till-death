@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -optimize+ -unsafe -platform:x64 -out:"%TEMP%\crab-tests.exe" src\Fight.cs src\Brain.cs src\Json.cs src\Settings.cs src\Trainer.cs src\Canvas.cs src\Show.cs src\Painter.cs tests\Tests.cs && "%TEMP%\crab-tests.exe"
