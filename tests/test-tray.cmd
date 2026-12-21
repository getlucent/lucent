@echo off
setlocal
pushd "%~dp0..\source" || exit /b 1
call :run %*
set "RESULT=%ERRORLEVEL%"
popd
exit /b %RESULT%

:run
set "FRAME=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
rem Going to the tray and coming back, watched on the real screen. Argument: a folder for pictures.
"%FRAME%\csc.exe" /nologo /target:exe /platform:x64 /win32manifest:lucent.manifest /out:..\release\lucent.tests.exe /r:..\release\Lucent.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll /r:"%FRAME%\WPF\WindowsBase.dll" /r:"%FRAME%\WPF\PresentationCore.dll" /r:"%FRAME%\WPF\PresentationFramework.dll" ..\tests\TrayMotion.cs
if errorlevel 1 exit /b 1
pushd ..\release
.\lucent.tests.exe %*
set "RESULT=%ERRORLEVEL%"
popd
exit /b %RESULT%
