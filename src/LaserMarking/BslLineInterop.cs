using System;
using System.IO;
using System.Linq;

namespace LaserMarking
{
    // Limited, sample-derived interchange for one two-point BSL polyline.
    // It does not understand other object records or pen/laser parameters.
    public static class BslLineInterop
    {
        private static readonly byte[] VertexTag = { 0x2c, 0xdd, 0x8a, 0xd6, 0x70 };
        private const int TailBytes = 266;
        private const double SampleFieldMm = 100.0;

        public static MarkShape ImportSingleLine(string path)
        {
            var data = ReadTemplate(path, 2);
            var pointOffset = LocateVertices(data);
            var x1 = ReadFloat(data, pointOffset);
            var y1 = ReadFloat(data, pointOffset + 4);
            var x2 = ReadFloat(data, pointOffset + 8);
            var y2 = ReadFloat(data, pointOffset + 12);
            if (new[] { x1, y1, x2, y2 }.Any(v => Math.Abs(v) > SampleFieldMm / 2))
                throw new InvalidDataException("BSL line exceeds the 100 mm sample field.");
            return new MarkShape { Type = MarkShapeType.Line,
                X = x1 + SampleFieldMm / 2, Y = SampleFieldMm / 2 - y1,
                Width = x2 - x1, Height = y1 - y2 };
        }

        public static void ExportSingleLine(string blankPath, string lineTemplatePath,
            string destination, MarkJob job)
        {
            job.Validate();
            if (job.FieldSize != SampleFieldMm || job.Shapes.Count != 1 ||
                job.Shapes[0].Type != MarkShapeType.Line)
                throw new InvalidOperationException("BSL test export supports exactly one line in a 100 mm field.");
            var blank = ReadTemplate(blankPath, 1);
            var line = ReadTemplate(lineTemplatePath, 2);
            var pointOffset = LocateVertices(line);
            if (line.Length != blank.Length + TailBytes || pointOffset < blank.Length)
                throw new InvalidDataException("The BSL line record differs from the verified single-line sample.");
            // Only the document count and its UUID may differ. This prevents
            // mixing templates made for different machine/pen configurations.
            for (int i = 0; i < blank.Length; i++)
                if (i != 4 && (i < 26667 || i >= 26683) && blank[i] != line[i])
                    throw new InvalidDataException("Blank and line templates have different BSL settings.");

            var shape = job.Shapes[0];
            var output = new byte[line.Length];
            Buffer.BlockCopy(blank, 0, output, 0, blank.Length);
            Buffer.BlockCopy(line, blank.Length, output, blank.Length, TailBytes);
            Buffer.BlockCopy(BitConverter.GetBytes(2), 0, output, 4, 4);
            WriteFloat(output, pointOffset, shape.X - SampleFieldMm / 2);
            WriteFloat(output, pointOffset + 4, SampleFieldMm / 2 - shape.Y);
            WriteFloat(output, pointOffset + 8, shape.X + shape.Width - SampleFieldMm / 2);
            WriteFloat(output, pointOffset + 12, SampleFieldMm / 2 - shape.Y - shape.Height);

            // Reparse the output before allowing it to reach the filesystem.
            if (LocateVertices(output) != pointOffset)
                throw new InvalidDataException("Generated BSL line failed validation.");
            var target = Path.GetFullPath(destination);
            if (String.Equals(target, Path.GetFullPath(blankPath), StringComparison.OrdinalIgnoreCase) ||
                String.Equals(target, Path.GetFullPath(lineTemplatePath), StringComparison.OrdinalIgnoreCase) ||
                File.Exists(target))
                throw new IOException("Choose a new output filename; templates and existing files are never overwritten.");
            var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, output);
                if (!File.ReadAllBytes(temp).SequenceEqual(output))
                    throw new IOException("BSL output verification failed.");
                File.Move(temp, target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static byte[] ReadTemplate(string path, int count)
        {
            var data = File.ReadAllBytes(path);
            if (data.Length < 133603 || data.Length > 64 * 1024 * 1024 ||
                BitConverter.ToInt32(data, 0) != 60 || BitConverter.ToInt32(data, 4) != count ||
                BitConverter.ToInt32(data, 21) != 100)
                throw new InvalidDataException("Expected a 100 mm BslAppSimple 5.2.4 blank or single-line .orzx.");
            return data;
        }

        private static int LocateVertices(byte[] data)
        {
            if (BitConverter.ToInt32(data, 4) != 2 || data.Length < 133603 + TailBytes ||
                data[data.Length - 1] != 0x7d)
                throw new InvalidDataException("Not the verified single-line BSL record.");
            int tag = data.Length - 34;
            for (int i = 0; i < VertexTag.Length; i++)
                if (data[tag + i] != VertexTag[i])
                    throw new InvalidDataException("BSL vertex tag not found at the expected position.");
            if (BitConverter.ToInt32(data, tag + 5) != 14 ||
                BitConverter.ToInt32(data, tag + 9) != 1 ||
                BitConverter.ToInt32(data, tag + 13) != 2)
                throw new InvalidDataException("Only a two-point BSL polyline is supported.");
            return tag + 17;
        }

        private static double ReadFloat(byte[] data, int offset)
        {
            var value = BitConverter.ToSingle(data, offset);
            if (Single.IsNaN(value) || Single.IsInfinity(value))
                throw new InvalidDataException("Invalid BSL coordinate.");
            return value;
        }

        private static void WriteFloat(byte[] data, int offset, double value)
        {
            if (Double.IsNaN(value) || Double.IsInfinity(value) || Math.Abs(value) > SampleFieldMm / 2)
                throw new InvalidDataException("Line coordinate is outside the BSL 100 mm field.");
            Buffer.BlockCopy(BitConverter.GetBytes((float)value), 0, data, offset, 4);
        }
    }
}
