@echo off
setlocal
set "FRAME=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FRAME%\csc.exe"
if not exist "%CSC%" (echo A 64-bit .NET Framework compiler is required for Windows Magnification. & exit /b 1)
if not exist ..\release-test mkdir ..\release-test
"%CSC%" /nologo /target:exe /out:..\release-test\IconMaker.exe /r:System.Drawing.dll /r:System.Windows.Forms.dll legacy\IconMaker.cs legacy\Synthwave.cs Brand.cs CrosshairModel.cs legacy\ResolutionSwitcher.cs legacy\Appearance.cs legacy\ModePicker.cs legacy\SettingsPage.cs legacy\SwitchExtras.cs legacy\Crosshair.cs legacy\Boost.cs legacy\Vibrance.cs legacy\DesktopVibrance.cs legacy\CustomResolution.cs legacy\ProcessIdentity.cs legacy\NvidiaScaling.cs legacy\RefreshRate.cs AdvancedBoost.cs LegacyNames.cs /main:IconMaker
if errorlevel 1 exit /b 1
..\release-test\IconMaker.exe ..\release-test\Lucent.ico
if errorlevel 1 exit /b 1
del /q ..\release-test\IconMaker.exe 2>nul
"%CSC%" /nologo /target:winexe /platform:x64 /resource:..\assets\Dome.jpg,Lucent.Dome.jpg /resource:..\assets\VisionPreview.png,Lucent.VisionPreview.png /resource:..\assets\Radar.png,Lucent.Radar.png /optimize+ /main:Lucent.Entry /out:..\release-test\Lucent.exe /win32icon:..\release-test\Lucent.ico /win32manifest:lucent.manifest /r:"%FRAME%\System.Runtime.dll" /r:"%FRAME%\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%WINDIR%\System32\WinMetadata\Windows.Media.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Graphics.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Foundation.winmd" /r:"%WINDIR%\System32\WinMetadata\Windows.Storage.winmd" /r:System.dll /r:System.Core.dll /r:System.Xml.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:"%FRAME%\WPF\WindowsBase.dll" /r:"%FRAME%\WPF\PresentationCore.dll" /r:"%FRAME%\WPF\PresentationFramework.dll" /r:"%FRAME%\System.Xaml.dll" /r:lib\SharpDX.dll /r:lib\SharpDX.DXGI.dll /r:lib\SharpDX.Direct3D11.dll /r:lib\SharpDX.D3DCompiler.dll AssemblyInfo.cs App.cs ShellHome.cs ShellDashboard.cs EmptyArt.cs ShellVideo.cs ShellEyeCare.cs ShellTray.cs Updates.cs LegacyNames.cs ZoomWheel.cs SystemStats.cs ShellStats.cs ShellPlaytime.cs ShellQuickPanel.cs ShellDiscord.cs DiscordRpc.cs ArtistPictures.cs ShellUpdates.cs ShellResolution.cs ShellProfiles.cs SmartProfiles.cs GameLibrary.cs ShellCrosshair.cs ShellMemory.cs ShellVisualTools.cs VisionSample.cs ShellShortcuts.cs ShellEffects.cs ShellBackgrounds.cs DesignSystem.cs ShellChrome.cs ShellMotion.cs ShellSettings.cs AmbientBackdrop.cs ShellCapture.cs ShellBoost.cs LiquidGlass.cs GpuZoom.cs VisionCapture.cs OverlayPointer.cs SoundRadar.cs ZoomColorCompensation.cs MediaSession.cs PlayerCore.cs MediaPlayerWindow.cs BigPlayerView.cs LyricsView.cs ScreenBeat.cs FullscreenLyrics.cs SystemVolume.cs AppVolume.cs VolumeControl.cs FlowingBackdrop.cs BigPlayerWindow.cs PlayerBar.cs BarBackdrop.cs SeekBar.cs WindowEdges.cs WindowGhost.cs GameToast.cs CommandPalette.cs ShellPalette.cs ShellStretch.cs WindowStretch.cs ShellGameSession.cs GameSession.cs GameRecovery.cs SupportLog.cs CrosshairColorField.cs State.cs Effects.cs Tools.cs AudioLimiter.cs NativeVibranceBridge.cs Art.cs CrosshairModel.cs AnimatedBackground.cs Brand.cs legacy\ResolutionSwitcher.cs legacy\Appearance.cs legacy\ModePicker.cs legacy\SettingsPage.cs legacy\Synthwave.cs legacy\SwitchExtras.cs legacy\Crosshair.cs legacy\Boost.cs legacy\Vibrance.cs legacy\DesktopVibrance.cs legacy\CustomResolution.cs legacy\ProcessIdentity.cs legacy\NvidiaScaling.cs legacy\RefreshRate.cs AdvancedBoost.cs
if errorlevel 1 exit /b 1
if not exist ..\release-test\fonts mkdir ..\release-test\fonts
copy /y ..\assets\fonts\*.ttf ..\release-test\fonts\ >nul
copy /y ..\assets\fonts\LICENSE.txt ..\release-test\fonts\LICENSE.txt >nul
if errorlevel 1 exit /b 1
echo Built ..\release-test\Lucent.exe (test copy). No installation or old release changed.

copy /y lib\*.dll ..\release-test\ >nul

copy /y lib\SharpDX-LICENSE.txt ..\release-test\SharpDX-LICENSE.txt >nul
