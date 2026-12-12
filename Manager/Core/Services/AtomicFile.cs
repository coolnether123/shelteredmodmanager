using System;
using System.IO;
using System.Text;

namespace Manager.Core.Services
{
    internal static class AtomicFile
    {
        internal static void WriteAllText(string path, string text)
        {
            WriteAllText(path, text, true);
        }

        internal static void WriteAllText(string path, string text, bool allowReplace)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, text, new UTF8Encoding(false));
                if (allowReplace && File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
