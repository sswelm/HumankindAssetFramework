using System;
using System.Collections.Generic;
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

        /// <summary>What a read of the settings file left: the settings, the status line, whether the first Save must keep
        /// the file as it was (something was left out, or it could not be read at all), and the problems or the error.</summary>
        internal sealed class Loaded
        {
            public YieldIconRules.Settings Settings = new YieldIconRules.Settings();
            public bool Exists, KeepOriginal;
            public string Status;
            public Exception Error;
            public readonly List<string> Problems = new List<string>();
        }

        // YieldIconStyle.ReadFile's file half, here so the suite runs what the game runs: no file is the game's own look; a
        // file is read strictly (Read) and parsed; one that cannot be read gives the defaults and KeepOriginal, so the first
        // Save keeps it as .bak rather than replacing the author's text (review 7, 2026-12-10: the call site went back to
        // File.ReadAllText in a plant and no test saw it)
        internal static Loaded Load(string path) => Load(() => path);

        // `path` is asked inside the catch: the game's config folder failing to make a path is an unread file too (review)
        internal static Loaded Load(Func<string> pathOf)
        {
            var r = new Loaded();
            try
            {
                string path = pathOf();
                if (!File.Exists(path)) { r.Status = "no " + YieldIconRules.FileName + " yet: the game's own look"; return r; }
                r.Exists = true;
                r.Settings = YieldIconRules.Parse(Read(path), r.Problems);
                r.KeepOriginal = r.Problems.Count > 0;
                r.Status = r.Problems.Count == 0 ? "read " + YieldIconRules.FileName : YieldIconRules.FileName + ": " + string.Join("; ", r.Problems);
            }
            catch (Exception ex)
            {
                r.Settings = new YieldIconRules.Settings();
                r.KeepOriginal = true;   // unread, not absent: Save must not be the end of it
                r.Error = ex;
                r.Status = YieldIconRules.FileName + " could not be read: " + ex.Message;
            }
            return r;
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
