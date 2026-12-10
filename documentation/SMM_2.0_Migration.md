# SMM 2.0 migration

Sheltered Mod Manager 2.0 can run some 1.x mods in compatibility mode. Open each mod’s details in the Manager to see whether it passes the check.

Mod authors rebuilding packages should use [For Modders: 2.0 API Migration](For_Modders_2.0_API_Migration.md) and the canonical [ModAPI/ShelteredAPI assembly boundary](README.md#assembly-boundary-canonical). This page is the player upgrade checklist.

## For players

- Back up saves before switching to SMM 2.0.
- Use 2.0 versions of mods when they are available.
- Read the compatibility status in the mod details panel before enabling a mod.
- Read the save verification dialog before loading old saves.

Update older mods when a 2.0 version is available. If a mod your save needs is blocked and has no update, keep using your 1.2.2 setup for that save. Test compatible legacy mods on a copy of the save before opening the original.

## Upgrade checklist

1. Install SMM 2.0 into a clean Sheltered test install.
2. Launch once with no mods enabled.
3. Add updated and compatible legacy mods one at a time.
4. Launch after each mod and check `SMM\mod_manager.log`.
5. Enable the full public mod set and test a new survival save.
6. Open old saves and confirm warnings are clear before loading.
7. Keep the old SMM and mod package available until you have verified the saves you want to keep.

## Compatibility mode

**Built for SMM 1.2.2 — running in compatibility mode** means the types, members and interface implementations the mod needs are compatible with ModAPI 2.0. Test the mod’s features and save and reload on a copied slot. The compatibility check covers API signatures. Mods can still interfere with one another in the game.

**Built for SMM 1.2.2 — needs a 2.0 update** means the game blocks the mod. This also applies to mods that use ShelteredAPI 0.x. The game writes the first unresolved reference to `SMM\mod_manager.log`.
