# Known issues in 2.0.0

- Nexus sign-in requires a personal API key. OAuth sign-in is disabled.
- No Way Out and Four Person Expeditions both change party size. Enable one of them.
- Some mods built for SMM 1.2.2 need a 2.0 update. The compatibility check may block a legacy attribute that uses an enum defined in a helper DLL. An individual Harmony patch can be skipped if its target has been removed. Check the mod's status in Manager and see the [upgrade checklist](SMM_2.0_Migration.md).

## Report a problem

Include the SMM version, storefront, mod list and load order, save type and slot, steps to reproduce, and `SMM/mod_manager.log`.
