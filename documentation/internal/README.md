# Maintainer documentation

For plugin development, start with the [modder documentation](../README.md).

- [Architecture ownership](Architecture_Ownership_Guide.md)
- [Commenting standard](Developer_Commenting_Standard.md)
- [Game compatibility audit](Game_Code_Compatibility_Audit.md)
- [Loader and runtime architecture](ModAPI_Architecture_guide.md)
- [Project map](ModAPI_Documentation.md)
- [Assembly boundary refactor](ModAPI_Sheltered_Boundary_Refactor.md)
- [Nexus OAuth implementation](Nexus_OAuth_Implementation.md)
- [Nexus registration submission](Nexus_Registration_Submission.md)
- [Patch governance](Patch_Governance.md)
- [Release readiness checks](Release_Readiness_Checks.md)
- [Scenario authoring architecture](Scenario_Authoring_Architecture.md)
- [Release packaging and manual checks](Release_Packaging.md)

## Check the modder documentation

Build the API assemblies through the Otis build queue. Run this check in the queue too, with `--managed` pointing at the reference folder for the target game. `--game-root` defaults to the repository's `Dist` folder. It must contain the installed `SMM` DLLs, including Harmony.

```powershell
python tools/Test-ModderDocs.py --managed 'C:\Games\Sheltered\Sheltered_Data\Managed'
```

Use `--links-only` for a local Markdown link check without compiling. The checker prints external destinations to verify separately.
