using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace LaserMarking
{
    public enum MarkShapeType { Text, Rectangle, Ellipse, Line }

    public sealed class MarkShape
    {
        public MarkShapeType Type { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double TextHeight { get; set; } = 5;
        public string Text { get; set; } = "TEXT";
        public override string ToString() { return Type + ": " + (Type == MarkShapeType.Text ? Text : $"{X:0.##},{Y:0.##}"); }
    }

    [XmlRoot("LaserMarkingJob")]
    public sealed class MarkJob
    {
        public int Version { get; set; } = 1;
        public double FieldSize { get; set; } = 100;
        public double FrequencyKHz { get; set; } = 30;
        public double PowerPercent { get; set; } = 10;
        public double SpeedMmPerSec { get; set; } = 300;
        public long Serial { get; set; } = 1;
        public int SerialDigits { get; set; } = 4;
        public string SerialPrefix { get; set; } = "";
        [XmlArrayItem("Shape")]
        public List<MarkShape> Shapes { get; set; } = new List<MarkShape>();

        public string Resolve(string text)
        {
            return (text ?? "").Replace("{serial}", SerialPrefix + Serial.ToString("D" + SerialDigits));
        }

        public void Validate()
        {
            if (!Finite(FieldSize) || FieldSize < 1 || FieldSize > 500 ||
                !Finite(FrequencyKHz) || FrequencyKHz < 1 || FrequencyKHz > 40 ||
                !Finite(PowerPercent) || PowerPercent < 0 || PowerPercent > 100 ||
                !Finite(SpeedMmPerSec) || SpeedMmPerSec < 1 || SpeedMmPerSec > 10000 ||
                Serial < 0 || Serial > 999999999 || SerialDigits < 1 || SerialDigits > 12 ||
                Shapes == null || Shapes.Count > 1000)
                throw new InvalidDataException("Invalid field, laser settings, serial or object count.");
            foreach (var shape in Shapes)
            {
                if (shape == null || !Enum.IsDefined(typeof(MarkShapeType), shape.Type) ||
                    !Finite(shape.X) || !Finite(shape.Y) || !Finite(shape.Width) ||
                    !Finite(shape.Height) || !Finite(shape.TextHeight) ||
                    shape.TextHeight <= 0 || shape.TextHeight > 100 ||
                    (shape.Text ?? "").Length > 1000)
                    throw new InvalidDataException("Invalid shape.");
            }
        }

        private static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
        public void Save(string path)
        {
            Validate();
            using (var stream = File.Create(path)) new XmlSerializer(typeof(MarkJob)).Serialize(stream, this);
        }
        public static MarkJob Load(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                if (stream.Length > 2 * 1024 * 1024) throw new InvalidDataException("Job is too large.");
                var job = (MarkJob)new XmlSerializer(typeof(MarkJob)).Deserialize(stream);
                if (job.Version != 1) throw new InvalidDataException("Unsupported job version.");
                job.Validate();
                return job;
            }
        }
    }
}
