using System;
using System.IO;
using System.Text;

namespace HumankindAssetFramework
{
    // Settings I/O kept separate from Unity so failed writes and malformed files can be exercised on real files.
    internal static class YieldIconFile
    {
        // StreamReader's automatic BOM detection switches back to permissive decoders, even when given strict
        // UTF-8. Select the same supported BOM encodings explicitly so malformed text is never replaced with
        // U+FFFD and subsequently saved over the author's original path characters.
        internal static string Read(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            Encoding encoding = new UTF8Encoding(false, true);
            int skip = 0;
            if (bytes.Length >= 4 && bytes[0] == 0xff && bytes[1] == 0xfe && bytes[2] == 0 && bytes[3] == 0)
            { encoding = new UTF32Encoding(false, true, true); skip = 4; }
            else if (bytes.Length >= 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0xfe && bytes[3] == 0xff)
            { encoding = new UTF32Encoding(true, true, true); skip = 4; }
            else if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf) skip = 3;
            else if (bytes.Length >= 2 && bytes[0] == 0xff && bytes[1] == 0xfe)
            { encoding = new UnicodeEncoding(false, true, true); skip = 2; }
            else if (bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff)
            { encoding = new UnicodeEncoding(true, true, true); skip = 2; }
            return encoding.GetString(bytes, skip, bytes.Length - skip);
        }

        internal static bool Save(string path, string json, bool preserveOriginal, Action<string, string> write = null)
        {
            // Same directory means the complete file can replace the old one atomically. An interrupted write
            // touches only staging; the saved settings and any previous backup survive it.
            string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                (write ?? File.WriteAllText)(staging, json);
                bool exists = File.Exists(path);
                bool kept = preserveOriginal && exists;
                if (exists) File.Replace(staging, path, kept ? path + ".bak" : null);
                else File.Move(staging, path);
                return kept;
            }
            finally
            {
                try { if (File.Exists(staging)) File.Delete(staging); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
