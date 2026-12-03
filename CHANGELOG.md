# Changelog

All notable changes to **Nova Launcher** (*Nova Workbench UI*) are documented in this file.

## [v4.0.1] - 2026-12-03
- Fixed a crash on the Modpacks page: pressing a loader filter (FORGE/FABRIC/NEOFORGE) right after a catalog search had settled threw 'The CancellationTokenSource has been disposed.'. Search cancellation is now disposed-safe, and a settled search no longer leaves a dead token source behind.
- Fixed the Minecraft-version dropdown on the Modpacks page: it showed an empty white box because the filter started on a value that was not in the list. It now starts on 'any', always offers 1.20.1, and uses the launcher's dark theme instead of the stock white Aero2 template.
- GUI regression suite now covers both: a loader-filter click after a settled search and the dropdown's default item + dark styling.

## [v4.0.0] - 2026-12-03
- New **Modpacks** page: browse the full Modrinth modpack catalog (19k+ packs) with text search, Minecraft-version and loader filters (Forge/Fabric/NeoForge) and five sort orders, straight from the launcher.
- One-click **INSTALL & PLAY**: pick a pack, Nova resolves the newest compatible build, downloads it, verifies SHA-512, imports it as an instance, provisions the loader and the matching Java runtime, then launches the game.
- Also added **INSTALL ONLY** and a **BUILDS & INSTALL** picker for choosing older pack builds; installed packs are flagged in the list.
- New `ModpackCatalog` core client with SHA-512 verification and a **resumable downloader** (HTTP Range): long transfers that used to fail on flaky links/CDN edges (WinHTTP 0x80090330, peer resets after 10-30 MB) now continue from the last byte instead of starting over.
- The same verified cache is reused by later installs, so re-installing a pack is near-instant.
- GUI regression suite covers the new page (workspace fill + inner scrolling); catalog/selection/download logic is covered by a live smoke test.

## [v3.0.1] - 2026-11-26
- Licensing restored: the repository LICENSE is back to the full Creative Commons Attribution-NonCommercial 4.0 International text, the README license sections (English and Arabic) describe CC BY-NC 4.0 again, and THIRD-PARTY-NOTICES.md is back at the repository root. The rollback to the v2.1.11 tree had unintentionally reverted these to the pre-2.1.12 MIT files. Copies of earlier releases that were distributed under the MIT License keep the MIT grant for those copies; v2.0.0 remains MIT.
- Release packages now ship LICENSE (portable root) and THIRD-PARTY-NOTICES.md (portable root and bin) inside every portable and OTA archive.

## [v3.0.0] - 2026-11-26
- Big maintenance release on the v2.1.11 feature set: update discovery now reads GitHub's public releases.atom feed with the /releases/latest redirect as an independent fallback, removing the rate-limited api.github.com call (403 behind shared IPs) that returned with the rollback.
- nova-cli now resolves its default data root to the launcher folder when run from bin\ (previously it forked data into bin\data).
- JavaLocator no longer scans development-machine paths and refuses to run older Minecraft on a newer JRE: missing Java 8 now provisions or fails with a clear message instead of launching Forge 1.12.2 on Java 21.
- Mod update checks no longer send a fake forge loader for vanilla profiles; the loader filter is omitted instead.
- The web installer discovers releases via the redirect, builds asset URLs from the release contract, verifies the downloaded package against SHA256SUMS.txt, and no longer parses release JSON with regex.
- Release packages no longer ship .pdb debug symbols; corrupt settings.json and unreadable account/instance files are reported to logs/nova-core.log; settings save failures are logged too.
- CI and release workflows pin third-party GitHub Actions by commit SHA.
- The sidebar entry for world backups is labeled "Backups" (it never was the mod-snapshot feature).
## [v2.1.17]
- Roll back to the v2.1.11 feature set: the BYOK AI assistant, agent tools and mod snapshot management introduced in v2.1.12-v2.1.16 are removed from the product.
- Reclaim update-cache disk space: stale stage/extract/backup folders, old partial downloads and expired packages are pruned before staging and on update checks; the verified download is deleted after a clean stage.
- Java runtimes downloaded from Adoptium are verified against the SHA-256 published in the same API response before extraction.
- Corrupt settings.json files are preserved as settings.json.corrupt-<timestamp> before defaults are applied.
- Launcher and User-Agent version strings report the real application version instead of hardcoded 0.1/0.2.
- Java probes kill and reap hung runtimes instead of leaving orphaned processes behind.

## [v2.1.11]
- Fix a v2.1.10 regression where inner scrolling could shrink the whole page to the minimum workspace size, leaving unused space on larger windows.
- Keep the mod-page header and filter controls from overlapping at narrower widths.
- Add WPF layout regressions for all main pages, nested scrolling, resizing, and mod-control overlap.

## [v2.1.10]
- Add a fullscreen button and F11 shortcut (F11 or Escape exits fullscreen); restore the previous window state afterward.
- Correct maximized window bounds for the current monitor's work area, keeping the Windows taskbar usable.
- Lower the minimum window size, make the navigation rail scrollable, and provide a scrollable workspace when the available area is too small for a page.
- Designed for Windows per-monitor DPI; the small-window fallback uses scrollbars rather than claiming every layout reflows at every resolution.

