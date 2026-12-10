using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Manager.Core.Models;
using Smm.Shared;

namespace Manager.Core.Services
{
    /// <summary>
    /// Discovers active mod folders and creates ModItem objects.
    /// </summary>
    public class ModDiscoveryService
    {
        private readonly ApiCompatibilityService _apiCompatibilityService;
        private readonly string _modApiPath;

        public ModDiscoveryService(string installedModApiVersion)
        {
            var installedVersions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(installedModApiVersion))
                installedVersions["ModAPI"] = installedModApiVersion;
            _apiCompatibilityService = new ApiCompatibilityService(installedVersions);
        }

        public ModDiscoveryService(Dictionary<string, string> installedApiVersions, string modApiPath = null)
        {
            _apiCompatibilityService = new ApiCompatibilityService(installedApiVersions);
            _modApiPath = modApiPath;
        }

        /// <summary>
        /// Discover all mods from a root directory
        /// </summary>
        public List<ModItem> DiscoverMods(string modsRootPath)
        {
            var mods = new List<ModItem>();

            if (string.IsNullOrEmpty(modsRootPath) || !Directory.Exists(modsRootPath))
                return mods;

            try
            {
                // The duplicate check already read About.json for every mod folder.
                var metadata = new Dictionary<string, DuplicateModGuard.ModMetadata>(StringComparer.Ordinal);
                string[] directories = DuplicateModGuard.Shared.ScanForDiscovery(modsRootPath, metadata);
                var compatibility = CreateLegacyCompatibilityCheck();
                foreach (var dir in directories)
                {
                    var folderName = Path.GetFileName(dir);

                    // Skip reserved/internal directories.
                    if (ModPackageSafety.IsReservedModFolderName(folderName))
                        continue;

                    var mod = DiscoverMod(dir, metadata[dir], compatibility);
                    if (mod != null)
                    {
                        mods.Add(mod);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Error discovering mods: " + ex.Message);
            }

            return mods;
        }

        /// <summary>
        /// Discover a single mod from a directory
        /// </summary>
        public ModItem DiscoverMod(string modPath)
        {
            try
            {
                ModTypes.ModAboutInfo about;
                string normalizedId, displayName, previewPath;
                
                bool hasAbout = ModAboutReader.TryLoad(modPath, out about, out normalizedId, out displayName, out previewPath);

                return CreateMod(modPath, hasAbout ? about : null, previewPath, CreateLegacyCompatibilityCheck());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Error discovering mod at " + modPath + ": " + ex.Message);
                return CreateFallbackMod(modPath);
            }
        }

        private LegacyModCompatibility CreateLegacyCompatibilityCheck()
        {
            // Share the runtime DLL snapshot within a refresh and re-read it on the next refresh.
            return string.IsNullOrEmpty(_modApiPath) ? null : new LegacyModCompatibility(_modApiPath);
        }

        private ModItem DiscoverMod(string modPath, DuplicateModGuard.ModMetadata metadata, LegacyModCompatibility compatibility)
        {
            try
            {
                return CreateMod(modPath, metadata != null ? metadata.About : null,
                    metadata != null ? metadata.PreviewPath : null, compatibility);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Error discovering mod at " + modPath + ": " + ex.Message);
                return CreateFallbackMod(modPath);
            }
        }

        private ModItem CreateMod(string modPath, ModTypes.ModAboutInfo about, string previewPath, LegacyModCompatibility compatibility)
        {
            ModItem mod = about != null ? ModItem.FromAbout(about, modPath, previewPath) : CreateFallbackMod(modPath);
            CheckModApiCompatibility(mod, compatibility);
            return mod;
        }

        private ModItem CreateFallbackMod(string modPath)
        {
            var folderName = Path.GetFileName(modPath) ?? "Unknown";
            var mod = new ModItem(
                folderName.ToLowerInvariant(),
                folderName,
                modPath
            );
            mod.Status = ModStatus.Warning;
            mod.StatusMessage = "Missing About.json";
            return mod;
        }

        private void CheckModApiCompatibility(ModItem mod, LegacyModCompatibility compatibility)
        {
            try
            {
                var assemblies = AssemblyVersionChecker.ScanModAssemblies(mod.RootPath, compatibility);
                var report = _apiCompatibilityService.Evaluate(assemblies, mod.DeclaredModApiVersion, mod.DeclaredShelteredApiVersion);
                mod.ApiCompatibility = report;

                if (report.Requirements.Count > 0)
                {
                    mod.RequiredModApiVersion = report.RequirementSummary;
                    mod.IsModApiCompatible = report.IsCompatible;

                    if (report.Severity == ApiCompatibilitySeverity.Error)
                    {
                        mod.Status = ModStatus.VersionMismatch;
                        mod.StatusMessage = report.Summary;
                    }
                    else if (report.Severity == ApiCompatibilitySeverity.Warning && mod.Status == ModStatus.Ok)
                    {
                        mod.Status = ModStatus.Warning;
                        mod.StatusMessage = report.Summary;
                    }
                }
            }
            catch { }
        }

    }
}
