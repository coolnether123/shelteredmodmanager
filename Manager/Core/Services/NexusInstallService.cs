using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using Manager.Core;
using Manager.Core.Models;

namespace Manager.Core.Services
{
    public class NexusInstallResult
    {
        public string InstalledPath { get; set; }
        public string BackupPath { get; set; }
        public bool ReplacedExistingMod { get { return BackupPath != null; } }
        public string DownloadedArchivePath { get; set; }
        public string VerificationSummary { get; set; }
        internal string InstalledModId { get; set; }
        internal string InstalledName { get; set; }
        internal List<NexusInstallResult> BundleInstalls { get; set; }
        internal List<string> BundleWarnings { get; set; }
        internal bool InstalledNexusTarget { get; set; }
    }

    internal sealed class ArchiveMod
    {
        internal string Root;
        internal string Id;
        internal ModTypes.ModAboutInfo About;
        internal string Name { get { return string.IsNullOrEmpty((About.name ?? string.Empty).Trim()) ? "Unnamed mod" : About.name; } }
        internal string Version { get { return string.IsNullOrEmpty((About.version ?? string.Empty).Trim()) ? "Version unknown" : About.version; } }
        internal string Author
        {
            get
            {
                string[] authors = (About.authors ?? new string[0]).Where(author => !string.IsNullOrEmpty((author ?? string.Empty).Trim())).ToArray();
                return authors.Length == 0 ? "Unknown author" : string.Join(", ", authors);
            }
        }
    }

    public class NexusInstallTargetContext
    {
        public string ExpectedLocalModId { get; set; }
        public string ExistingInstalledPath { get; set; }
        public string ExpectedVersion { get; set; }

        public static NexusInstallTargetContext FromInstalledMod(ModItem mod)
        {
            if (mod == null)
                return null;

            var context = new NexusInstallTargetContext();
            context.ExpectedLocalModId = mod.Id;
            context.ExistingInstalledPath = mod.RootPath;
            context.ExpectedVersion = mod.NexusRemoteVersion;
            return context;
        }

        public bool HasExpectedLocalMod
        {
            get { return !string.IsNullOrEmpty(ExpectedLocalModId); }
        }
    }

    /// <summary>
    /// Handles download/extract/install workflow for Nexus archives.
    /// </summary>
    public class NexusInstallService
    {
        private readonly IArchiveExtractor _archiveExtractor;
        private readonly Action<string, string> _downloadArchive;
        // Tests end the installer process at these boundaries, before cleanup can run.
        internal Action<string> SwapCheckpoint { get; set; }

        // limit-justified: Bound disk usage from untrusted mod packages on both routes.
        private const int MaximumEntries = 20000;
        private const long MaximumEntryBytes = 512L * 1024 * 1024;
        private const long MaximumExpandedBytes = 2L * 1024 * 1024 * 1024;
        private static readonly object InstallSwapLock = new object();
        private const string LocalSwapPrefix = "local-";
        private const string PendingSwapFile = "pending-swap.json";

        public NexusInstallService()
            : this(null)
        {
        }

        /// <param name="archiveExtractor">Replaces the bounded extractor for tests.</param>
        internal NexusInstallService(IArchiveExtractor archiveExtractor, Action<string, string> downloadArchive = null)
        {
            _archiveExtractor = archiveExtractor ?? new ZipArchiveExtractor(MaximumEntries, MaximumEntryBytes, MaximumExpandedBytes);
            _downloadArchive = downloadArchive ?? DownloadArchive;
        }

        public static void CleanupStartupArtifacts()
        {
            try
            {
                string binRoot = GetManagerBinPath();
                string tempRoot = Path.Combine(binRoot, "_smm_temp");
                if (!Directory.Exists(tempRoot))
                    return;

                // Remove staged archives.
                foreach (var zip in Directory.GetFiles(tempRoot, "*.zip", SearchOption.TopDirectoryOnly))
                {
                    TryDeleteFile(zip);
                }

                foreach (var download in Directory.GetFiles(tempRoot, "*.download", SearchOption.TopDirectoryOnly))
                {
                    TryDeleteFile(download);
                }

                // Remove leftover extract folders.
                foreach (var extractDir in Directory.GetDirectories(tempRoot, "extract_*", SearchOption.TopDirectoryOnly))
                {
                    TryDeleteDirectory(extractDir);
                }
            }
            catch
            {
                // Cleanup failures do not replace the primary install result.
            }
        }

        public NexusInstallResult DownloadAndInstall(
            string downloadUrl,
            string modsPath,
            NexusRemoteMod mod,
            NexusRemoteModFile file,
            out string errorMessage)
        {
            return DownloadAndInstall(downloadUrl, modsPath, mod, file, null, out errorMessage);
        }

        public NexusInstallResult DownloadAndInstall(
            string downloadUrl,
            string modsPath,
            NexusRemoteMod mod,
            NexusRemoteModFile file,
            NexusInstallTargetContext targetContext,
            out string errorMessage)
        {
            bool fileRejected;
            return DownloadAndInstall(downloadUrl, modsPath, mod, file, targetContext, out errorMessage, out fileRejected);
        }