## [v2.1.9]
- Reduce launcher work when switching large modpacks: scan installed mod metadata only when the Mods page is open, and cancel outdated background scans when changing profiles or pages.
- Load world names and snapshots off the UI thread; avoid walking every world file during normal selection. **CALCULATE SIZES** computes world disk usage on request.
- Virtualize the installed-mods and worlds lists so only visible rows are rendered. Mod covers load on the Mods page and pause while a game runs.
- Preserve world management, snapshots, mod controls and the normal Minecraft launch process. Performance depends on hardware and profile contents.

## [v2.1.8]
- Open, rename, move to Nova trash, or directly join a world from the selected instance's Worlds page.
- Rename changes only the Minecraft display name in `level.dat`; a verified copy of the previous metadata is kept separately. Removal moves the entire world into the instance's `.nova-world-trash` instead of permanently deleting it.
- Direct join requires version metadata advertising singleplayer Quick Play (normally Java 1.20+). Older versions can still open the world from Minecraft's menu.
- Close Minecraft before modifying worlds, and keep independent backups. File locks and filesystem checks reduce risk but cannot prevent every race with external processes.

## [v2.1.7]
- Pin individual mod filenames per instance and preview Modrinth changelogs before updates.
- Snapshot top-level mod files before bulk updates, verify individual backups, and restore an updated mod only if its recorded replacement is unchanged.
- Prevent conflicting mod updates and accidental filename overwrites; report partial failures accurately.
- Protect CurseForge API keys with Windows DPAPI and migrate legacy plaintext on successful save.

## [v2.1.6] — 2026-11-25
- Resume interrupted update downloads and verify the complete package and runtime.
- Back up and verify replaced files; report installation failures and attempt rollback.
- Show update progress and the final installer result.

## [v2.1.5] — 2026-11-24
- Improved modpack download progress, retries, alternate sources, and missing-file reports.
- Report Minecraft client and Forge installer failures rather than marking them successful.

## [v2.1.4] — 2026-11-24
- Avoided quadratic lookup cost while skipping large Native JAR metadata lists.

## [v2.1.3] — 2026-11-24
- Hardened archive extraction, modpack imports, resource limits, and download concurrency; see the source tests for coverage.
- Split game-log formatting and updater responsibilities incrementally without changing the view-model bindings.
- Centralized the project version in `Directory.Build.props`.

## [v2.1.2] — 2026-11-24
- Validated offline names and instance IDs, protected Microsoft tokens with Windows DPAPI, and enabled SHA-256 verification for subsequent updater downloads.
- Removed the fixed Minecraft version-list ceiling and improved download diagnostics. See `docs/SECURITY-UPDATE-2.1.2.md` for limitations.

## [v2.1.1] — 2026-11-24
### Fixed
- The OTA payload now contains a complete self-contained .NET/WPF publish instead of framework-dependent configs. This avoids the v2.1.0 runtime mismatch at the cost of a larger download.
- CLI self-updates target the running launcher bin directory, even when its data root differs.
- CI tests overlaying the new package on the v2.1.0 portable bundle with .NET runtime lookup isolated, and checks that sample data is preserved.

## [v2.1.0] — 2026-11-24
### Added
- **Standalone Full Offline Installer (`Nova-Setup-Full.exe`):** Single-file Windows setup embedding Nova Workbench, `nova-cli`, and the full `.NET 8` + `WPF` runtime for zero-dependency offline installation.
- **Lightweight Web Installer (`Nova-Web-Setup.exe`):** 66 KB online setup with resilient native `curl.exe` TLS downloading that always fetches the newest GitHub Release.
- **Live Top-Bar Version Indicator:** Displays the active build version directly in the Workbench title strip.
- **Automated `SHA256SUMS.txt` & CI Verification:** GitHub Actions workflows for pull-request verification (`ci.yml`) and release checksum generation (`release.yml`).

## [v2.0.0] — 2026-11-24
### Added
- **1-Click OTA Self-Updater (`LauncherUpdater`):** Automatically checks GitHub Releases on startup and swaps `bin\` in ~3 seconds while preserving 100% of `instances\`, `saves\`, `mods\`, `accounts\`, and `settings.json`.
- **Native Fabric & NeoForge Support:** Full 1-click installation alongside Forge and Vanilla (`1.8` – `1.21.4+`), both in the Workbench UI and `nova-cli` (`fabric install`, `neoforge install`).
- **Bulk SHA-1 Mod Updater (`ModUpdater`):** Scans 130+ `.jar` and `.disabled` files in a single Modrinth `/v2/version_files/update` request with atomic `.updating` swaps.
- **Drag-and-Drop Mod Installation & 1-Click Crash Suspect Disabler:** Drop `.jar` files directly onto `Installed Mods`, or disable crash-causing mods straight from the alert banner.
- **Nova Workbench UI Redesign:** Clean dark theme with customizable hardware accent swatches, live diagnostic stream, and dual Modrinth/CurseForge catalog.

### Fixed
- **Modern Forge / NeoForge (`1.17+` `BootstrapLauncher`):** Fixed embedded `${library_directory}`, `${classpath_separator}`, `${primary_jar}` placeholder substitution and duplicate `-cp` injection in `LaunchBuilder`.
- **Modpack Importer (`PackImporter`):** Added parallel CurseForge `manifest.json` mod downloading, automatic modloader installation, Java runtime provisioning, and CurseForge required dependency resolution (`relationType == 3`).
