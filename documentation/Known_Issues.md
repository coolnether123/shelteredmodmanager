# Known issues in 2.0.0

Nexus sign-in uses a personal API key. OAuth is disabled in 2.0.0. The items below are the follow-ups listed in the 2.0.0 changelog.

## Installs, saves and updates

- Mounted or junctioned installs and read-only scenario assets have edge cases.
- Data-only scenarios can be counted as loaded. Cross-save persistence, first-run deletion guards and default settings creation have follow-ups.
- The updater's health wait has no time limit. Its restart poll has an edge case when the game is already open.
- Minor performance and OAuth refresh follow-ups remain.

## Legacy compatibility

These cases were identified in review. The changelog reported no occurrence in a public mod.

- A 1.2.2 mod that mentions a removed API type only in a patch attribute can pass the compatibility check, then fail to patch. The game logs the error and continues.
- The Manager can show a truncated DLL as compatible. The game still blocks it.
- Family Expansion replacement trusts a matching mod ID. An interrupted replacement can leave the mod disabled.
- Deep Expansion reads hand-edited recipe entries after the list's declared size.

No Way Out and Four Person Expeditions both change party size. Enable one of them. For other legacy mods, check the status in the Manager and follow the [upgrade checklist](SMM_2.0_Migration.md).

## Report a problem

Include the SMM version, storefront, mod list and load order, save type and slot, steps to reproduce, and `SMM/mod_manager.log`.
