using Smm.Saves;
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Manager.Core.Models;

namespace Manager.Core.Services
{
    public class SaveDiscoveryService
    {
        private static readonly byte[] XorKey = { 172, 242, 115, 58, 254, 222, 170, 33, 48, 13, 167, 21, 139, 109, 74, 186, 171 };
        private static readonly byte[] XorOrder = { 0, 2, 4, 1, 6, 15, 13, 16, 8, 3, 12, 10, 5, 9, 11, 7, 14 };

        public List<SaveSlotInfo> DiscoverSaves(string gamePath)
        {
            var results = new List<SaveSlotInfo>();
            if (string.IsNullOrEmpty(gamePath) || !File.Exists(gamePath))
                return results;

            string gameDir = Path.GetDirectoryName(gamePath);
            
            // 1. Discover Vanilla Saves (Slots 1-3)
            string vanillaSavesDir = Path.Combine(gameDir, "saves");
            for (int i = 1; i <= 3; i++)
            {
                string fileName = $"savedata_0{i}.dat";
                string fullPath = Path.Combine(vanillaSavesDir, fileName);
                if (File.Exists(fullPath))
                {
                    var info = ReadVanillaSave(fullPath, i);
                    if (info != null) results.Add(info);
                }
            }

            // 2. Discover Custom Saves (Slots 4+)
            // Path: <GameRoot>/mods/ModAPI/Saves/Standard/Slot_X/SaveData.xml
            string customSavesRoot = Path.Combine(gameDir, Path.Combine("mods", Path.Combine("ModAPI", "Saves")));
            string standardSavesDir = Path.Combine(customSavesRoot, "Standard");
            
            if (Directory.Exists(standardSavesDir))
            {
                var slotDirs = Directory.GetDirectories(standardSavesDir, "Slot_*");
                foreach (var slotDir in slotDirs)
                {
                    string dirName = Path.GetFileName(slotDir);
                    if (int.TryParse(dirName.Substring(5), out int absoluteSlot))
                    {
                        if (absoluteSlot < 4) continue; // Should be handled by vanilla if they were there, but API starts custom at 4

                        string xmlPath = Path.Combine(slotDir, "SaveData.xml");
                        if (File.Exists(xmlPath))
                        {
                            var info = ReadCustomSave(xmlPath, absoluteSlot);
                            if (info != null) results.Add(info);
                        }
                    }
                }
            }

            // Sort by absolute slot
            results.Sort((a, b) => a.AbsoluteSlot.CompareTo(b.AbsoluteSlot));
            return results;
        }

        private SaveSlotInfo ReadVanillaSave(string path, int slot)
        {
            try
            {
                byte[] encrypted = File.ReadAllBytes(path);
                byte[] decrypted = Decrypt(encrypted);
                return ParseSaveXml(decrypted, slot, false);
            }
            catch { return null; }
        }

        private SaveSlotInfo ReadCustomSave(string path, int slot)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var save = ParseSaveXml(bytes, slot, true);
                if (save != null && !string.IsNullOrEmpty(save.AutoLoadIdentity))
                    save.AutoLoadIdentity = ReadCustomLineage(Path.GetDirectoryName(path)) ?? save.AutoLoadIdentity;
                return save;
            }
            catch { return null; }
        }

        private static string ReadCustomLineage(string slotDirectory)
        {
            try
            {
                var file = new FileInfo(Path.Combine(slotDirectory, "backup.identity.json"));
                if (!file.Exists || file.Length > 4096)
                    return null;

                var data = SimpleJsonParser.ParseObject(File.ReadAllText(file.FullName));
                object schema;
                object lineage;
                if (data == null || !data.TryGetValue("schemaVersion", out schema) || !(schema is long && (long)schema == 1L)
                    || !data.TryGetValue("lineageId", out lineage))
                    return null;
                return AutoLoadSaveIdentity.FromLineage(lineage as string);
            }
            catch
            {
                return null;
            }
        }

        private SaveSlotInfo ParseSaveXml(byte[] bytes, int slot, bool isCustom)
        {
            try
            {
                var info = new SaveSlotInfo { AbsoluteSlot = slot, IsCustom = isCustom };
                bool foundSaveInfo = false;
                bool inRoot = false;
                bool inSaveInfo = false;

                var settings = new XmlReaderSettings
                {
                    IgnoreComments = true,
                    IgnoreWhitespace = true,
                    ProhibitDtd = true
                };
                using (var ms = new MemoryStream(bytes, false))
                using (var reader = XmlReader.Create(ms, settings))
                {
                    bool hasNode = reader.Read();
                    while (hasNode)
                    {
                        if (reader.NodeType == XmlNodeType.Element)
                        {
                            if (reader.Depth == 0 && reader.Name == "root")
                            {
                                inRoot = true;
                            }
                            else if (inRoot && reader.Depth == 1 && reader.Name == "SaveInfo")
                            {
                                foundSaveInfo = true;
                                inSaveInfo = !reader.IsEmptyElement;
                                if (!inSaveInfo)
                                    break;
                            }
                            else if (inSaveInfo && reader.Depth == 2)
                            {
                                string name = reader.Name;
                                if (name == "familyName")
                                {
                                    info.FamilyName = reader.ReadElementContentAsString() ?? "Unknown";
                                    hasNode = !reader.EOF;
                                    continue;
                                }
                                if (name == "daysSurvived")
                                {
                                    string daysStr = reader.ReadElementContentAsString();
                                    int days;
                                    if (int.TryParse(daysStr, out days)) info.DaysSurvived = days;
                                    hasNode = !reader.EOF;
                                    continue;
                                }
                                if (name == "timestamp")
                                {
                                    info.SaveTime = reader.ReadElementContentAsString() ?? "Unknown";
                                    hasNode = !reader.EOF;
                                    continue;
                                }
                            }
                        }
                        else if (reader.NodeType == XmlNodeType.EndElement && inSaveInfo && reader.Depth == 1 && reader.Name == "SaveInfo")
                        {
                            break;
                        }
                        hasNode = reader.Read();
                    }
                }

                if (foundSaveInfo)
                {
                    if (string.IsNullOrEmpty(info.FamilyName)) info.FamilyName = "Unknown";
                    if (string.IsNullOrEmpty(info.SaveTime)) info.SaveTime = "Unknown";
                    info.AutoLoadIdentity = AutoLoadSaveIdentity.Compute(bytes);
                }
                return info;
            }
            catch
            {
                // Fallback for corrupt or weird XML
                return new SaveSlotInfo { AbsoluteSlot = slot, IsCustom = isCustom, FamilyName = "Corrupt/Unreadable" };
            }
        }

        private byte[] Decrypt(byte[] data)
        {
            byte[] decrypted = new byte[data.Length];
            int keyIndex = 0;
            for (int i = 0; i < data.Length; i++)
            {
                decrypted[i] = (byte)(data[i] ^ XorKey[XorOrder[keyIndex++]]);
                if (keyIndex >= XorOrder.Length) keyIndex = 0;
            }
            return decrypted;
        }
    }
}
