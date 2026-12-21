@echo off
setlocal
set "LUCENT_SNAPSHOT_RESOURCES=/define:SNAPSHOT_EXE /resource:..\release\Lucent.ico,asset.Lucent.ico /resource:lib\SharpDX-LICENSE.txt,asset.SharpDX-LICENSE.txt"
for %%F in (lib\SharpDX*.dll) do call set "LUCENT_SNAPSHOT_RESOURCES=%%LUCENT_SNAPSHOT_RESOURCES%% /resource:%%F,%%~nxF"
for %%F in (..\assets\fonts\*.ttf ..\assets\fonts\LICENSE.txt) do call set "LUCENT_SNAPSHOT_RESOURCES=%%LUCENT_SNAPSHOT_RESOURCES%% /resource:%%F,asset.fonts/%%~nxF"
if "%~1"=="stable" set "LUCENT_SNAPSHOT_RESOURCES=%LUCENT_SNAPSHOT_RESOURCES% /define:LUCENT_STABLE /resource:update-public.xml,Lucent.UpdateKey"
call build-local.cmd
exit /b %errorlevel%
