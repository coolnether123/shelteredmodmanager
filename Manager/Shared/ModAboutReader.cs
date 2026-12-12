using System;
using System.Collections.Generic;
using System.IO;
using Manager.Core.Services;

namespace Manager
{
    /// <summary>
    /// Manager-local About.json reader (no ModAPI dependency).
    /// Uses SimpleJsonParser to avoid loading System.Web.Extensions.dll on startup.
    /// </summary>
    internal static class ModAboutReader
    {
        internal static bool TryLoad(string modDirectory, out ModTypes.ModAboutInfo about, out string normalizedId, out string displayName, out string previewPath, bool propagateIoErrors = false)
        {
            about = null;
            normalizedId = null;
            displayName = Path.GetFileName(modDirectory);
            previewPath = null;

            try
            {
                var aboutJson = Path.Combine(modDirectory ?? string.Empty, "About\\About.json");
                if (!propagateIoErrors && !File.Exists(aboutJson)) return false;
                var text = File.ReadAllText(aboutJson);
                about = ParseAboutJson(text);
                if (about == null) return false;

                normalizedId = NormalizeId(about.id, displayName);
                displayName = string.IsNullOrEmpty(about.name) ? displayName : about.name;

                var preview = Path.Combine(modDirectory, "About\\preview.png");
                if (File.Exists(preview)) previewPath = preview;
                return true;
            }
            catch (Exception ex)
            {
                if (propagateIoErrors && ((ex is IOException && !(ex is FileNotFoundException) &&
                    !(ex is DirectoryNotFoundException)) || ex is UnauthorizedAccessException))
                    throw;
                return false;
            }
        }

        internal static ModTypes.ModAboutInfo ParseAboutJson(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;

            Dictionary<string, object> obj = SimpleJsonParser.ParseObject(text);
            if (obj == null)
                return null;

            var info = new ModTypes.ModAboutInfo();
            info.id = SimpleJsonParser.GetString(obj, "id");
            info.name = SimpleJsonParser.GetString(obj, "name");
            info.version = SimpleJsonParser.GetString(obj, "version");
            info.description = SimpleJsonParser.GetString(obj, "description");
            info.entryType = SimpleJsonParser.GetString(obj, "entryType");
            info.authors = SimpleJsonParser.GetStringArray(obj, "authors");
            info.dependsOn = SimpleJsonParser.GetStringArray(obj, "dependsOn");
            info.loadBefore = SimpleJsonParser.GetStringArray(obj, "loadBefore");
            info.loadAfter = SimpleJsonParser.GetStringArray(obj, "loadAfter");
            info.tags = SimpleJsonParser.GetStringArray(obj, "tags");
            info.website = SimpleJsonParser.GetString(obj, "website");
            info.requiredModApiVersion = SimpleJsonParser.GetString(obj, "requiredModApiVersion");
            info.modApiVersion = SimpleJsonParser.GetString(obj, "modApiVersion");
            info.requiredShelteredApiVersion = SimpleJsonParser.GetString(obj, "requiredShelteredApiVersion");
            info.shelteredApiVersion = SimpleJsonParser.GetString(obj, "shelteredApiVersion");
            info.nexusGameDomain = SimpleJsonParser.GetString(obj, "nexusGameDomain");
            info.nexusModId = SimpleJsonParser.GetInt32(obj, "nexusModId");
            return info;
        }

        private static string NormalizeId(string rawId, string fallbackName)
        {
            var candidate = string.IsNullOrEmpty(rawId) ? fallbackName : rawId;
            return (candidate ?? string.Empty).Trim().ToLowerInvariant();
        }
    }
}
