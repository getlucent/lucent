<div align="center">

<img src="docs/images/social-preview.png" alt="Lucent: display, games and music in one small Windows app" width="900">

<br>

### Lucent
**Display, games and music in one small Windows app. Up to 300% vibrance.**

Free and open source (MIT) · Windows 10 / 11 · **[Download Lucent-Setup.exe](https://github.com/getlucent/lucent/releases/latest/download/Lucent-Setup.exe)**

[Changelog](CHANGELOG.md)

<a href="https://discord.gg/yJ6tJVfJND"><img src="docs/images/discord-banner.svg" alt="Come say hello! Join our community on Discord" width="328"></a>&nbsp;&nbsp;<a href="https://ko-fi.com/lucent_"><img src="docs/images/kofi-banner.svg" alt="Buy me a coffee. Support Lucent on Ko-fi" width="328"></a>

<a href="https://www.tiktok.com/@trylucent"><img src="docs/images/tiktok-banner.svg" alt="Watch Lucent on TikTok @trylucent" width="328"></a>

</div>

## What it does

- **Vibrance up to 300%**, a red filter, screen dimming and color-blindness modes, for each display
- **Resolution and refresh rate** switching from Display, a shortcut, or a game profile
- **Window stretch** scales a windowed game to fill the screen while keeping the monitor resolution
- **Games** brings your library, favorites, playtime and per-game settings together. In the 1.0 preview, game settings can also restore your monitor mode while a game is out of focus.
- **Quick Panel** gives you a shortcut to display, Window stretch, and audio controls
- **Crosshair, Zoom, Night Vision, Color Pop and Sound Radar**
- **Boost** shows what uses memory and lets you choose which apps to close. Game sessions can apply a power plan and free memory at launch.
- **A player** with synced lyrics, a floating mini player and Discord Rich Presence
- **Colors that follow the music**: the whole app takes its colors from the album that is playing

<p align="center">
<img src="docs/images/colors-follow-music.gif" alt="The app's colors changing from one album cover to the next" width="860">
</p>

## Screenshots

<table>
<tr>
<td align="center"><img src="docs/images/player.png" alt="The player, with the artist's picture and lyrics" width="430"></td>
<td align="center"><img src="docs/images/games.png" alt="Games detected from installed launchers, with per-game settings" width="430"></td>
</tr>
<tr>
<td align="center"><img src="docs/images/color.png" alt="Color with Quick looks, vibrance, and color vision controls" width="430"></td>
<td align="center"><img src="docs/images/boost.png" alt="Boost" width="430"></td>
</tr>
<tr>
<td colspan="2" align="center"><img src="docs/images/settings.png" alt="Searchable Settings with separate Audio and Screen Sharing categories" width="860"><br><sub>Settings in the 1.0 preview</sub></td>
</tr>
</table>

<sub>Lyrics and the PC numbers in the pictures are made up for the pictures. Album covers and game pictures belong to their artists, labels and publishers.</sub>

## Questions

<details>
<summary><b>Windows or my antivirus warns about the setup. Why?</b></summary>
<br>
Lucent does not yet have a Windows code-signing certificate. Download it from the official GitHub release. The app verifies startup updates using a separate release signature and SHA-256 digest. If your antivirus flags a download, please <a href="https://github.com/getlucent/lucent/issues">report the detection</a>.
</details>

<details>
<summary><b>Will it get me banned in a game?</b></summary>
<br>
Lucent's visual effects work through Windows and do not inject code into games. Each publisher decides which third-party tools and effects are allowed. Follow the rules for the game you're playing.
</details>

<details>
<summary><b>Can I show my display effects on a stream?</b></summary>
<br>
Enable <b>Show effects in screen shares</b> in Settings. The 1.0 preview gives this switch its own <b>Screen Sharing</b> category. In local Windows tests, display capture included the effect and capture of the game window alone kept its original colors. Capture behavior can vary by application and capture method.
</details>

<details>
<summary><b>What does it send over the internet?</b></summary>
<br>
Stable builds check getlucent-updates.pages.dev at startup and download newer signed builds automatically. You can start offline when no update is pending. Local development builds use GitHub release checks. Other online features include cover art, lyrics, artist pictures and optional Discord Rich Presence.
</details>

<details>
<summary><b>For developers</b></summary>
<br>
WPF, C# 5, .NET Framework 4.8. Run <code>build-local.cmd</code> from <code>source/</code>. Run <code>test-local.cmd</code> for logic checks and <code>test-ui.cmd</code> for UI checks from the same directory. See <a href="CONTRIBUTING.md">CONTRIBUTING</a> and <a href="THIRD-PARTY-NOTICES.md">THIRD-PARTY-NOTICES</a>.
</details>

## License

[MIT](LICENSE). Made by [@positted](https://github.com/positted). [Report a bug](https://github.com/getlucent/lucent/issues) or say hello in [Discussions](https://github.com/getlucent/lucent/discussions).
