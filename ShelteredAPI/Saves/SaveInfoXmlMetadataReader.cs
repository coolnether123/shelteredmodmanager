using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using ShelteredAPI.Harmony;

namespace ShelteredAPI.Saves
{
    internal static class SaveInfoXmlMetadataReader
    {
        private static readonly HashSet<string> MetadataNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "familyName", "daysSurvived", "difficultySetting", "timestamp", "mapSize", "fogSetting",
            "rainDifficulty", "resourcesDifficulty", "breachDifficulty", "factionDifficulty", "moodDifficulty"
        };

        internal static bool TryRead(byte[] xmlBytes, SaveInfo target, out string error)
        {
            bool complete;
            if (xmlBytes != null && VanillaPerfSettings.EnableVanillaPerfFixes &&
                TryReadStreaming(xmlBytes, xmlBytes.Length, target, out complete, out error) && complete)
                return true;

            return TryReadDom(xmlBytes, target, out error);
        }

        internal static bool TryReadStreaming(byte[] xmlBytes, int length, SaveInfo target,
            out bool foundCompleteSaveInfo, out string error)
        {
            foundCompleteSaveInfo = false;
            error = null;
            if (target == null || xmlBytes == null || length <= 0 || length > xmlBytes.Length)
            {
                error = "Missing SaveInfo target or XML payload.";
                return false;
            }

            try
            {
                using (var stream = new MemoryStream(xmlBytes, 0, length, false))
                using (var reader = CreateReader(stream))
                {
                    reader.WhitespaceHandling = WhitespaceHandling.Significant;
                    if (reader.MoveToContent() != XmlNodeType.Element)
                        return true;

                    bool headerIsRoot = reader.Name == "SaveInfo";
                    if (!headerIsRoot &&
                        (MetadataNames.Contains(reader.Name) || reader.IsEmptyElement || !reader.Read() ||
                         reader.MoveToContent() != XmlNodeType.Element ||
                         reader.Depth != 1 || reader.Name != "SaveInfo"))
                        return true;

                    // The legacy reader uses the first match across the entire document.
                    // For vanilla saves the header comes first, but missing values may appear later.
                    var values = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (!reader.IsEmptyElement)
                    {
                        int headerDepth = reader.Depth;
                        reader.Read();
                        while (reader.Depth > headerDepth)
                        {
                            if (reader.NodeType == XmlNodeType.Element &&
                                MetadataNames.Contains(reader.Name) && !values.ContainsKey(reader.Name))
                            {
                                string name = reader.Name;
                                values.Add(name, reader.ReadElementContentAsString());
                            }
                            else if (!reader.Read())
                            {
                                return true;
                            }
                        }

                        if (reader.NodeType != XmlNodeType.EndElement || reader.Name != "SaveInfo")
                            return true;
                    }

                    if (!headerIsRoot && values.Count != MetadataNames.Count)
                        return true;

                    ReadFields(target, name =>
                    {
                        string value;
                        return values.TryGetValue(name, out value) ? value : null;
                    });
                    foundCompleteSaveInfo = true;
                    return true;
                }
            }
            catch (XmlException ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static bool TryReadDom(byte[] xmlBytes, SaveInfo target, out string error)
        {
            error = null;
            if (target == null)
            {
                error = "Target SaveInfo was null.";
                return false;
            }

            if (xmlBytes == null || xmlBytes.Length == 0)
            {
                error = "XML payload was empty.";
                return false;
            }

            try
            {
                var document = new XmlDocument { XmlResolver = null };
                using (var stream = new MemoryStream(xmlBytes))
                using (var reader = CreateReader(stream))
                    document.Load(reader);

                ReadFields(target, name =>
                {
                    XmlNode node = document.GetElementsByTagName(name)[0];
                    return node == null ? null : node.InnerText;
                });
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static SaveInfo ReadOrDefault(byte[] xmlBytes)
        {
            SaveInfo info = new SaveInfo();
            string error;
            TryRead(xmlBytes, info, out error);
            return info;
        }

        private static XmlTextReader CreateReader(Stream stream)
        {
            return new XmlTextReader(stream) { ProhibitDtd = true, XmlResolver = null };
        }

        private static void ReadFields(SaveInfo target, Func<string, string> read)
        {
            target.familyName = read("familyName") ?? "Unknown";
            target.daysSurvived = ReadInt(read("daysSurvived"), 0);
            target.difficulty = ReadInt(read("difficultySetting"), 1);
            target.saveTime = read("timestamp") ?? string.Empty;
            string mapSize = read("mapSize");
            target.hasMapSizeMetadata = mapSize != null;
            target.mapSize = ReadInt(mapSize, 0);
            bool fog;
            target.fog = bool.TryParse(read("fogSetting"), out fog) && fog;
            target.rainDiff = ReadInt(read("rainDifficulty"), 1);
            target.resourceDiff = ReadInt(read("resourcesDifficulty"), 1);
            target.breachDiff = ReadInt(read("breachDifficulty"), 1);
            target.factionDiff = ReadInt(read("factionDifficulty"), 1);
            target.moodDiff = ReadInt(read("moodDifficulty"), 1);
        }

        private static int ReadInt(string text, int fallback)
        {
            int value;
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : fallback;
        }
    }
}
