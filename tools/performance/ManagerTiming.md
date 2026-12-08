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

Use `-Tab 'Settings'` to repeat one tab switch without walking the rest of the
accessibility tree. Add `-Button 'Refresh saves'` to measure a fixture-safe
button on a chosen tab, or use `-Button` alone for the opening view. A targeted
batch exits nonzero if it collected fewer action samples than requested. On
64-bit Windows, the 32-bit Windows PowerShell host under `SysWOW64` is an
alternative client for diagnosing the private-desktop automation provider.

This runner covers Manager-only timing. Mod toggles and ZIP installs still require dedicated action fixtures.

## Laptop game phases

For the booked Sheltered laptop route, send `Measure-LaptopGame.ps1`,
`Measure-Manager.ps1` and `GameTimingDesktop.cs` to
`D:\OtisOffload\sheltered\perf-manager-snappy`. In that folder put the verified
package in `inputs\<fixture>.zip`, the wave hash manifest in
`inputs\wave.json` and the mod ZIPs in `inputs\wave\`. Run the following on
the laptop under Windows PowerShell 5.1 once per package and wave.

```powershell
.\Measure-LaptopGame.ps1 -Mode Stage -FixtureName r4 `
  -FlightBaseline $acknowledgedFlightCutoff -PackageSha256 $verifiedReleaseHash
```

The stage copies game data from the laptop's Steam install and patches the
disposable player's Unity company name using the offset checked by the
Sheltered live gate. Keep the source game, Steam sign-in and existing saves
outside the fixture. The acknowledged flight cutoff is the time supplied by
the laptop operator after its last known incident. A newer event 41 or 105, or
a newer boot, stops the route. Get a new clearance from the operator before
any further laptop work.

From the PC, send one attempt at a time through the owner queue. Use a new
12-character lowercase hex attempt ID each time. Alternate `Modded` and
`Vanilla` on the same package and wave to limit drift.

```powershell
.\tools\performance\Invoke-LaptopGameAttempt.ps1 -FixtureName r4 `
  -Attempt '12ab34cd56ef' -Launch Modded `
  -FlightBaseline $acknowledgedFlightCutoff -OutputRoot 'A:\perf'
```

The dispatcher checks the PC hold files, runs the measurement in the logged-in
laptop desktop and exits after cleanup. The desktop runner holds byte 1 of the
existing Goose lock for the run. It times the packaged Manager's UI Automation
launch action and records game process creation, log handoff observation and
timestamped game frames. Verify the main menu by identifying the last frame
without menu controls and the first with visible menu controls. Report that
interval, or mark it unobserved if usable frames are missing. The handoff
observation has a polling interval. Use the retained loader log for individual
plugin phases. Invoke return time alone does not establish visible feedback.

To tabulate collected attempts, create a JSON object with an `attempts` array.
Each entry has the extracted receipt `directory` and, when visually verified,
the frame filenames `lastBeforeMenu` and `firstMenu`. Give a matched modded and
vanilla attempt the same `pair` value. Omit frame names for an unobserved menu.
Run `Get-LaptopGameTiming.ps1 -AttemptManifest <json> -Output <new-json>` to
calculate medians and p95s from the raw receipts and matched intervals.