        internal NexusInstallResult DownloadAndInstall(
            string downloadUrl,
            string modsPath,
            NexusRemoteMod mod,
            NexusRemoteModFile file,
            NexusInstallTargetContext targetContext,
            out string errorMessage,
            out bool fileRejected,
            Func<IList<ArchiveMod>, IList<string>, IList<ArchiveMod>> selectArchiveMods = null,
            Func<string, string, bool> confirmReplace = null)
        {
            errorMessage = null;
            fileRejected = false;

            if (string.IsNullOrEmpty(downloadUrl))
            {
                errorMessage = "Download URL is empty.";
                return null;
            }

            if (string.IsNullOrEmpty(modsPath) || !Directory.Exists(modsPath))
            {
                errorMessage = "Mods folder is not configured.";
                return null;
            }

            if (mod == null || mod.ModId <= 0 || string.IsNullOrEmpty(mod.GameDomain))
            {
                errorMessage = "Invalid Nexus mod context.";
                return null;
            }

            if (!NexusModsService.IsInstallCandidate(file))
            {
                errorMessage = "This Nexus file is an old version or is no longer available. Choose a current file.";
                fileRejected = true;
                return null;
            }

            var migration = NexusMigrationRegistry.FindPage(mod);
            if (targetContext == null && migration != null &&
                !TryFindMigrationTarget(modsPath, migration, out targetContext, out errorMessage))
                return null;

            if (!ValidateTargetContext(modsPath, targetContext, out errorMessage))
                return null;

            if (!CanWriteToDirectory(modsPath, out errorMessage))
                return null;

            string binRoot = GetManagerBinPath();
            var tempRoot = Path.Combine(binRoot, "_smm_temp");
            if (!Directory.Exists(tempRoot))
                Directory.CreateDirectory(tempRoot);

            string attemptId = Guid.NewGuid().ToString("N");
            string archivePath = Path.Combine(
                tempRoot,
                "nexus_" + mod.ModId + "_" + file.FileId + "_" + attemptId + ".download");

            string extractPath = Path.Combine(
                tempRoot,
                "extract_" + mod.ModId + "_" + file.FileId + "_" + attemptId);

            try
            {
                _downloadArchive(downloadUrl, archivePath);
            }
            catch (Exception ex)
            {
                TryDeleteFile(archivePath);
                errorMessage = "Download failed: " + ex.Message;
                return null;
            }

            if (!IsSupportedZipArchive(archivePath))
            {
                TryDeleteFile(archivePath);
                errorMessage = "Unsupported archive format. Direct Nexus install currently supports ZIP archives only; this downloaded file is not a ZIP archive.";
                fileRejected = true;
                return null;
            }

            if (!_archiveExtractor.TryExtract(archivePath, extractPath, out errorMessage))
            {
                TryDeleteDirectory(extractPath);
                TryDeleteFile(archivePath);
                return null;
            }

            string isolated = extractPath + "_isolated";
            try
            {
                List<ArchiveMod> choices;
                bool bundle;
                if (!TrySelectArchiveMods(extractPath, isolated, selectArchiveMods, out choices, out bundle, out errorMessage))
                    return null;

                if (!bundle)
                    return InstallNexusPackage(choices[0], extractPath, modsPath, mod, file, targetContext, migration,
                        out errorMessage, out fileRejected);

                var matched = choices.Where(choice => MatchesNexusTarget(choice, mod, targetContext, migration)).ToArray();
                if (matched.Length > 1)
                {
                    errorMessage = "Several packages claim this Nexus listing. Install individual ZIP files instead.";
                    return null;
                }

                var installed = new List<NexusInstallResult>();
                var warnings = new List<string>();
                foreach (ArchiveMod choice in choices)
                {
                    string error;
                    bool rejected;
                    NexusInstallResult result = matched.Length == 1 && choice == matched[0]
                        ? InstallNexusPackage(choice, choice.Root, modsPath, mod, file, targetContext, migration, out error, out rejected)
                        : InstallLocalRoot(choice, modsPath, choice.Id, confirmReplace, out error);
                    RecordBundleInstall(choice, result, error, installed, warnings);
                }

                return SummarizeBundle(installed, warnings, out errorMessage);
            }
            catch (Exception ex)
            {
                errorMessage = "Install failed: " + ex.Message;
                return null;
            }
            finally
            {
                TryDeleteDirectory(isolated);
                TryDeleteDirectory(extractPath);
                TryDeleteFile(archivePath);
            }
        }

        private static bool MatchesNexusTarget(ArchiveMod choice, NexusRemoteMod mod, NexusInstallTargetContext targetContext,
            NexusMigrationRegistry.Entry migration)
        {
            if (migration != null)
                return migration.MatchesPackageId(choice.Id);
            if (targetContext != null && targetContext.HasExpectedLocalMod)
                return string.Equals(targetContext.ExpectedLocalModId, choice.Id, StringComparison.OrdinalIgnoreCase);

            var reference = new NexusReferenceResolver().Resolve(ModItem.FromAbout(choice.About, choice.Root, null), mod.GameDomain);
            return reference != null && reference.ModId == mod.ModId &&
                string.Equals(reference.GameDomain, mod.GameDomain, StringComparison.OrdinalIgnoreCase);
        }

        private NexusInstallResult InstallNexusPackage(ArchiveMod choice, string extractPath, string modsPath,
            NexusRemoteMod mod, NexusRemoteModFile file, NexusInstallTargetContext targetContext, NexusMigrationRegistry.Entry migration,
            out string errorMessage, out bool fileRejected)
        {
            errorMessage = null;
            fileRejected = false;
            string sourceModRoot = choice.Root;
            var sourceAbout = choice.About;
            string sourceModId = choice.Id;
            string targetFolderName = ResolveInstallFolderName(sourceModRoot, extractPath, sourceAbout, mod);
            string targetPath = ResolveTargetPath(modsPath, targetContext, targetFolderName);
            string backupPath = null;
            string attempt = null;
            bool preserveJournal = false;
            string verificationSummary = string.Empty;

            Monitor.Enter(InstallSwapLock);
            try
            {
                RecoverPendingLocalInstalls(modsPath);
                bool replacesAlias = migration != null && targetContext != null &&
                    migration.MatchesAlias(targetContext.ExpectedLocalModId);
                string replacementId = replacesAlias ? migration.PackageId : null;
                if ((migration != null && !migration.MatchesPackageId(sourceModId)) ||
                    (targetContext != null && targetContext.HasExpectedLocalMod &&
                        !string.Equals(sourceModId, replacementId ?? targetContext.ExpectedLocalModId, StringComparison.OrdinalIgnoreCase)))
                {
                    errorMessage = "This download does not match the selected mod.";
                    fileRejected = true;
                    return null;
                }

                if (!ModPackageSafety.ValidateInstallTarget(modsPath, targetPath, sourceModId, targetContext, out errorMessage, replacementId))
                    return null;

                if (replacesAlias && !IsVerifiedAlias(targetPath, migration))
                {
                    errorMessage = "The installed mod could not be matched to this Nexus listing.";
                    return null;
                }

                bool hadInstalledMod = Directory.Exists(targetPath);
                bool migrating = replacesAlias || IsLegacyTarget(targetPath);
                if (!ApiCompatibilityService.ValidateInstallPackage(sourceModRoot, sourceAbout, migrating, out errorMessage))
                {
                    fileRejected = true;
                    return null;
                }

                // Stage and verify the complete replacement on the same volume
                // before moving the player's installed package.
                attempt = CreateSwapAttempt(modsPath, Guid.NewGuid().ToString("N"));
                string stagedPath = Path.Combine(attempt, "payload");
                CopyDirectoryRecursive(sourceModRoot, stagedPath);
                PreserveRuntimeFiles(hadInstalledMod ? targetPath : null, stagedPath, migrating);
                if (!VerifyInstalledMod(sourceModRoot, stagedPath, mod, file, sourceModId, out verificationSummary, out errorMessage))
                {
                    errorMessage = "Install verification failed: " + errorMessage;
                    return null;
                }
                WritePackageInventory(sourceModRoot, stagedPath);

                if (!PublishVerifiedPackage(modsPath, attempt, targetPath,
                    replacesAlias ? targetContext.ExpectedLocalModId : null, sourceModId,
                    out backupPath, out preserveJournal, out errorMessage))
                    return null;
                PruneModBackups(backupPath, sourceModId);
            }
            catch (Exception ex)
            {
                errorMessage = "Install failed: " + ex.Message;
                return null;
            }
            finally
            {
                if (!preserveJournal)
                    TryDeleteDirectory(attempt);
                Monitor.Exit(InstallSwapLock);
            }

            var result = new NexusInstallResult();
            result.InstalledModId = sourceModId;
            result.InstalledName = choice.Name;
            result.InstalledNexusTarget = true;
            result.InstalledPath = targetPath;
            result.BackupPath = backupPath;
            result.DownloadedArchivePath = string.Empty;
            result.VerificationSummary = verificationSummary;
            return result;
        }

