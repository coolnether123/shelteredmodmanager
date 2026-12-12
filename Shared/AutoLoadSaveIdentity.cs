using System;
using System.Security.Cryptography;

namespace Smm.Saves
{
    internal static class AutoLoadSaveIdentity
    {
        // Slot organization renames the containing directory and preserves the save bytes.
        internal static string Compute(byte[] bytes)
        {
            using (var hash = SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(bytes));
        }

        internal static string FromLineage(string lineage)
        {
            if (lineage == null || lineage.Length != 32)
                return null;

            foreach (char digit in lineage)
                if (!Uri.IsHexDigit(digit))
                    return null;

            return "lineage:" + lineage.ToLowerInvariant();
        }
    }
}
