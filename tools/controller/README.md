# Controller regression checks

Run `tools/Test-ControllerNavigation.ps1` for the standalone graph, axis, prompt, paging and window registration checks.

`PadWitness.cs` is a disposable test plugin for the Steam x86 and Epic x64 builds. Keep it out of release packages. Use an isolated game copy on a private desktop, with the eleven wave archives and their load order. Never point this fixture at a player installation. It creates a synthetic manifest in an empty slot, changes the test process to Gamepad input and quits the game when finished.

1. Check that the game is closed. Stage the executable, platform libraries, game data and appropriate SMM package under a fresh scratch root. Extract each wave ZIP under `mods`.
2. Compile as a library against the game's managed assemblies, ModAPI, ShelteredAPI and Harmony. Put the DLL under `mods/PadWitness/Assemblies`. Use plugin ID `pad.witness` and entry type `PadWitness`. Append the ID to the copy of loadorder.json.
3. Set `SMM_PAD_FIXTURE` to the absolute scratch root without a trailing separator for the queued child process. Use Unity batch mode without graphics. Require a zero process exit and a final line of `PASS` in `pad.txt`.

The fixture supplies virtual buttons and axes at Unity input reads in the game's Xbox adapter and menu fallback. It uses the game's button mappings and NGUI event dispatch. Arrow input is synthetic. No desktop input is sent. The checks cover focus and callback state. Rendering, hardware drivers and Steam Input remapping need separate observation.