        private static void DownloadArchive(string url, string archivePath)
        {
            Uri address;
            if (!Uri.TryCreate(url, UriKind.Absolute, out address) || address.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("Nexus downloads require HTTPS.");

            // limit-justified: Cap redirects as the framework would for automatic redirects.
            const int maximumRedirects = 50;
            for (int redirects = 0; redirects <= maximumRedirects; redirects++)
            {
                NetworkSecurityConfig.EnsureConfigured();
                var request = (HttpWebRequest)WebRequest.Create(address);
                request.UserAgent = AppVersionInfo.UserAgent;
                request.AllowAutoRedirect = false;
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400)
                    {
                        Uri next;
                        if (!Uri.TryCreate(address, response.Headers[HttpResponseHeader.Location], out next) ||
                            next.Scheme != Uri.UriSchemeHttps)
                            throw new InvalidDataException("Nexus download redirects require HTTPS.");
                        address = next;
                        continue;
                    }

                    // limit-justified: The compressed download also occupies disk space.
                    if (response.ContentLength > MaximumExpandedBytes)
                        throw DownloadSizeExceeded(response.ContentLength, MaximumExpandedBytes);

                    using (Stream input = response.GetResponseStream())
                    using (Stream output = File.Open(archivePath, FileMode.CreateNew, FileAccess.Write))
                        CopyBoundedDownload(input, output, MaximumExpandedBytes);
                    return;
                }
            }
            throw new InvalidDataException("The Nexus download exceeded the redirect limit.");
        }

