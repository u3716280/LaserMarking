using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LaserMarking
{
    public partial class MainWindow : Window
    {
        private MarkJob job = new MarkJob();
        private readonly DriverClient driver = new DriverClient();
        private BslProjectFile bslReference;
        private string jobPath, configPath;
        private bool isBusy;

        public MainWindow()
        {
            InitializeComponent();
            RefreshShapes();
            PaintField();
        }

        private double Number(TextBox box)
        {
            double value;
            if (!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidDataException("Enter a valid number in " + box.Name + " (use a dot for decimals).");
            return value;
        }

        private void ReadJobFields()
        {
            job.FieldSize = Number(FieldBox);
            job.FrequencyKHz = Number(FrequencyBox);
            job.PowerPercent = Number(PowerBox);
            job.SpeedMmPerSec = Number(SpeedBox);
            job.Serial = long.Parse(SerialBox.Text, CultureInfo.InvariantCulture);
            job.SerialDigits = int.Parse(DigitsBox.Text, CultureInfo.InvariantCulture);
            job.SerialPrefix = PrefixBox.Text;
            job.Validate();
        }

        private void SetJobFields()
        {
            var ci = CultureInfo.InvariantCulture;
            FieldBox.Text = job.FieldSize.ToString(ci);
            FrequencyBox.Text = job.FrequencyKHz.ToString(ci);
            PowerBox.Text = job.PowerPercent.ToString(ci);
            SpeedBox.Text = job.SpeedMmPerSec.ToString(ci);
            SerialBox.Text = job.Serial.ToString(ci);
            DigitsBox.Text = job.SerialDigits.ToString(ci);
            PrefixBox.Text = job.SerialPrefix;
        }

        private void RefreshShapes()
        {
            var selected = ShapeList.SelectedItem as MarkShape;
            ShapeList.ItemsSource = null;
            ShapeList.ItemsSource = job.Shapes;
            if (selected != null && job.Shapes.Contains(selected)) ShapeList.SelectedItem = selected;
        }

        private void PaintField()
        {
            PreviewCanvas.Children.Clear();
            var background = new Rectangle { Width = 560, Height = 560,
                Stroke = Brushes.SteelBlue, StrokeThickness = 2 };
            PreviewCanvas.Children.Add(background);
            for (var n = 1; n < 10; n++)
            {
                var pos = n * 56;
                PreviewCanvas.Children.Add(new Line { X1 = pos, Y1 = 0, X2 = pos, Y2 = 560,
                    Stroke = Brushes.Gainsboro, StrokeThickness = .6 });
                PreviewCanvas.Children.Add(new Line { X1 = 0, Y1 = pos, X2 = 560, Y2 = pos,
                    Stroke = Brushes.Gainsboro, StrokeThickness = .6 });
            }
            try
            {
                var scale = 560 / job.FieldSize;
                foreach (var points in Planner.Generate(job))
                {
                    var line = new Polyline { Stroke = Brushes.DarkSlateBlue, StrokeThickness = 1.4 };
                    foreach (var p in points) line.Points.Add(new Point(p.X * scale, p.Y * scale));
                    PreviewCanvas.Children.Add(line);
                }
                StatusText.Text = "Preview ready · " + job.Shapes.Count + " objects";
            }
            catch (InvalidDataException ex) { StatusText.Text = "Preview: " + ex.Message; }
        }

        private void Add(MarkShapeType type)
        {
            job.Shapes.Add(new MarkShape { Type = type, X = 10, Y = 10,
                Width = 30, Height = type == MarkShapeType.Line ? 0 : 10,
                Text = ObjectTextBox.Text, TextHeight = 5 });
            RefreshShapes(); ShapeList.SelectedIndex = job.Shapes.Count - 1;
            PaintField();
        }
        private void AddText_Click(object sender, RoutedEventArgs e) { Add(MarkShapeType.Text); }
        private void AddRectangle_Click(object sender, RoutedEventArgs e) { Add(MarkShapeType.Rectangle); }
        private void AddEllipse_Click(object sender, RoutedEventArgs e) { Add(MarkShapeType.Ellipse); }
        private void AddLine_Click(object sender, RoutedEventArgs e) { Add(MarkShapeType.Line); }
        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            var shape = ShapeList.SelectedItem as MarkShape;
            if (shape != null) { job.Shapes.Remove(shape); RefreshShapes(); PaintField(); }
        }
        private void ShapeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var shape = ShapeList.SelectedItem as MarkShape;
            if (shape == null) return;
            var ci = CultureInfo.InvariantCulture;
            ObjectTextBox.Text = shape.Text;
            XBox.Text = shape.X.ToString(ci); YBox.Text = shape.Y.ToString(ci);
            WBox.Text = shape.Width.ToString(ci); HBox.Text = shape.Height.ToString(ci);
            TextHeightBox.Text = shape.TextHeight.ToString(ci);
        }
        private void ApplyShape_Click(object sender, RoutedEventArgs e)
        {
            var shape = ShapeList.SelectedItem as MarkShape;
            if (shape == null) return;
            try
            {
                var edited = new MarkShape { Type = shape.Type, X = Number(XBox), Y = Number(YBox),
                    Width = Number(WBox), Height = Number(HBox), TextHeight = Number(TextHeightBox),
                    Text = ObjectTextBox.Text };
                var index = job.Shapes.IndexOf(shape);
                job.Shapes[index] = edited;
                try { job.Validate(); Planner.Generate(job); }
                catch { job.Shapes[index] = shape; throw; }
                RefreshShapes(); ShapeList.SelectedItem = edited; PaintField();
            }
            catch (Exception ex) { Error(ex); }
        }
        private void Preview_Click(object sender, RoutedEventArgs e)
        { try { ReadJobFields(); PaintField(); } catch (Exception ex) { Error(ex); } }
        private void New_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Clear current job?", "New job", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            job = new MarkJob(); jobPath = null; SetJobFields(); RefreshShapes(); PaintField();
        }
        private void Open_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "LaserMarking job (*.lmjob)|*.lmjob" };
            if (dialog.ShowDialog() != true) return;
            try { job = MarkJob.Load(dialog.FileName); jobPath = dialog.FileName;
                SetJobFields(); RefreshShapes(); PaintField(); }
            catch (Exception ex) { Error(ex); }
        }
        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ReadJobFields();
                if (jobPath == null)
                {
                    var dialog = new SaveFileDialog { Filter = "LaserMarking job (*.lmjob)|*.lmjob" };
                    if (dialog.ShowDialog() != true) return;
                    jobPath = dialog.FileName;
                }
                job.Save(jobPath); StatusText.Text = "Saved " + System.IO.Path.GetFileName(jobPath);
            }
            catch (Exception ex) { Error(ex); }
        }
        private void Config_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "BSL calibration (markcfg0)|markcfg0|Configuration (*.cfg)|*.cfg|All files|*.*" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                var line = File.ReadLines(dialog.FileName).FirstOrDefault(s => s.StartsWith("FIELDSIZE=",StringComparison.OrdinalIgnoreCase));
                if (line == null) throw new InvalidDataException("Select Plug/markcfg0 with FIELDSIZE, not LmcPar.cfg.");
                var size = double.Parse(line.Substring(10),CultureInfo.InvariantCulture);
                if (size < 1 || size > 500) throw new InvalidDataException("Invalid FIELDSIZE.");
                configPath = dialog.FileName; job.FieldSize = size; FieldBox.Text = size.ToString(CultureInfo.InvariantCulture);
                ConfigText.Text = "Calibration: " + System.IO.Path.GetFileName(configPath) + " · " + size + " mm";
                PaintField();
            }
            catch (Exception ex) { Error(ex); }
        }
        private void OpenBsl_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "BSL 5.2.4 project (*.orzx)|*.orzx" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                bslReference = BslProjectFile.Load(dialog.FileName);
                StatusText.Text = "BSL reference: " + System.IO.Path.GetFileName(dialog.FileName) +
                    " · " + bslReference.ObjectCount + " objects (read-only)";
                MessageBox.Show("BSL .orzx version " + bslReference.FormatVersion +
                    ", reported objects: " + bslReference.ObjectCount +
                    "\nVisible labels: " + String.Join(", ", bslReference.VisibleStrings) +
                    "\n\nThis file is held separately from the editable LaserMarking job. " +
                    "No geometry or laser parameters are imported.",
                    "BSL file inspection", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { bslReference = null; Error(ex); }
        }
        private void CopyBsl_Click(object sender, RoutedEventArgs e)
        {
            if (bslReference == null) { Error(new InvalidOperationException("Open a BSL .orzx file first.")); return; }
            var dialog = new SaveFileDialog { Filter = "BSL 5.2.4 project (*.orzx)|*.orzx",
                FileName = System.IO.Path.GetFileNameWithoutExtension(bslReference.SourcePath) + "-copy.orzx" };
            if (dialog.ShowDialog() != true) return;
            try
            {
                bslReference.SaveUnmodifiedCopy(dialog.FileName);
                StatusText.Text = "Verified unmodified BSL copy: " + System.IO.Path.GetFileName(dialog.FileName);
            }
            catch (Exception ex) { Error(ex); }
        }
        private void ImportBslLine_Click(object sender, RoutedEventArgs e)
        {
            if (bslReference == null) { Error(new InvalidOperationException("Inspect a BSL line file first.")); return; }
            try
            {
                var line = BslLineInterop.ImportSingleLine(bslReference.SourcePath);
                if (MessageBox.Show("Replace the editable job with the one detected line? BSL pen settings are not imported.",
                    "Test BSL line import", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                job = new MarkJob(); job.Shapes.Add(line); jobPath = null;
                SetJobFields(); RefreshShapes(); PaintField();
                StatusText.Text = "Imported one BSL line; save as .lmjob to retain edits.";
            }
            catch (Exception ex) { Error(ex); }
        }
        private void ExportBslLine_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ReadJobFields(); Planner.Generate(job);
                var blank = new OpenFileDialog { Title = "Select your BSL blank project",
                    Filter = "BSL 5.2.4 project (*.orzx)|*.orzx" };
                if (blank.ShowDialog() != true) return;
                var line = new OpenFileDialog { Title = "Select your BSL one-line project",
                    Filter = "BSL 5.2.4 project (*.orzx)|*.orzx" };
                if (line.ShowDialog() != true) return;
                var output = new SaveFileDialog { Title = "Save experimental BSL one-line project",
                    Filter = "BSL 5.2.4 project (*.orzx)|*.orzx", FileName = "LaserMarking-line-test.orzx" };
                if (output.ShowDialog() != true) return;
                BslLineInterop.ExportSingleLine(blank.FileName, line.FileName, output.FileName, job);
                StatusText.Text = "BSL test file saved. Open it in BslAppSimple and check geometry and pen settings before marking.";
            }
            catch (Exception ex) { Error(ex); }
        }
        private async Task RunDriver(string operation, bool needsPlan)
        {
            if (isBusy) return;
            string temp = null;
            try
            {
                if (needsPlan)
                {
                    if (configPath == null) throw new InvalidOperationException("Select the machine's Plug/markcfg0 first.");
                    ReadJobFields();
                    var plan = Planner.CreatePlan(job);
                    if (operation == "mark") job.Save(jobPath);
                    temp = System.IO.Path.GetTempFileName();
                    File.WriteAllText(temp,plan,System.Text.Encoding.UTF8);
                }
                isBusy = true;
                StatusText.Text = operation + " running…";
                var response = await driver.RunAsync(operation, needsPlan ? configPath : null, temp);
                if (operation == "mark")
                {
                    if (MessageBox.Show("The queue drained. Have you inspected the actual mark and confirmed it is correct?\nAdvance serial number?",
                        "Confirm completed mark",MessageBoxButton.YesNo,MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        job.Serial++;
                        SerialBox.Text = job.Serial.ToString(CultureInfo.InvariantCulture);
                        job.Save(jobPath);
                        PaintField();
                    }
                }
                StatusText.Text = response.Trim().Replace(Environment.NewLine," · ");
            }
            catch (Exception ex) { Error(ex); }
            finally { isBusy = false; if (temp != null) File.Delete(temp); }
        }
        private async void Probe_Click(object sender, RoutedEventArgs e) { await RunDriver("probe",false); }
        private async void Status_Click(object sender, RoutedEventArgs e) { await RunDriver("status",false); }
        private async void Frame_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Red outline will move the galvos. Is the area clear?", "Red outline",
                MessageBoxButton.YesNo) == MessageBoxResult.Yes) await RunDriver("frame",true);
        }
        private async void Mark_Click(object sender, RoutedEventArgs e)
        {
            if (jobPath == null) { Error(new InvalidOperationException("Save the job before marking so the serial can be retained.")); return; }
            if (MessageBox.Show("Confirm physical E-stop, lens calibration, focus and laser parameters.\nMark the current job on the machine?",
                "Confirm MARK",MessageBoxButton.YesNo,MessageBoxImage.Warning) == MessageBoxResult.Yes)
                await RunDriver("mark",true);
        }
        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            driver.RequestStop(); StatusText.Text = "Stop requested; use physical E-stop if immediate stop is needed.";
        }
        private void Error(Exception ex) { StatusText.Text = ex.Message; MessageBox.Show(ex.Message,"LaserMarking",MessageBoxButton.OK,MessageBoxImage.Error); }
    }
}
