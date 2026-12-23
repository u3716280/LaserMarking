using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace LaserMarking
{
    public static class Planner
    {
        public static List<List<Point>> Generate(MarkJob job)
        {
            job.Validate();
            var paths = new List<List<Point>>();
            foreach (var shape in job.Shapes)
            {
                if (shape.Type == MarkShapeType.Text)
                {
                    var value = job.Resolve(shape.Text);
                    if (String.IsNullOrWhiteSpace(value)) continue;
                    var text = new FormattedText(value, CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight, new Typeface("Segoe UI"), 100, Brushes.Black);
                    var geometry = text.BuildGeometry(new Point(0, 0));
                    var bounds = geometry.Bounds;
                    if (bounds.Height <= 0) throw new InvalidDataException("Text has no outline.");
                    var scale = shape.TextHeight / bounds.Height;
                    var flattened = geometry.GetFlattenedPathGeometry(0.3, ToleranceType.Absolute);
                    foreach (var figure in flattened.Figures)
                    {
                        var path = new List<Point>();
                        path.Add(TextPoint(figure.StartPoint, bounds, shape, scale));
                        foreach (var segment in figure.Segments.OfType<PolyLineSegment>())
                            foreach (var p in segment.Points) path.Add(TextPoint(p, bounds, shape, scale));
                        if (figure.IsClosed && path.Count > 1) path.Add(path[0]);
                        if (path.Count >= 2) paths.Add(path);
                    }
                }
                else if (shape.Type == MarkShapeType.Line)
                    paths.Add(new List<Point> { new Point(shape.X, shape.Y), new Point(shape.X + shape.Width, shape.Y + shape.Height) });
                else if (shape.Type == MarkShapeType.Rectangle)
                    paths.Add(new List<Point> {
                        new Point(shape.X,shape.Y), new Point(shape.X+shape.Width,shape.Y),
                        new Point(shape.X+shape.Width,shape.Y+shape.Height),
                        new Point(shape.X,shape.Y+shape.Height),new Point(shape.X,shape.Y)});
                else if (shape.Type == MarkShapeType.Ellipse)
                {
                    var path = new List<Point>();
                    for (int i = 0; i <= 96; i++)
                    {
                        var angle = i * 2 * Math.PI / 96;
                        path.Add(new Point(shape.X + shape.Width / 2 * (1 + Math.Cos(angle)),
                            shape.Y + shape.Height / 2 * (1 + Math.Sin(angle))));
                    }
                    paths.Add(path);
                }
            }
            if (paths.Count == 0 || paths.Sum(p => p.Count) > 50000)
                throw new InvalidDataException("Job is empty or has too many vector points.");
            foreach (var point in paths.SelectMany(p => p))
                if (double.IsNaN(point.X) || double.IsNaN(point.Y) || point.X < 0 ||
                    point.Y < 0 || point.X > job.FieldSize || point.Y > job.FieldSize)
                    throw new InvalidDataException("Object extends beyond calibrated field.");
            return paths;
        }

        private static Point TextPoint(Point p, Rect bounds, MarkShape shape, double scale)
        {
            return new Point(shape.X + (p.X-bounds.Left)*scale, shape.Y + (p.Y-bounds.Top)*scale);
        }

        public static string CreatePlan(MarkJob job)
        {
            var paths = Generate(job);
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("LASERMARK 1");
            sb.AppendLine("FIELD " + job.FieldSize.ToString("R",ci));
            sb.AppendLine("FIBER " + job.FrequencyKHz.ToString("R",ci) + " " +
                job.PowerPercent.ToString("R",ci) + " " + job.SpeedMmPerSec.ToString("R",ci));
            foreach (var path in paths)
                sb.AppendLine("PATH " + String.Join(" ",path.Select(p =>
                    p.X.ToString("R",ci) + "," + p.Y.ToString("R",ci))));
            return sb.ToString();
        }
    }
}