        private static void CopyBoundedDownload(Stream input, Stream output, long maximumBytes)
        {
            byte[] buffer = new byte[81920];
            long total = 0;
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                total += count;
                if (total > maximumBytes)
                    throw DownloadSizeExceeded(total, maximumBytes);
                output.Write(buffer, 0, count);
            }
        }

        private static InvalidDataException DownloadSizeExceeded(long bytes, long maximum)
        {
            return new InvalidDataException("Nexus download exceeds the compressed archive limit of " +
                maximum + " bytes (received or declared " + bytes + " bytes).");
        }

        private static bool IsLegacyTarget(string targetPath)
        {
            return Directory.Exists(targetPath) &&
                ApiCompatibilityService.TargetsLegacyLine(new ModDiscoveryService((string)null).DiscoverMod(targetPath));
        }

        private static bool TryFindMigrationTarget(string modsPath, NexusMigrationRegistry.Entry migration,
            out NexusInstallTargetContext target, out string errorMessage)
        {
            target = null;
            errorMessage = null;
            var resolver = new NexusReferenceResolver();
            foreach (string root in Directory.GetDirectories(modsPath))
            {
                if (ModPackageSafety.IsReservedModFolderName(Path.GetFileName(root)))
                    continue;

                ModTypes.ModAboutInfo about;
                string id, readError;
                if (!ModPackageSafety.TryReadRequiredAbout(root, out about, out id, out readError) ||
                    (!migration.MatchesPackageId(id) && !migration.MatchesAlias(id)))
                    continue;

                var installed = ModItem.FromAbout(about, root, null);
                if (migration.MatchesAlias(id))
                {
                    if (!IsVerifiedAlias(installed, migration))
                        continue;
                }
                else
                {
                    var listing = resolver.Resolve(installed, migration.GameDomain);
                    if (listing == null || !migration.MatchesPage(listing.GameDomain, listing.ModId))
                        continue;
                }

                if (target != null)
                {
                    errorMessage = "More than one installed mod matches this Nexus listing. Resolve the duplicate installations before updating.";
                    return false;
                }
                target = NexusInstallTargetContext.FromInstalledMod(installed);
            }
            return true;
        }

        private static bool IsVerifiedAlias(string path, NexusMigrationRegistry.Entry migration)
        {
            ModTypes.ModAboutInfo about;
            string id, error;
            return ModPackageSafety.TryReadRequiredAbout(path, out about, out id, out error) &&
                migration.MatchesAlias(id) && IsVerifiedAlias(ModItem.FromAbout(about, path, null), migration);
        }

        private static bool IsVerifiedAlias(ModItem mod, NexusMigrationRegistry.Entry migration)
        {
            var listing = new NexusReferenceResolver().ResolveListing(mod, migration.GameDomain);
            if (listing != null)
                return migration.MatchesPage(listing.GameDomain, listing.ModId);
            if (migration.ModId != 6)
                return false;

            // Family Expansion 1.0.1 on Nexus lists no page in its About.json.
            const string publicDllHash = "71FB6325C9F3229E0361B324DEA419EABD91913C446E8B375A1A7EADD81D0B3A";
            string dll = Path.Combine(Path.Combine(mod.RootPath, "Assemblies"), "Family Expansion.dll");
            try
            {
                using (var stream = File.OpenRead(dll))
                using (var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") == publicDllHash;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>
        /// Installs a mod the user dropped on the manager: a .zip or a mod
        /// folder. It goes through the same checks as Nexus installs (About.json,
        /// reserved names, duplicate IDs, backup and rollback). When a mod with
        /// the same ID or a known migration alias is installed, <paramref name="confirmReplace"/> is asked
        /// with the mod's name and installed folder; returning false cancels
        /// with no error.
        /// </summary>
        public NexusInstallResult InstallLocalPackage(
            string packagePath,
            string modsPath,
            Func<string, string, bool> confirmReplace,
            out string installedModId,
            out string errorMessage)
        {
            installedModId = null;
            errorMessage = null;
            var result = InstallLocalPackage(packagePath, modsPath, confirmReplace, null, out errorMessage);
            installedModId = result == null ? null : result.InstalledModId;
            return result;
        }

        internal NexusInstallResult InstallLocalPackage(
            string packagePath,
            string modsPath,
            Func<string, string, bool> confirmReplace,
            Func<IList<ArchiveMod>, IList<string>, IList<ArchiveMod>> selectArchiveMods,
            out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrEmpty(modsPath) || !Directory.Exists(modsPath))
            {
                errorMessage = "The mods folder is not set. Choose the game in Game setup first.";
                return null;
            }
            if (!CanWriteToDirectory(modsPath, out errorMessage))
                return null;

            bool isFolder = Directory.Exists(packagePath);
            if (!isFolder && !File.Exists(packagePath))
            {
                errorMessage = "The file no longer exists.";
                return null;
            }
            if (isFolder && IsInsideDirectory(packagePath, modsPath))
            {
                errorMessage = "That folder is already inside the mods folder.";
                return null;
            }

            string extractPath = null;
            string isolated = null;
            string sourceRoot = packagePath;
            try
            {
                if (!isFolder)
                {
                    if (!IsSupportedZipArchive(packagePath))
                    {
                        errorMessage = "Only .zip archives can be installed this way. Extract other archives and drop the mod folder instead.";
                        return null;
                    }
                    string tempRoot = Path.Combine(GetManagerBinPath(), "_smm_temp");
                    if (!Directory.Exists(tempRoot))
                        Directory.CreateDirectory(tempRoot);
                    extractPath = Path.Combine(tempRoot, "extract_local_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                    if (!_archiveExtractor.TryExtract(packagePath, extractPath, out errorMessage))
                        return null;
                    sourceRoot = extractPath;
                }

                isolated = Path.Combine(Path.Combine(GetManagerBinPath(), "_smm_temp"), "extract_isolated_" + Guid.NewGuid().ToString("N"));
                List<ArchiveMod> choices;
                bool bundle;
                if (!TrySelectArchiveMods(sourceRoot, isolated, selectArchiveMods, out choices, out bundle, out errorMessage))
                    return null;

                if (!bundle)
                {
                    ArchiveMod choice = choices[0];
                    string folder = IsSameDirectory(choice.Root, sourceRoot) && !isFolder
                        ? FirstNonEmpty(choice.About.id, choice.About.name, "Mod")
                        : Path.GetFileName(choice.Root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    return InstallLocalRoot(choice, modsPath, folder, confirmReplace, out errorMessage);
                }

                var installed = new List<NexusInstallResult>();
                var warnings = new List<string>();
                foreach (ArchiveMod choice in choices)
                {
                    string error;
                    NexusInstallResult result = InstallLocalRoot(choice, modsPath, choice.Id, confirmReplace, out error);
                    RecordBundleInstall(choice, result, error, installed, warnings);
                }
                return SummarizeBundle(installed, warnings, out errorMessage);
            }
            catch (Exception ex)
            {
                errorMessage = "Install failed: " + ex.Message;
                return null;
            }
            finally
            {
                TryDeleteDirectory(isolated);
                TryDeleteDirectory(extractPath);
            }
        }

        private NexusInstallResult InstallLocalRoot(ArchiveMod choice, string modsPath, string folderNameHint,
            Func<string, string, bool> confirmReplace, out string errorMessage)
        {
            errorMessage = null;
            string modRoot = choice.Root;
            var about = choice.About;
            string modId = choice.Id;
            try
            {
                RecoverPendingLocalInstalls(modsPath);
                string existingPath = FindInstalledModFolder(modsPath, modId);
                NexusInstallTargetContext targetContext = null;
                if (existingPath != null)
                    targetContext = new NexusInstallTargetContext
                    {
                        ExpectedLocalModId = modId,
                        ExistingInstalledPath = existingPath
                    };
                else
                {
                    NexusMigrationRegistry.Entry migration;
                    if (NexusMigrationRegistry.TryGet(modId, out migration) && migration.MatchesPackageId(modId) &&
                        migration.HistoricalAlias != null)
                    {
                        var incoming = new NexusReferenceResolver().Resolve(ModItem.FromAbout(about, modRoot, null), migration.GameDomain);
                        if (incoming != null && migration.MatchesPage(incoming.GameDomain, incoming.ModId) &&
                            !TryFindMigrationTarget(modsPath, migration, out targetContext, out errorMessage))
                            return null;
                    }
                }

                if (targetContext != null)
                {
                    existingPath = targetContext.ExistingInstalledPath;
                    ModTypes.ModAboutInfo installedAbout;
                    string installedId;
                    if (!ModPackageSafety.TryReadRequiredAbout(existingPath, out installedAbout, out installedId, out errorMessage))
                        return null;
                    var installed = ModItem.FromAbout(installedAbout, existingPath, null);
                    if (confirmReplace == null || !confirmReplace(installed.DisplayName, existingPath))
                        return null;
                }
                string replacedId = targetContext != null &&
                    !string.Equals(targetContext.ExpectedLocalModId, modId, StringComparison.OrdinalIgnoreCase)
                    ? targetContext.ExpectedLocalModId : null;
                string folderName = SanitizeFolderName(folderNameHint);
                if (string.IsNullOrEmpty(folderName))
                    folderName = SanitizeFolderName(about.id);
                string targetPath = ResolveTargetPath(modsPath, targetContext, folderName);
                string backupPath;
                lock (InstallSwapLock)
                {
                    RecoverPendingLocalInstalls(modsPath);
                    if (existingPath == null && Directory.Exists(targetPath))
                    {
                        errorMessage = "A mod already uses the folder name \"" + folderName + "\". Refresh the mod list and try again.";
                        return null;
                    }
                    if (!ModPackageSafety.ValidateInstallTarget(modsPath, targetPath, modId, targetContext, out errorMessage,
                        replacedId != null ? modId : null))
                        return null;
                    if (replacedId != null && NexusMigrationRegistry.TryGet(modId, out var migration) &&
                        !IsVerifiedAlias(targetPath, migration))
                    {
                        errorMessage = "The installed mod changed. Refresh the mod list and try again.";
                        return null;
                    }
                    bool migrating = replacedId != null || IsLegacyTarget(targetPath);
                    if (!ApiCompatibilityService.ValidateInstallPackage(modRoot, about, migrating, out errorMessage))
                        return null;
                    if (!PublishLocalPackage(modRoot, modsPath, targetPath, migrating, replacedId, modId, out backupPath, out errorMessage))
                        return null;
                    PruneModBackups(backupPath, modId);
                }
                var result = new NexusInstallResult();
                result.InstalledModId = modId;
                result.InstalledName = choice.Name;
                result.InstalledPath = targetPath;
                result.BackupPath = backupPath;
                result.DownloadedArchivePath = string.Empty;
                result.VerificationSummary = "About.json id=" + about.id + ", version=" + about.version + ", copied file set verified.";
                return result;
            }
            catch (Exception ex)
            {
                errorMessage = "Install failed: " + ex.Message;
                return null;
            }
        }

        private static void RecordBundleInstall(ArchiveMod choice, NexusInstallResult result, string error,
            List<NexusInstallResult> installed, List<string> warnings)
        {
            if (result != null)
                installed.Add(result);
            else if (!string.IsNullOrEmpty(error))
                warnings.Add(choice.Name + ": " + error);
        }

        private static NexusInstallResult SummarizeBundle(List<NexusInstallResult> installed, List<string> warnings, out string error)
        {
            error = null;
            if (installed.Count == 0)
            {
                if (warnings.Count > 0)
                    error = string.Join(Environment.NewLine, warnings.ToArray());
                return null;
            }

            NexusInstallResult first = installed.FirstOrDefault(result => result.InstalledNexusTarget) ?? installed[0];
            return new NexusInstallResult
            {
                InstalledPath = first.InstalledPath,
                BackupPath = first.BackupPath,
                DownloadedArchivePath = first.DownloadedArchivePath,
                VerificationSummary = first.VerificationSummary,
                InstalledModId = first.InstalledModId,
                InstalledName = first.InstalledName,
                InstalledNexusTarget = first.InstalledNexusTarget,
                BundleInstalls = installed,
                BundleWarnings = warnings
            };
        }

        private static string CreateSwapAttempt(string modsPath, string attemptId)
        {
            string stagingRoot = Path.Combine(modsPath, "_smm_staging");
            EnsureOrdinaryDirectory(stagingRoot);
            return Path.Combine(stagingRoot, LocalSwapPrefix + attemptId);
        }

        private bool PublishLocalPackage(string source, string modsPath, string target, bool migrating, string replacedId, string modId,
            out string backup, out string error)
        {
            backup = null;
            string attempt = CreateSwapAttempt(modsPath, Guid.NewGuid().ToString("N"));
            string payload = Path.Combine(attempt, "payload");
            bool preserveJournal = false;
            try
            {
                CopyDirectoryRecursive(source, payload);
                PreserveRuntimeFiles(Directory.Exists(target) ? target : null, payload, migrating);
                if (!VerifyCopiedFiles(source, payload, out error))
                    return false;
                WritePackageInventory(source, payload);
                return PublishVerifiedPackage(modsPath, attempt, target, replacedId, modId,
                    out backup, out preserveJournal, out error);
            }
            finally
            {
                if (!preserveJournal)
                    TryDeleteDirectory(attempt);
            }
        }

        private bool PublishVerifiedPackage(string modsPath, string attempt, string target, string replacedId, string modId,
            out string backup, out bool preserveJournal, out string error)
        {
            backup = null;
            error = null;
            preserveJournal = false;
            bool published = false;
            string payload = Path.Combine(attempt, "payload");
            try
            {
                if (Directory.Exists(target))
                {
                    string backupRoot = Path.Combine(modsPath, "_smm_backup");
                    EnsureOrdinaryDirectory(backupRoot);
                    backup = CreateUniqueBackupPath(backupRoot, Path.GetFileName(target));
                    // Record both rename destinations before the live directory can disappear.
                    var receipt = new List<string> { Path.GetFileName(target), Path.GetFileName(backup) };
                    if (replacedId != null)
                    {
                        bool enabled = Array.Exists(new LoadOrderService().ReadOrder(modsPath),
                            id => string.Equals(id, replacedId, StringComparison.OrdinalIgnoreCase));
                        receipt.AddRange(new[] { replacedId, modId, enabled ? "enabled" : "disabled" });
                    }
                    AtomicFile.WriteAllText(Path.Combine(attempt, PendingSwapFile), new JavaScriptSerializer().Serialize(receipt));
                    Directory.Move(target, backup);
                    preserveJournal = true;
                    SwapCheckpoint?.Invoke("backup");
                }

                Directory.Move(payload, target);
                published = true;
                SwapCheckpoint?.Invoke("publish");
                if (replacedId != null)
                {
                    new LoadOrderService().ReplaceModId(modsPath, replacedId, modId);
                    SwapCheckpoint?.Invoke("order");
                }
                preserveJournal = false;
                return true;
            }
            catch (Exception ex)
            {
                error = "Install failed: " + ex.Message;
                if (preserveJournal)
                {
                    try
                    {
                        if (published)
                            Directory.Move(target, payload);
                        Directory.Move(backup, target);
                        preserveJournal = false;
                        error += " Backup restored after failed install.";
                    }
                    catch (Exception restoreError)
                    {
                        error += " Previous mod is in " + backup + ". Recovery failed: " + restoreError.Message;
                    }
                }
                return false;
            }
        }

        internal static bool RecoverPendingLocalInstalls(string modsPath)
        {
            if (string.IsNullOrEmpty(modsPath) || !Directory.Exists(modsPath))
                return false;
            lock (InstallSwapLock)
            {
                string stagingRoot = Path.Combine(modsPath, "_smm_staging");
                if (!Directory.Exists(stagingRoot))
                    return false;
                EnsureOrdinaryDirectory(stagingRoot);
                bool restored = false;
                foreach (string attempt in Directory.GetDirectories(stagingRoot, LocalSwapPrefix + "*"))
                {
                    if ((File.GetAttributes(attempt) & FileAttributes.ReparsePoint) != 0)
                        continue;
                    string receipt = Path.Combine(attempt, PendingSwapFile);
                    if (File.Exists(receipt))
                    {
                        string[] names = new JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(receipt));
                        if (names == null || (names.Length != 2 && names.Length != 5) || !IsSwapFolderName(names[0]) || !IsSwapFolderName(names[1]) ||
                            ModPackageSafety.IsReservedModFolderName(names[0]))
                            throw new InvalidDataException("Invalid mod replacement receipt: " + receipt);

                        string target = Path.Combine(modsPath, names[0]);
                        string backupRoot = Path.Combine(modsPath, "_smm_backup");
                        string backup = Path.Combine(backupRoot, names[1]);
                        if (!Directory.Exists(target))
                        {
                            if (!Directory.Exists(backup))
                                throw new DirectoryNotFoundException("Missing mod replacement backup: " + backup);
                            EnsureOrdinaryDirectory(backupRoot);
                            EnsureOrdinaryDirectory(backup);
                            Directory.Move(backup, target);
                            restored = true;
                        }
                        else if (names.Length == 5 && !Directory.Exists(Path.Combine(attempt, "payload")))
                        {
                            // The payload rename completed. Replay before removing the receipt,
                            // including after a crash between saving the order and cleanup.
                            ModTypes.ModAboutInfo about;
                            string liveId, error;
                            NexusMigrationRegistry.Entry migration;
                            if (!NexusMigrationRegistry.TryGet(names[3], out migration) ||
                                !migration.MatchesPackageId(names[3]) || !migration.MatchesAlias(names[2]) ||
                                (names[4] != "enabled" && names[4] != "disabled") ||
                                !ModPackageSafety.TryReadRequiredAbout(target, out about, out liveId, out error) ||
                                !migration.MatchesPackageId(liveId))
                                throw new InvalidDataException("Could not identify the published mod replacement.");

                            new LoadOrderService().ReplaceModId(modsPath, names[2], names[3], names[4] == "enabled");
                            restored = true;
                        }
                    }
                    TryDeleteDirectory(attempt);
                }
                return restored;
            }
        }

        private static bool IsSwapFolderName(string name)
        {
            return !string.IsNullOrEmpty(name) && name != "." && name != ".." &&
                name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.TrimEnd(' ', '.') == name;
        }

        private static void EnsureOrdinaryDirectory(string path)
        {
            Directory.CreateDirectory(path);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot use a linked mod staging or backup directory: " + path);
        }

        private static string FindInstalledModFolder(string modsPath, string modId)
        {
            string[] directories;
            try
            {
                directories = Directory.GetDirectories(modsPath);
            }
            catch
            {
                return null;
            }
            for (int i = 0; i < directories.Length; i++)
            {
                if (ModPackageSafety.IsReservedModFolderName(Path.GetFileName(directories[i])))
                    continue;
                global::Manager.ModTypes.ModAboutInfo about;
                string normalizedId;
                string readError;
                if (ModPackageSafety.TryReadRequiredAbout(directories[i], out about, out normalizedId, out readError) &&
                    string.Equals(normalizedId, modId, StringComparison.OrdinalIgnoreCase))
                    return directories[i];
            }
            return null;
        }

        private static bool IsInsideDirectory(string path, string directory)
        {
            string fullPath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string fullDirectory = EnsureTrailingDirectorySeparator(Path.GetFullPath(directory));
            return fullPath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase);
        }

        private static bool ValidateTargetContext(string modsPath, NexusInstallTargetContext targetContext, out string errorMessage)
        {
            errorMessage = null;
            if (targetContext == null || string.IsNullOrEmpty(targetContext.ExistingInstalledPath))
                return true;

            string fullModsPath = EnsureTrailingDirectorySeparator(Path.GetFullPath(modsPath));
            string fullTargetPath = Path.GetFullPath(targetContext.ExistingInstalledPath);
            if (!fullTargetPath.StartsWith(fullModsPath, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "Selected installed mod is outside the configured Mods folder.";
                return false;
            }

            if (!Directory.Exists(fullTargetPath))
            {
                errorMessage = "Selected installed mod folder no longer exists: " + fullTargetPath;
                return false;
            }

            return true;
        }

        private static bool CanWriteToDirectory(string directoryPath, out string errorMessage)
        {
            errorMessage = null;
            try
            {
                string testPath = Path.Combine(directoryPath, ".smm_write_test_" + Guid.NewGuid().ToString("N") + ".tmp");
                using (FileStream stream = File.Open(testPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] marker = System.Text.Encoding.ASCII.GetBytes("SMM");
                    stream.Write(marker, 0, marker.Length);
                }

                TryDeleteFile(testPath);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = "Mods folder is not writable. Run SMM with permission to update this Sheltered install or choose a writable test install. " + ex.Message;
                return false;
            }
        }

        private static string ResolveTargetPath(
            string modsPath,
            NexusInstallTargetContext targetContext,
            string fallbackFolderName)
        {
            if (targetContext != null && !string.IsNullOrEmpty(targetContext.ExistingInstalledPath))
                return Path.GetFullPath(targetContext.ExistingInstalledPath);

            return Path.Combine(modsPath, fallbackFolderName);
        }

        private static string ResolveInstallFolderName(
            string sourceModRoot,
            string extractPath,
            global::Manager.ModTypes.ModAboutInfo sourceAbout,
            NexusRemoteMod mod)
        {
            string folderName = Path.GetFileName(sourceModRoot);
            if (IsSameDirectory(sourceModRoot, extractPath))
            {
                folderName = FirstNonEmpty(
                    sourceAbout != null ? sourceAbout.id : null,
                    sourceAbout != null ? sourceAbout.name : null,
                    mod != null ? mod.Name : null,
                    mod != null && mod.ModId > 0 ? "NexusMod_" + mod.ModId.ToString() : "NexusMod");
            }

            folderName = SanitizeFolderName(folderName);
            return string.IsNullOrEmpty(folderName) ? "NexusMod" : folderName;
        }

        private static bool IsSameDirectory(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
                return false;

            return string.Equals(
                Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null)
                return string.Empty;

            for (int i = 0; i < values.Length; i++)
            {
                if (!string.IsNullOrEmpty(values[i]))
                    return values[i].Trim();
            }

            return string.Empty;
        }

        private static string SanitizeFolderName(string value)
        {
            string text = string.IsNullOrEmpty(value) ? string.Empty : value.Trim();
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
                text = text.Replace(invalid[i], '_');

            return text.Trim(' ', '.');
        }

        private static string CreateUniqueBackupPath(string backupRoot, string targetFolderName)
        {
            string safeName = string.IsNullOrEmpty(targetFolderName) ? "NexusMod" : targetFolderName;
            foreach (char invalid in Path.GetInvalidFileNameChars())
                safeName = safeName.Replace(invalid, '_');

            string prefix = safeName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string candidate = Path.Combine(backupRoot, prefix);
            int suffix = 1;
            while (Directory.Exists(candidate) || File.Exists(candidate))
            {
                candidate = Path.Combine(backupRoot, prefix + "_" + suffix.ToString());
                suffix++;
            }

            return candidate;
        }

        private static bool VerifyInstalledMod(
            string sourceModRoot,
            string targetPath,
            NexusRemoteMod mod,
            NexusRemoteModFile file,
            string expectedModId,
            out string verificationSummary,
            out string errorMessage)
        {
            verificationSummary = string.Empty;
            errorMessage = null;

            if (string.IsNullOrEmpty(targetPath) || !Directory.Exists(targetPath))
            {
                errorMessage = "Installed mod folder is missing.";
                return false;
            }

            global::Manager.ModTypes.ModAboutInfo about;
            string normalizedId;
            if (!ModPackageSafety.TryReadRequiredAbout(targetPath, out about, out normalizedId, out errorMessage))
                return false;

            if (!string.Equals(normalizedId, expectedModId, StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "The copied package does not match the downloaded mod.";
                return false;
            }

            if (!VerifyCopiedFiles(sourceModRoot, targetPath, out errorMessage))
                return false;

            WriteNexusMetadata(targetPath, mod.GameDomain, mod.ModId);
            string nexusJson = Path.Combine(Path.Combine(targetPath, "About"), "Nexus.json");
            if (!File.Exists(nexusJson))
            {
                errorMessage = "Installed Nexus metadata file was not written.";
                return false;
            }

            verificationSummary = "About.json id=" + about.id
                + ", version=" + about.version
                + ", copied file set verified"
                + ", nexusModId=" + (mod != null ? mod.ModId.ToString() : "unknown")
                + ", fileId=" + (file != null ? file.FileId.ToString() : "unknown") + ".";
            return true;
        }

        private static bool IsSupportedZipArchive(string archivePath)
        {
            if (string.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
                return false;

            try
            {
                using (FileStream stream = File.Open(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length < 4)
                        return false;

                    byte[] header = new byte[4];
                    int read = stream.Read(header, 0, header.Length);
                    if (read < 4)
                        return false;

                    return header[0] == 0x50
                        && header[1] == 0x4b
                        && (header[2] == 0x03 || header[2] == 0x05 || header[2] == 0x07)
                        && (header[3] == 0x04 || header[3] == 0x06 || header[3] == 0x08);
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool VerifyCopiedFiles(string sourceModRoot, string targetPath, out string errorMessage)
        {
            errorMessage = null;
            if (string.IsNullOrEmpty(sourceModRoot) || !Directory.Exists(sourceModRoot))
            {
                errorMessage = "Extracted source mod folder is unavailable for verification.";
                return false;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(sourceModRoot, "*", SearchOption.AllDirectories);
            }
            catch (Exception ex)
            {
                errorMessage = "Could not enumerate extracted files for verification: " + ex.Message;
                return false;
            }

            for (int i = 0; i < files.Length; i++)
            {
                string relative = GetRelativePath(sourceModRoot, files[i]);
                string installed = Path.Combine(targetPath, relative);
                if (!File.Exists(installed))
                {
                    errorMessage = "Expected installed file is missing: " + relative;
                    return false;
                }

                try
                {
                    FileInfo sourceInfo = new FileInfo(files[i]);
                    FileInfo installedInfo = new FileInfo(installed);
                    if (sourceInfo.Length != installedInfo.Length)
                    {
                        errorMessage = "Installed file length mismatch: " + relative;
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    errorMessage = "Could not verify installed file '" + relative + "': " + ex.Message;
                    return false;
                }
            }

            return true;
        }

        private static string GetRelativePath(string root, string path)
        {
            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            if (fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                return fullPath.Substring(fullRoot.Length);
            return Path.GetFileName(path);
        }

        private static string EnsureTrailingDirectorySeparator(string path)
        {
            if (string.IsNullOrEmpty(path))
                return Path.DirectorySeparatorChar.ToString();

            char last = path[path.Length - 1];
            if (last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar)
                return path;

            return path + Path.DirectorySeparatorChar;
        }

        private static string GetManagerBinPath()
        {
            string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (string.IsNullOrEmpty(exeDir))
                return Path.GetTempPath();

            if (string.Equals(Path.GetFileName(exeDir), "bin", StringComparison.OrdinalIgnoreCase))
                return exeDir;

            string binDir = Path.Combine(exeDir, "bin");
            try
            {
                if (!Directory.Exists(binDir))
                    Directory.CreateDirectory(binDir);
            }
            catch
            {
                return exeDir;
            }

            return binDir;
        }

        private static bool TrySelectArchiveMods(string source, string isolated,
            Func<IList<ArchiveMod>, IList<string>, IList<ArchiveMod>> selectArchiveMods,
            out List<ArchiveMod> selected, out bool bundle, out string error)
        {
            selected = new List<ArchiveMod>();
            bundle = false;
            error = null;
            var roots = new List<ArchiveMod>();
            foreach (string file in Directory.GetFiles(source, "About.json", SearchOption.AllDirectories))
            {
                string aboutDir = Path.GetDirectoryName(file);
                if (!string.Equals(Path.GetFileName(aboutDir), "About", StringComparison.OrdinalIgnoreCase))
                    continue;
                string root = Path.GetDirectoryName(aboutDir);
                ModTypes.ModAboutInfo about;
                string id;
                if (!ModPackageSafety.TryReadRequiredAbout(root, out about, out id, out error))
                {
                    error = "A mod in this package has invalid About.json. " + error;
                    return false;
                }
                roots.Add(new ArchiveMod { Root = root, Id = id, About = about });
            }

            if (roots.Count == 0)
            {
                error = "No About/About.json mod package was found.";
                return false;
            }
            if (roots.Count == 1)
            {
                selected.Add(roots[0]);
                return true;
            }

            bundle = true;
            var choices = new List<ArchiveMod>();
            var duplicateChoices = new List<string>();
            foreach (var group in roots.GroupBy(root => root.Id, StringComparer.OrdinalIgnoreCase))
            {
                var versions = group.ToList();
                ArchiveMod best = versions[0];
                if (versions.Count > 1)
                {
                    if (versions.Any(candidate => !System.Text.RegularExpressions.Regex.IsMatch(
                        NexusVersionComparer.Normalize(candidate.About.version), @"^\d+(?:\.\d+)*(?:[-+][a-zA-Z0-9.-]+)?$")))
                    {
                        error = "The versions of " + best.Name + " can't be compared. Install a single copy.";
                        return false;
                    }
                    versions.Sort((left, right) => NexusVersionComparer.CompareVersions(right.Version, left.Version));
                    best = versions[0];
                    if (NexusVersionComparer.CompareVersions(best.Version, versions[1].Version) == 0)
                    {
                        error = "Several copies of " + best.Name + " claim version " + best.Version + ". Install a single copy.";
                        return false;
                    }
                    duplicateChoices.Add(best.Name + ": version " + best.Version + " is the newest copy.");
                }
                choices.Add(best);
            }

            if (selectArchiveMods == null)
            {
                error = "This archive contains several packages. Open it in Mod Manager to choose which mods to install.";
                return false;
            }

            choices.Sort((left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name));
            var chosen = selectArchiveMods(choices.AsReadOnly(), duplicateChoices.AsReadOnly());
            if (chosen == null || chosen.Count == 0)
                return false;

            var excluded = new HashSet<string>(roots.Select(root => root.Root), StringComparer.OrdinalIgnoreCase);
            foreach (ArchiveMod choice in choices.Where(chosen.Contains))
            {
                // Isolate each package before it enters the usual staging and verification path.
                string payload = Path.Combine(isolated, selected.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                CopyDirectoryRecursive(choice.Root, payload, excluded);
                selected.Add(new ArchiveMod { Root = payload, Id = choice.Id, About = choice.About });
            }
            return selected.Count > 0;
        }

        private static void WriteNexusMetadata(string installedModPath, string gameDomain, int modId)
        {
            if (string.IsNullOrEmpty(installedModPath) || modId <= 0)
                return;

            string aboutDir = Path.Combine(installedModPath, "About");
            if (!Directory.Exists(aboutDir))
                Directory.CreateDirectory(aboutDir);

            var serializer = new JavaScriptSerializer();

            var jsonData = new
            {
                gameDomain = (gameDomain ?? string.Empty).Trim().ToLowerInvariant(),
                modId = modId
            };

            string jsonPath = Path.Combine(aboutDir, "Nexus.json");
            AtomicFile.WriteAllText(jsonPath, serializer.Serialize(jsonData));
        }

        private const string PackageInventory = "About/_smm_package_files.json";

        private static void WritePackageInventory(string source, string target)
        {
            var files = new List<string>();
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                files.Add(file.Substring(source.TrimEnd(Path.DirectorySeparatorChar).Length + 1));
            AtomicFile.WriteAllText(Path.Combine(target, PackageInventory), new JavaScriptSerializer().Serialize(files));
        }

        private static void PreserveRuntimeFiles(string backup, string target, bool migrating = false)
        {
            if (string.IsNullOrEmpty(backup))
                return;
            var shipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string inventory = Path.Combine(backup, PackageInventory);
            if (File.Exists(inventory))
            {
                // An unreadable inventory must abort the update rather than risk losing user files.
                string[] paths = new JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(inventory));
                if (paths == null)
                    throw new InvalidDataException("The previous package inventory is invalid.");
                foreach (string path in paths)
                    shipped.Add(path.Replace('/', Path.DirectorySeparatorChar));
            }
            // Older installs have no inventory. Retain their unknown files conservatively.
            PreserveRuntimeDirectory(backup, target, "", shipped, migrating);
        }

        private static void PreserveRuntimeDirectory(string source, string target, string relative, HashSet<string> shipped, bool migrating)
        {
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Cannot preserve runtime files through a directory link: " + source);
            foreach (string file in Directory.GetFiles(source))
            {
                string path = Path.Combine(relative, Path.GetFileName(file));
                string destination = Path.Combine(target, path);
                // Legacy installs usually lack an inventory. Their DLLs must
                // stay in the backup even when the port renamed or removed them.
                if (migrating && path.StartsWith("Assemblies" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (shipped.Contains(path) || path.Replace('\\', '/') == PackageInventory ||
                    File.Exists(destination) || Directory.Exists(destination))
                    continue;
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Cannot preserve a runtime file link: " + file);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(file, destination);
            }
            foreach (string directory in Directory.GetDirectories(source))
            {
                string path = Path.Combine(relative, Path.GetFileName(directory));
                if (!File.Exists(Path.Combine(target, path)))
                    PreserveRuntimeDirectory(directory, target, path, shipped, migrating);
            }
        }

        private static void PruneModBackups(string retained, string modId)
        {
            if (string.IsNullOrEmpty(retained))
                return;
            try
            {
                foreach (string directory in Directory.GetDirectories(Path.GetDirectoryName(retained)))
                {
                    if (string.Equals(directory, retained, StringComparison.OrdinalIgnoreCase) ||
                        (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                        continue;
                    global::Manager.ModTypes.ModAboutInfo about;
                    string id, error;
                    if (ModPackageSafety.TryReadRequiredAbout(directory, out about, out id, out error) &&
                        string.Equals(id, modId, StringComparison.OrdinalIgnoreCase))
                        Directory.Delete(directory, true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Could not prune mod backups: " + ex.Message);
            }
        }

        private static void CopyDirectoryRecursive(string sourcePath, string destinationPath, HashSet<string> excludedRoots = null)
        {
            if (!Directory.Exists(destinationPath))
                Directory.CreateDirectory(destinationPath);

            foreach (var file in Directory.GetFiles(sourcePath))
            {
                string name = Path.GetFileName(file);
                string target = Path.Combine(destinationPath, name);
                File.Copy(file, target, true);
            }

            foreach (var directory in Directory.GetDirectories(sourcePath))
            {
                if (excludedRoots != null && excludedRoots.Contains(directory))
                    continue;
                string name = Path.GetFileName(directory);
                string target = Path.Combine(destinationPath, name);
                CopyDirectoryRecursive(directory, target, excludedRoots);
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
                return;

            try { Directory.Delete(path, true); }
            catch { }
        }

        private static void TryDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;

            try { File.Delete(path); }
            catch { }
        }
    }
}
