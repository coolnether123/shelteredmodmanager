using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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

        /// <summary>
        /// Validates the entire XML document to EOF and extracts SaveInfo metadata.
        /// Never stops early at &lt;/SaveInfo&gt;, so truncated bodies fail validation cleanly.
        /// </summary>
        internal static bool TryRead(byte[] xmlBytes, SaveInfo target, out string error)
        {
            if (VanillaPerfSettings.EnableVanillaPerfFixes)
                return TryReadValidatedStreaming(xmlBytes, target, out error);

            return TryReadDom(xmlBytes, target, out error);
        }

        /// <summary>
        /// Forward-only validated reader that checks full-document XML well-formedness
        /// without allocating an XmlDocument DOM.
        /// </summary>
        internal static bool TryReadValidatedStreaming(byte[] xmlBytes, SaveInfo target, out string error)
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
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var activeNames = new List<string>();
                var activeDepths = new List<int>();
                var activeTexts = new List<StringBuilder>();
                bool sawRoot = false;

                using (var stream = new MemoryStream(xmlBytes, 0, xmlBytes.Length, false))
                using (var reader = CreateReader(stream))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element)
                        {
                            sawRoot = true;
                            if (MetadataNames.Contains(reader.Name) && seen.Add(reader.Name))
                            {
                                if (reader.IsEmptyElement)
                                {
                                    values.Add(reader.Name, string.Empty);
                                }
                                else
                                {
                                    activeNames.Add(reader.Name);
                                    activeDepths.Add(reader.Depth);
                                    activeTexts.Add(new StringBuilder());
                                }
                            }
                        }
                        else if (activeNames.Count > 0)
                        {
                            if (reader.NodeType == XmlNodeType.EndElement)
                            {
                                int top = activeDepths.Count - 1;
                                if (activeDepths[top] == reader.Depth)
                                {
                                    values.Add(activeNames[top], activeTexts[top].ToString());
                                    activeNames.RemoveAt(top);
                                    activeDepths.RemoveAt(top);
                                    activeTexts.RemoveAt(top);
                                }
                            }
                            else if (reader.NodeType == XmlNodeType.Text ||
                                     reader.NodeType == XmlNodeType.CDATA ||
                                     reader.NodeType == XmlNodeType.Whitespace ||
                                     reader.NodeType == XmlNodeType.SignificantWhitespace)
                            {
                                string text = reader.Value;
                                for (int i = 0; i < activeTexts.Count; i++)
                                    activeTexts[i].Append(text);
                            }
                        }
                    }
                }

                if (!sawRoot)
                {
                    error = "Root element is missing.";
                    return false;
                }

                ReadFields(target, name =>
                {
                    string value;
                    return values.TryGetValue(name, out value) ? value : null;
                });
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Preview-only reader for a file prefix (never used for save validation or mirror import).
        /// Stops at &lt;/SaveInfo&gt; only when every metadata field is present in the header.
        /// Callers must pair this with whole-file validation or tail verification for truncated saves.
        /// </summary>
        internal static bool TryReadHeaderPreview(
            byte[] xmlBytes,
            int length,
            SaveInfo target,
            out string rootElementName,
            out bool foundCompleteSaveInfo,
            out string error)
        {
            rootElementName = null;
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

                    rootElementName = reader.Name;
                    bool headerIsRoot = rootElementName == "SaveInfo";
                    if (!headerIsRoot &&
                        (MetadataNames.Contains(rootElementName) || reader.IsEmptyElement || !reader.Read() ||
                         reader.MoveToContent() != XmlNodeType.Element ||
                         reader.Depth != 1 || reader.Name != "SaveInfo"))
                        return true;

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
            catch (DecoderFallbackException ex)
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
