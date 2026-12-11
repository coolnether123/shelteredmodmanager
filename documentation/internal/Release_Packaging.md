# SMM 2.0 release packaging

## Publish release assets

Include `tools/Upgrade-SmmRc6.ps1` with the final GitHub release assets.
Upload the same neutral Update ZIP to Nexus as the manager update file. Put
`sha256:<ZIP hash>` in that file's description. The manager offers a
same-version replacement when the advertised hash differs from the installed
package's hash, then verifies the ZIP before staging it.

## Build release packages

Run the canonical packaging script from the repository root:

```powershell
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File tools\New-ReleasePackages.ps1 -Configuration Release
```

The script rebuilds the four release products, runs the Nexus, updater, and scenario-editor contracts, checks the package allowlist and PE architectures, and writes hashes under `artifacts/release-packages`.

Also run the assembly guardrails:

```cmd
tools\verify-modapi-boundary.cmd
tools\verify-shelteredapi-public-surface.cmd
tools\test-shelteredapi-contracts.cmd
tools\verify-runtimecompat-rect.cmd
tools\scan-stale-version-references.cmd
```

## Manual release checks

- Launch once with `ShelteredScenarioEditor.dll` absent, once present and disabled, and once present and enabled.
- Smoke test the x86 Steam or GOG package with `Sheltered.exe`.
- Smoke test the x64 Epic package with `ShelteredWindows64_EOS.exe`.
- Confirm that the manager shows version `2.0.0` and both API assemblies show `2.0.0.0`.
- Rebuild and smoke test each companion mod before listing it as compatible.
- Publish SMM before companion mod packages that require the 2.0 APIs.
- Include the Doorstop antivirus false-positive note in release text.
