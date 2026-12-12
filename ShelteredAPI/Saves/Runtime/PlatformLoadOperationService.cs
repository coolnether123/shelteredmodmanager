using Smm.Saves;
using System;
using System.IO;
using System.Text;
using ModAPI.Core;

namespace ShelteredAPI.Saves.Runtime
{
    internal sealed class PlatformLoadOperationService
    {
        private readonly PlatformSave_Base _inner;
        private string _customLoadedXml;
        private byte[] _verifiedVanillaData;
        private bool _rejectedAutoLoad;

        internal PlatformLoadOperationService(PlatformSave_Base inner)
        {
            _inner = inner;
        }

        internal bool Load(SaveManager.SaveType type)
        {
            _customLoadedXml = null;
            _verifiedVanillaData = null;
            _rejectedAutoLoad = false;
            SaveRuntimeState.Target nextLoadTarget;
            if (SaveRuntimeState.TryGetPendingLoad(type, out nextLoadTarget) && nextLoadTarget != null)
            {
                return nextLoadTarget.SaveId == null && nextLoadTarget.ExpectedSaveIdentity != null
                    ? LoadVerifiedVanillaTarget(type, nextLoadTarget.ExpectedSaveIdentity)
                    : LoadCustomTarget(type, nextLoadTarget);
            }

            if (SaveRuntimeState.HasActiveCustomSessionFor(type))
            {
                SaveEntry active = SaveRuntimeState.ActiveCustomSave;
                return LoadCustomTarget(type, new SaveRuntimeState.Target { ScenarioId = active.scenarioId, SaveId = active.id });
            }

            MMLog.WriteDebug(string.Format("No custom load target. Passing load for slot={0} to vanilla handler.", type));
            if (ModRuntime.IsQuitting)
            {
                ModRuntime.MarkSaveExit("PlatformLoad.FallbackVanilla", "type=" + type);
            }

            SaveRuntimeState.ClearActiveCustomSession();
            return _inner.PlatformLoad(type);
        }

        internal bool GetLoadedData(out byte[] data)
        {
            if (_rejectedAutoLoad)
            {
                data = null;
                return false;
            }
            if (_verifiedVanillaData != null)
            {
                data = _verifiedVanillaData;
                return true;
            }

            if (!string.IsNullOrEmpty(_customLoadedXml))
            {
                data = Encoding.UTF8.GetBytes(_customLoadedXml);
                return true;
            }

            return _inner.PlatformGetLoadedData(out data);
        }

        private bool LoadCustomTarget(SaveManager.SaveType type, SaveRuntimeState.Target target)
        {
            try
            {
                string scenarioId = SaveStorageRouter.NormalizeScenarioId(target.ScenarioId);
                string saveId = target.SaveId;

                SaveEntry entry = SaveStorageRouter.Get(scenarioId, saveId);
                if (entry == null)
                {
                    MMLog.WriteWarning(string.Format("[PlatformLoad] Pending custom target missing: scenario={0}, saveId={1}. Clearing redirect for {2}.", scenarioId, saveId, type));
                    if (target.ExpectedSaveIdentity != null) return RejectAutoLoad(type);
                    ClearFailedCustomLoad(type);
                    return false;
                }

                string path = DirectoryProvider.EntryPath(scenarioId, entry.absoluteSlot);
                if (!File.Exists(path))
                {
                    MMLog.WriteWarning(string.Format("[PlatformLoad] Pending custom save file missing: {0}. Clearing redirect for {1}.", path, type));
                    if (target.ExpectedSaveIdentity != null) return RejectAutoLoad(type);
                    ClearFailedCustomLoad(type);
                    return false;
                }

                if (target.ExpectedSaveIdentity == null)
                {
                    _customLoadedXml = File.ReadAllText(path);
                }
                else
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    if (!MatchesIdentity(bytes, target.ExpectedSaveIdentity))
                        return RejectAutoLoad(type);
                    using (var reader = new StreamReader(new MemoryStream(bytes)))
                        _customLoadedXml = reader.ReadToEnd();
                }
                VanillaSaveRoute mirrorRoute;
                bool isMirroredVanilla = SaveRuntimeState.TryConsumePendingMirroredVanillaLoad(type, out mirrorRoute)
                    || SaveRegistryCore.TryGetStandardVanillaMirrorRoute(type, scenarioId, entry, out mirrorRoute);

                if (isMirroredVanilla)
                    SaveRuntimeState.SetActiveMirroredVanillaSession(type, entry, mirrorRoute);
                else
                    SaveRuntimeState.SetActiveCustomSession(type, entry);

                SaveRuntimeState.ClearPendingLoad(type);
                MMLog.WriteInfo(string.Format("[PlatformLoad] Loaded redirected save. proxySlot={0}, scenario={1}, saveId={2}, absoluteSlot={3}", type, scenarioId, saveId, entry.absoluteSlot));
                return true;
            }
            catch (Exception ex)
            {
                MMLog.WriteError("custom load error: " + ex);
                if (target.ExpectedSaveIdentity != null) return RejectAutoLoad(type);
                ClearFailedCustomLoad(type);
                return false;
            }
        }

        private bool LoadVerifiedVanillaTarget(SaveManager.SaveType type, string identity)
        {
            try
            {
                byte[] data;
                if (_inner.PlatformLoad(type) && _inner.PlatformGetLoadedData(out data) && MatchesIdentity(data, identity))
                {
                    _verifiedVanillaData = data;
                    SaveRuntimeState.ClearPendingLoad(type);
                    return true;
                }
            }
            catch (Exception ex)
            {
                MMLog.WriteWarning("[PlatformLoad] Auto-load failed: " + ex.Message);
            }
            return RejectAutoLoad(type);
        }

        private bool RejectAutoLoad(SaveManager.SaveType type)
        {
            _rejectedAutoLoad = true;
            ClearFailedCustomLoad(type);
            MMLog.WriteWarning("[AutoLoad] The selected save changed before it could be loaded. Choose it again in Manager.");
            return false;
        }

        private static bool MatchesIdentity(byte[] bytes, string identity)
        {
            return bytes != null && string.Equals(AutoLoadSaveIdentity.Compute(bytes), identity, StringComparison.Ordinal);
        }

        private void ClearFailedCustomLoad(SaveManager.SaveType type)
        {
            SaveRuntimeState.ClearPendingLoad(type);
            _customLoadedXml = null;
            SaveRuntimeState.ClearActiveCustomSession();
        }
    }
}
