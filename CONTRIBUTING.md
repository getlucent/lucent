# Contributing to Lucent

Lucent is a Windows app built with WPF, C# 5, and .NET Framework 4.8.

## Ways to help

- **Report a bug or idea:** open an [issue](https://github.com/getlucent/lucent/issues). Say your Windows version, your Lucent version (Settings → About) and what you expected.
- **Send a fix:** keep it small and focused, one change per pull request.
- **Support it:** star the repository, or [Ko-fi](https://ko-fi.com/lucent_) if you want to (never required).

## Build and test

Open a command prompt in `source` and run `build-local.cmd`. From the same directory, run `test-local.cmd` for logic tests and `test-ui.cmd` for interface changes. In your pull request, summarize the tests you ran and any live behavior you could not verify.

## Ground rules

- Keep the existing architecture and dependencies. Do not add network calls, services, drivers or scheduled tasks.
- Apply display modes only through an explicit control, shortcut, or enabled game profile. Keep game adjustments outside the game process and keep anti-cheat and security components untouched.
- Lyrics and artist pictures stay opt-in. Discord Rich Presence is on by default and must stay easy to turn off in Settings.

By contributing you agree your work is released under the MIT license.
