using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Smm.Shared
{
    internal sealed class LegacyModCompatibility
    {
        internal const string RunningMessage = "Built for SMM 1.2.2 \u2014 running in compatibility mode";
        private const string CacheVersion = "2";
        private readonly string _apiPath;
        private readonly Guid? _loadedModule;
        private readonly object _sync = new object();
        private byte[] _apiImage;
        private string _apiHash;

        public LegacyModCompatibility(string apiPath, Guid? loadedModule = null)
        {
            _apiPath = apiPath;
            _loadedModule = loadedModule;
        }

        // The same bytes and policy produce the same answer for Manager and the
        // game. Include the current API hash so updates invalidate old receipts.
        public bool TryCheck(byte[] image, AssemblyName reference, out int count, out string failure)
        {
            count = 0;
            failure = reference.FullName;
            if (!string.Equals(reference.Name, "ModAPI", StringComparison.OrdinalIgnoreCase) ||
                reference.Version.Major != 1 || HasPublicKey(reference))
                return false;

            try
            {
                lock (_sync)
                {
                    if (_apiImage == null || !_loadedModule.HasValue)
                    {
                        byte[] apiImage = File.ReadAllBytes(_apiPath);
                        if (!ModAssemblyMetadata.IsCompatibilityTarget(apiImage, _loadedModule))
                        {
                            failure = "Could not identify the current ModAPI assembly.";
                            return false;
                        }
                        _apiHash = Hash(apiImage);
                        _apiImage = apiImage;
                    }
                    string key = Hash(Encoding.ASCII.GetBytes(_apiHash + Hash(image)));
                    if (!TryReadReceipt(key, out count, out failure))
                    {
                        failure = ModAssemblyMetadata.CheckCompatibility(image, _apiImage, out count);
                        WriteReceipt(key, count, failure);
                    }
                    return failure == null;
                }
            }
            catch (Exception ex)
            {
                failure = "Could not check legacy metadata: " + ex.Message;
                return false;
            }
        }

        private static bool HasPublicKey(AssemblyName reference)
        {
            byte[] token = reference.GetPublicKeyToken();
            return token != null && token.Length != 0;
        }

        private static string Hash(byte[] image)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(image)).Replace("-", "");
        }

        private static string ReceiptPath(string key)
        {
            return Path.Combine(Path.Combine(Path.GetTempPath(), "SmmLegacyCompatibility"), CacheVersion + "-" + key);
        }

        private static bool TryReadReceipt(string key, out int count, out string failure)
        {
            count = 0;
            failure = null;
            try
            {
                using (var reader = File.OpenText(ReceiptPath(key)))
                {
                    if (!int.TryParse(reader.ReadLine(), NumberStyles.None, CultureInfo.InvariantCulture, out count))
                        return false;
                    string result = reader.ReadLine();
                    if (result == "pass")
                        return reader.ReadLine() == null;
                    if (result != "block")
                        return false;
                    failure = reader.ReadToEnd();
                    return failure.Length > 0;
                }
            }
            // Unity's Mono and desktop .NET can throw different exceptions for
            // an unavailable temp path. A cache error always means a miss.
            catch (Exception) { return false; }
        }

        private static void WriteReceipt(string key, int count, string failure)
        {
            string temporary = null;
            try
            {
                string path = ReceiptPath(key);
                string directory = Path.GetDirectoryName(path);
                Directory.CreateDirectory(directory);
                temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(temporary, count.ToString(CultureInfo.InvariantCulture) + "\n" +
                    (failure == null ? "pass\n" : "block\n" + failure), Encoding.UTF8);
                File.Move(temporary, path);
                temporary = null;
            }
            catch (Exception) { }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (Exception) { }
                }
            }
        }
    }

    internal sealed partial class ModAssemblyMetadata
    {
        internal static bool IsCompatibilityTarget(byte[] image, Guid? loadedModule)
        {
            using (var reader = new BinaryReader(new MemoryStream(image)))
            {
                var metadata = new ModAssemblyMetadata(reader);
                if (!metadata.ReadImage(new List<AssemblyName>()))
                    return false;
                metadata.OpenRow(32, 1);
                reader.ReadUInt32(); // Hash algorithm
                if (reader.ReadUInt16() != 2)
                    return false;
                reader.BaseStream.Position += 6;
                uint flags = reader.ReadUInt32();
                uint key = metadata.ReadIndex(metadata._blob);
                if ((flags & 1) != 0 || key != 0 || metadata.StringAt(metadata.ReadIndex(metadata._strings)) != ModApi)
                    return false;
                if (!loadedModule.HasValue)
                    return true;
                metadata.OpenRow(0, 1);
                reader.BaseStream.Position += 2 + metadata._strings;
                uint mvid = metadata.ReadIndex(metadata._guid);
                if (mvid == 0 || metadata._guidStart == 0)
                    return false;
                metadata.Seek(metadata._guidStart + (mvid - 1) * 16L, 16, metadata._guidEnd);
                return new Guid(reader.ReadBytes(16)) == loadedModule.Value;
            }
        }

        internal static string CheckCompatibility(byte[] image, byte[] apiImage, out int count)
        {
            using (var modReader = new BinaryReader(new MemoryStream(image)))
            using (var apiReader = new BinaryReader(new MemoryStream(apiImage)))
            {
                var mod = new ModAssemblyMetadata(modReader);
                var api = new ModAssemblyMetadata(apiReader);
                var modReferences = new List<AssemblyName>();
                var apiReferences = new List<AssemblyName>();
                if (!mod.ReadImage(modReferences) || !api.ReadImage(apiReferences))
                    throw InvalidImage();
                mod.IndexDefinitions(modReferences);
                api.IndexDefinitions(apiReferences);
                return mod.CheckAgainst(api, out count);
            }
        }
    }
}
