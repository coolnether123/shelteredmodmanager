# Measure a packaged Manager

Use Windows PowerShell 5.1. Start with a clean game install, the Steam/GOG Manager release ZIP, and the same 11 wave mod archives for each version. Keep the fixtures and timing receipts on a drive with room for a copy of the game per version.

The wave manifest supplies each archive's filename, mod ID and SHA-256 in launch order. Use an object with a `mods` array of 11 entries shaped like `{"id":"example.mod","filename":"Example.zip","sha256":"<64 hex digits>"}`. Take the IDs from the packages' mod metadata and use `Get-FileHash` for each archive and the Manager ZIP.

```powershell
$timing = '.\tools\performance\Measure-Manager.ps1'
$package = 'A:\perf\inputs\ShelteredModManager-2.0.0-Steam-GOG-x86.zip'
$fixture = 'A:\perf\fixture-r3'
& $timing -Fixture $fixture -SourceGame 'D:\SteamLibrary\steamapps\common\Sheltered' `
  -Package $package -PackageSha256 $verifiedReleaseHash `
  -WavePath 'A:\perf\inputs\wave' -WaveManifest 'A:\perf\inputs\wave.json'
& $timing -Fixture $fixture -Runs 10 -ObservationMs 8000 -Output 'A:\perf\r3.json'
```

Prepare a separate fixture for each release, then run the same measurement command for each. Keep other Manager instances closed during a batch. The runner creates a private Windows desktop, observes the packaged process and uses UI Automation for eligible actions. It starts the timer before creating Manager.exe. Startup ends when the main window is visible and enabled, the message pump responds and the top-level window has no pending paint. The receipt preserves individual times and reports the median and nearest-rank p95 in milliseconds.

The first launch in a batch has uncontrolled caches. For cold samples, prepare fixtures before a restart and use `-FirstSinceBoot` after an ordinary reboot where that package has yet to be opened. Collect each cold sample in a separate boot and retain its receipt. Later process starts in a batch are warm.

The UI pass inventories the buttons and tries selectable tabs and a small set of fixture-safe buttons. The receipt records missing automation or a timeout. An action sample measures selection or return from Invoke and main-window responsiveness. Completion of a network request requires a separate outcome signal. Use `-StartupOnly` when the UI Automation provider stalls and you need repeated startup samples.

This runner covers Manager-only timing. Play, mod toggles, ZIP installs and end-to-end game phases still require a launch or UI fixture for those actions.
