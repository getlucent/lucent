# Lucent changelog

Get the [latest Windows installer](https://github.com/getlucent/lucent/releases/latest/download/Lucent-Setup.exe).

## Lucent 1.0.2

- Zoom stays centered on every scroll step, so your crosshair no longer moves while you zoom.
- Crosshairs keep a more even shape while zoomed.
- New Sharper zoom switch on the Zoom card. It sharpens the zoomed picture and moves smoothly between zoom levels. It uses more of your graphics card while zoomed, so it is off by default.
- The Night Vision shortcut is now inside the Night Vision card.

## Lucent 1.0.1

- If Lucent closes unexpectedly during a game, your display resolution comes back the next time it starts. App volumes come back too while the same audio app is still open.
- Crosshair changes you make during a game are kept, unless that game has its own crosshair.
- Window Stretch now asks Windows for full speed while it draws, like Night Vision.
- Download your logs from Settings, About. It saves one file you can send when something goes wrong.
- The dots on the update screen keep moving when animation effects are off in Windows.

## Lucent 1.0

The public version numbers now start at 1.0. This release follows 1.226.1 and keeps the existing automatic update sequence.

- Drag Home widgets into a new order. Each widget can still use half or full width.
- Night Vision lifts shadows without exaggerating blue tones. The Zoom switch enables your shortcut. Choose Hold or Toggle and scroll to adjust from 1.1× to 4×.
- Fixed a Windows background throttling issue that delayed Night Vision frames in Rust. Sound Radar has its VALORANT preview again.
- The top bar and music player now show custom GIF backgrounds through the glass.
- Removed Color Pop. Window stretch takes over capture while the stretched window is focused, and Zoom can resume when you switch away.
- Save a game's vibrance and monitor resolution. The optional Alt+Tab switch restores the previous monitor mode while you are out of the game.
- Find Audio in its own category in Settings.
- Removed the screen-sharing overlay after reports of reduced game frame rates.
- Follow update progress with the animated download indicator.

## Lucent 1.226.1

A major update introducing Quick Panel, a dedicated game library, automatic game settings, a redesigned interface and automatic updates.

### New - Quick Panel

- Access Lucent directly over your game using a customizable shortcut.
- Adjust vibrance and switch between color presets.
- Toggle Crosshair and Night Vision.
- Change Window Stretch resolution.
- Control music playback with live album artwork and song progress.
- Adjust system, music and Discord volume independently.
- Customize which controls appear.
- Drag the panel anywhere on your screen.

### New - Games

- A dedicated game library replacing the Profiles tab.
- Automatic game detection and cover artwork.
- Launch games directly from Lucent.
- Favorites, search, filtering and sorting.
- Playtime tracking while Lucent is running.
- Individual game settings accessible through each game's three-dot menu.
- Import and export game settings.

### Automatic game settings

Customize individual games with their own:

- Resolution and refresh rate
- Window Stretch
- Color settings
- Crosshair
- Music and Discord volume
- Performance preferences

Lucent automatically applies your configuration when you play and restores your previous settings when you finish.

### Interface redesign

- Redesigned Home, Games, Color, Display, Crosshair, Vision and Boost.
- New expandable navigation bar.
- Consistent liquid glass styling throughout Lucent.
- Redesigned Settings and system tray menu.
- Improved dropdowns, switches, sliders and typography.
- New interactive feature previews.
- Removed Vice style and Compact mode.

### Music and lyrics

- Redesigned player transitions.
- Improved mini player opening and closing animations.
- Faster album artwork and playback updates.
- Improved word-by-word lyric synchronization.
- Improved lyric highlighting and glow.
- Better synchronization when skipping through songs.

### Additional improvements

- New volume mixer on Home.
- CPU temperature support through HWiNFO64.
- Custom crosshair color picker.
- Improved Night Vision, Color Pop, Zoom and Sound Radar.
- Improved Window Stretch resolution selection.
- Redesigned Game Session with selectable power plans.
- Improved application detection and duplicate handling.

### Performance

- Reduced unnecessary interface rendering and layout updates.
- Smoother navigation and player animations.
- Improved responsiveness on high-refresh-rate displays.
- Numerous visual fixes, alignment corrections and stability improvements.

### Automatic updates

Lucent now checks for signed updates when you launch it, downloads newer versions automatically and restarts when installation is complete.

Future updates no longer require manually downloading another installer.

### Download

**[Download Lucent-Setup.exe](https://github.com/getlucent/lucent/releases/latest/download/Lucent-Setup.exe)**

Windows 10 and 11 · 64-bit

## Lucent 1.1126.3.1

Quick fix

• The Vice app icon now shows on the taskbar too, not only in the tray.
• Updates from 1.1126.3 are offered properly.

Join the Lucent Discord: https://discord.gg/yJ6tJVfJND

## Lucent 1.1126.3

Vice City

• A GTA VI tribute: a new Vice app icon and logo, and a Vice City sunset behind the app while nothing is playing. On through November; from December 1st it's a switch in Settings.
• New player bar: it grows out of the player buttons in the corner and shrinks back into them, on a soft spring.
• The bar and its buttons are frosted glass that takes the colors of the song.
• The big player compresses itself into the bar's cover when it closes, with rounded corners.
• Player icons glow softly under the pointer instead of showing a square.

Smoother

• Animations run at your screen's refresh rate (up to 300 Hz) where it matters.
• Smoother tab switching, settings, mini player closing, and hiding to and opening from the tray (no more flash at the end).
• Much less work while idle: the app redraws far less often, so it uses less CPU and GPU.

Fixes

• Colors of the song in the backgrounds no longer show faint lines or banding.
• Crisper card edges and a sharper taskbar and tray icon.
• Space no longer presses the last player button you clicked.
• The bottom bar no longer pops up when switching from the big player to the mini player.
• Instrumental-break notes in the lyrics are blurred like the lines around them.

Join the Lucent Discord: https://discord.gg/yJ6tJVfJND

## Lucent 1.1126.2

The big update

Games
• Per-game profiles: pick a game and Lucent switches your display settings when it starts. Add one any time from the Add game profile slot.
• Playtime: see how long you've played each game.
• Better game icons, including games that start through Easy Anti-Cheat.

Lyrics
• Word-by-word lyrics that light up as they're sung.
• A filling note during instrumental breaks.
• Lines glide into place, nearby lines are softly blurred, and the current line glows.
• Fullscreen lyrics: just the lyrics, on any screen.
• Smooth on high refresh rate screens and on second monitors.

Faster to use
• Ctrl+K command palette: jump to anything by typing.
• Tray quick settings: change the main things right from the tray.
• Home "Right now": your game and the song playing, at a glance. Customize Home to hide it or reorder cards.
• Compact mode for small windows.

Looks
• Smoother motion across the app.
• New empty states with small drawings.
• Crosshair styles you can try in one click, plus your own PNG crosshairs.
• Redesigned Quick switch for resolutions.
• Cleaner pages with shorter texts and matching titles.

Tools
• Sound radar remade: segmented meters and an opacity slider.
• Dark Boost now always uses Smart shadows. Fixed a doubled pointer and made it lighter on your PC.

## Lucent 1.1126.1

A fresh look
• Liquid glass top bar: dark glass that blurs the song's colors behind it, with a lit rim and a soft shadow.
• Sliding tabs: a glass pill slides to the tab you pick, and pages slide in from the side you move toward.
• The app's background now matches the colors of the players.
• Cleaner display cards and a simple vibrance slider (still up to 300%).

Smoother everywhere
• Faster start-up and a much faster first open of the big player.
• Resizing the window is far smoother.
• Settings opens gently and no longer stutters.
• Mini player lyrics open right away.
• The big player grows out of the album cover on the player bar and shrinks back into it.
• Going to the tray and coming back now animates on every PC.
• Opening from the tray no longer flashes the last song's colors.

New
• Crosshair X and Y: the link button in Crosshair, Shape gives the side and top arms their own length and gap.
• More games on Discord: games Discord doesn't know (like Rob Run) now show when they run from a launcher's install folder.

Also
• Lucent now lives at github.com/getlucent/lucent.
• Coming from 1.1126? Download this version once from the release page: 1.1126 can't install updates from the new address by itself.

## Lucent 1.1126

**Lucent 1.1126**, the first public release.

- Display, games and music in one small Windows app
- Vibrance up to 300%, a red filter, dimming and color-blindness modes
- Profiles you can save, or tie to a game
- Crosshair, zoom, Dark Boost, Color pop and a sound radar
- A player with synced lyrics, a mini player and Discord Rich Presence
- Free and open source (MIT)

**Install:** download **Lucent-Setup.exe** below and run it. It installs for your user and does not ask for administrator permission.

**Windows or your antivirus may warn about the setup.** Lucent is not code-signed yet, and a few antivirus engines flag it by guesswork (machine learning, not a named virus). The whole source is in this repository, so you can read it or build it yourself.

**SHA-256 of Lucent-Setup.exe:**
`F318D16BEFA56130E3DFF4BB9312C47221E26F31237A9B2429021B1BB80BFDC0`

## Earlier releases

- [0.6.3](CHANGES-0.6.3.md)
- [0.6.2](CHANGES-0.6.2.md)
- [0.6.1](CHANGES-0.6.1.md)
- [0.6.0](CHANGES-0.6.0.md)
- [0.5.29](CHANGES-0.5.29.md)
