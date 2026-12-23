using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace LaserMarking
{
    // The BSL .orzx grammar is proprietary. Until shapes and writer behavior
    // are verified against BslAppSimple, keep the native document opaque.
    public sealed class BslProjectFile
    {
        private readonly byte[] bytes;
        public string SourcePath { get; private set; }
        public int FormatVersion { get; private set; }
        public int ObjectCount { get; private set; }
        public IReadOnlyList<string> VisibleStrings { get; private set; }

        private BslProjectFile(string path, byte[] data, int version, int count)
        {
            SourcePath = path;
            bytes = data;
            FormatVersion = version;
            ObjectCount = count;
            VisibleStrings = ExtractStrings(data).AsReadOnly();
        }

        public static BslProjectFile Load(string path)
        {
            var info = new FileInfo(path);
            if (info.Length < 16 || info.Length > 64 * 1024 * 1024)
                throw new InvalidDataException("BSL file size is invalid or exceeds 64 MB.");
            var data = File.ReadAllBytes(path);
            var version = BitConverter.ToInt32(data, 0);
            var count = BitConverter.ToInt32(data, 4);
            // These are the only structural values observed in the supplied
            // BslAppSimple 5.2.4 autosave files; other versions need samples.
            if (version != 60 || count < 0 || count > 100000)
                throw new InvalidDataException("This BSL .orzx variant has not been verified.");
            return new BslProjectFile(Path.GetFullPath(path), data, version, count);
        }

        public void SaveUnmodifiedCopy(string destination)
        {
            var target = Path.GetFullPath(destination);
            if (String.Equals(target, SourcePath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Choose a new filename. The original BSL file is never overwritten.");
            if (File.Exists(target))
                throw new IOException("The destination already exists. Choose a new filename.");
            var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                using (var sha = SHA256.Create())
                {
                    var expected = sha.ComputeHash(bytes);
                    using (var input = File.OpenRead(temp))
                        if (!sha.ComputeHash(input).SequenceEqual(expected))
                            throw new IOException("BSL copy verification failed.");
                }
                File.Move(temp, target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static List<string> ExtractStrings(byte[] data)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            // Read-only diagnostics; these strings are not interpreted as
            // editable shape data and are never sent to the controller.
            for (int i = 0; i + 5 < data.Length; i++)
            {
                var start = i;
                while (i + 1 < data.Length && data[i] >= 32 && data[i] <= 126 && data[i + 1] == 0)
                    i += 2;
                if (i - start >= 6 && i - start <= 1024)
                {
                    var value = Encoding.Unicode.GetString(data, start, i - start);
                    if (value != "Default") found.Add(value);
                }
                if (i == start) continue;
                i--;
            }
            return found.Take(50).ToList();
        }
    }
}
