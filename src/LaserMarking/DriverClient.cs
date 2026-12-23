using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace LaserMarking
{
    public sealed class DriverClient
    {
        private Process active;
        public bool IsRunning { get { return active != null && !active.HasExited; } }
        public string DriverPath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"laserbridge.exe"); } }

        public async Task<string> RunAsync(string operation, string config = null, string plan = null)
        {
            if (!File.Exists(DriverPath)) throw new FileNotFoundException("laserbridge.exe was not built; see README.",DriverPath);
            if (IsRunning) throw new InvalidOperationException("A board operation is still running.");
            if (operation != "probe" && operation != "status" && operation != "frame" &&
                operation != "mark" && operation != "off") throw new ArgumentException("Unknown operation");
            var args = operation;
            if (config != null) args += " " + Quote(config);
            if (plan != null) args += " " + Quote(plan);
            var process = new Process { StartInfo = new ProcessStartInfo(DriverPath,args) {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, RedirectStandardInput = true,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory } };
            var output = new StringBuilder();
            process.OutputDataReceived += (s,e) => { if (e.Data != null) lock(output) output.AppendLine(e.Data); };
            process.ErrorDataReceived += (s,e) => { if (e.Data != null) lock(output) output.AppendLine(e.Data); };
            if (!process.Start()) throw new IOException("Could not launch laserbridge.");
            active = process;
            try
            {
                process.BeginOutputReadLine(); process.BeginErrorReadLine();
                await Task.Run(() => process.WaitForExit());
                string result;
                lock(output) result = output.ToString();
                if (process.ExitCode != 0) throw new IOException(result.Length == 0 ? "Driver failed." : result);
                return result;
            }
            finally { active = null; process.Dispose(); }
        }

        public void RequestStop()
        {
            var p = active;
            if (p != null && !p.HasExited)
                try { p.StandardInput.WriteLine("STOP"); p.StandardInput.Flush(); }
                catch (IOException) { /* Process may already be closing. */ }
        }

        private static string Quote(string text)
        {
            if (text.Contains("\"")) throw new ArgumentException("Path cannot contain a quote.");
            return "\"" + text + "\"";
        }
    }
}
