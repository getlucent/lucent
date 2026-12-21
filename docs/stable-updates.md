# Lucent startup updates

The Windows x64 standalone build runs StableUpdate before constructing Shell. Its fixed endpoint is https://getlucent-updates.pages.dev/stable.txt. The production feed serves signed x64 builds. The original signed 0.0.0.0 initialization feed is retired. Existing installers and snapshots retain their previous behavior. Users need the new standalone build once to join this update channel.

## Prepare a release

1. Use `1.0` for the public baseline, `1.1` for the next feature update, and `1.1.1` for the first patch after it. Use the public version in AssemblyInformationalVersion, on the installer, and in the GitHub release title. Keep AssemblyVersion and the GitHub tag on the existing increasing update sequence because installed builds compare those versions. For the `1.0` baseline, use `Lucent 1.0` as the release title and `v1.1226.2.6` as the tag.
2. Run `tests/test-stable.ps1 -Live` from PowerShell on Windows to check the live signature and upgrade fixtures. The fixture key cannot sign production updates.
3. Build from a clean copy of source and assets in a dedicated staging directory. From its source folder run .\build-snapshot.cmd stable. The build writes to the sibling release folder. Plain build-snapshot.cmd and build-local.cmd do not opt in.
4. From the original source folder run .\prepare-feed.ps1 -Build <absolute-path-to-staged-Lucent.exe>. This creates a versioned feed ZIP under release. Review the ZIP before deploying. It should contain only stable.txt, _headers and the versioned EXE.
5. After release approval upload the ZIP as a new production deployment to the existing getlucent-updates Pages project. Verify the served version and signature using test-stable.ps1 -Live. Test a real upgrade on a separate machine before a broad rollout. The executable must be installed in a user-writable folder.

Attach `Lucent-Setup.exe` as the only Windows executable on the public GitHub release. The signed standalone executable stays on the update feed. Keep source archives and supporting assets on the latest release. Preserve older release notes in [the changelog](../CHANGELOG.md) and check existing links and downloader dependencies before retiring old release assets.

## Signing and recovery

The stable key is a non-exportable Windows RSA key named Lucent.Update.Stable.v1 under the creating Windows account. Only the public XML belongs in source control. Keep access to that account and machine. Plan a key transition while the current key is still available. Losing it requires manual redistribution. This signature covers the feed and SHA-256 digest, not Windows Authenticode.

Never redeploy the empty initialization feed over a published version. Publish a higher version for corrections. A confirmed release remains mandatory if the network subsequently goes offline. On failure use Retry or Exit. The .pending, .download, .previous and .apply.exe files beside the application belong to the updater. Keep them intact during recovery. The previous binary is retained until the new shell reaches dispatcher idle. The app does not migrate or replace user settings.

The first controlled live upgrade from 1.1226.0 to 1.1226.1 passed, including a second launch with no update loop. Repeat that check for future release changes. The isolated suite exercises tampered metadata, interrupted and corrupted downloads, a locked executable, rollback, and a real helper restart. It does not publish binaries.
