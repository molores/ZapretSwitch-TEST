using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretSwitch
{
    public sealed class EngineException : Exception
    {
        public readonly bool MissingFile;
        public EngineException(string message, bool missingFile = false) : base(message) { MissingFile = missingFile; }
    }

    /// <summary>Starts and stops the bypass engine (winws2) and the Telegram helper.</summary>
    public sealed class Engine : IDisposable
    {
        readonly string _bin, _telegram, _server;
        public string Bin { get { return _bin; } }
        public string Xray { get { return _server; } }
        readonly ChildJob _job = new ChildJob();
        Process _bypass, _tg, _tunnel;
        bool _driverWasBusy;
        int[] _vpn = new int[0]; // adapters the running bypass leaves alone

        public Engine(string engineDir)
        {
            _bin = Path.Combine(engineDir, "bin");
            _telegram = Path.Combine(engineDir, "telegram", "tgproxy.exe");
            _server = Path.Combine(engineDir, "server", "xray.exe");
        }

        /// <summary>Name of the method that the bypass was last started with.</summary>
        public string Method { get; private set; }
        public bool BypassRunning { get { return Alive(_bypass); } }
        /// <summary>Another VPN was connected or disconnected since the bypass started.</summary>
        public bool VpnChanged { get { return !Vpn.Adapters().SequenceEqual(_vpn); } }
        public bool ServerRunning { get { return Alive(_tunnel); } }
        /// <summary>Xray ended by itself.</summary>
        public event Action ServerDied = delegate { };
        public bool TelegramRunning { get { return Alive(_tg); } }
        static bool Alive(Process p) { try { return p != null && !p.HasExited; } catch (InvalidOperationException) { return false; } }

        /// <summary>STATUS_DLL_INIT_FAILED: Windows could not load the program. Happens now and then while an antivirus scan runs.</summary>
        public const int NotLoaded = unchecked((int)0xC0000142);

        public void StartBypass(Strategy strategy, CancellationToken ct)
        {
            KillBypass();
            Method = strategy.Name;
            foreach (string f in new[] { "winws2.exe", "WinDivert.dll", "WinDivert64.sys", "cygwin1.dll" })
                if (!File.Exists(Path.Combine(_bin, f))) throw new EngineException(f, true);

            if (!OtherBypassRunning() && _bypass == null) _driverWasBusy = Tools.ServiceRunning("WinDivert");
            _vpn = Vpn.Adapters();
            if (_vpn.Length > 0) Log.Write("VPN adapters left alone: " + string.Join(", ", _vpn));
            for (bool retry = true; ; retry = false)
            {
                var output = new StringBuilder();
                _bypass = Launch(Path.Combine(_bin, "winws2.exe"), Vpn.Filter(_vpn) + strategy.Arguments, _bin, output);

                // The engine prints nothing reliable when ready; if it survives this long, the driver is loaded.
                if (!_bypass.WaitForExit(1200)) break;
                string text; lock (output) text = output.ToString().Trim();
                int code = _bypass.ExitCode;
                _bypass = null;
                Log.Write("Engine exited, code " + code + ": " + text);
                if (code == NotLoaded && retry) continue;
                throw new EngineException(text.Length > 0 ? text.Split('\n').Last() : "code " + code);
            }
            ct.ThrowIfCancellationRequested();
        }

        /// <summary>Ends the bypass but leaves its driver loaded, for a moment without it. StopBypass cleans up.</summary>
        public void PauseBypass() { KillBypass(); }

        void KillBypass()
        {
            if (Alive(_bypass)) { try { _bypass.Kill(); _bypass.WaitForExit(3000); } catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException) { } }
        }

        public void StopBypass()
        {
            bool had = _bypass != null;
            KillBypass();
            _bypass = null;
            // Unload the driver so anti-cheat software does not see it, unless another program is using it.
            if (had && !_driverWasBusy && !OtherBypassRunning())
            {
                Tools.Run("sc.exe", "stop WinDivert");
                Tools.Run("sc.exe", "delete WinDivert");
            }
        }

        static bool OtherBypassRunning()
        {
            return new[] { "winws", "winws2", "goodbyedpi" }.Any(n => Process.GetProcessesByName(n).Length > 0);
        }

        public void StartTelegram(Config cfg)
        {
            if (TelegramRunning) return;
            if (!File.Exists(_telegram)) throw new EngineException("tgproxy.exe", true);
            if (!PortFree(cfg.TelegramPort))
            {
                int port = Enumerable.Range(1444, 200).First(PortFree);
                Log.Write("Telegram port " + cfg.TelegramPort + " is busy, using " + port);
                cfg.TelegramPort = port;
                cfg.TelegramLinked = false;
            }
            string args = "--host 127.0.0.1 --port " + cfg.TelegramPort + " --secret " + cfg.TelegramSecret;
            if (cfg.TelegramMediaFix) args += " --dc-ip 4:149.154.167.220";
            _tg = Launch(_telegram, args, Path.GetDirectoryName(_telegram), null);
        }

        public void StopTelegram()
        {
            if (TelegramRunning) { try { _tg.Kill(); _tg.WaitForExit(3000); } catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException) { } }
            _tg = null;
        }

        /// <summary>Starts Xray: all traffic through the user's own server, or Telegram through WARP. The configuration goes in through stdin, so the key is not written to another file.</summary>
        public void StartServer(string config, CancellationToken ct)
        {
            StopServer();
            string dir = Path.GetDirectoryName(_server);
            foreach (string f in new[] { "xray.exe", "wintun.dll", "geoip.dat", "geosite.dat" })
                if (!File.Exists(Path.Combine(dir, f))) throw new EngineException(f, true);
            var output = new StringBuilder();
            // Windows may put a UTF-8 mark in front of the text sent to a program. The JSON reader refuses it, the YAML reader takes it, and JSON is valid YAML.
            Process p = Launch(_server, "run -format yaml -c stdin:", dir, output, config);
            if (p.WaitForExit(1500))
            {
                string text; lock (output) text = output.ToString().Trim();
                Log.Write("Xray exited, code " + p.ExitCode + ": " + text);
                throw new EngineException(text.Length > 0 ? text.Split('\n').Last() : "code " + p.ExitCode);
            }
            _tunnel = p;
            p.Exited += (s, e) =>
            {
                if (_tunnel != p) return;
                _tunnel = null;
                string text; lock (output) text = output.ToString().Trim();
                Log.Write("Xray ended: " + text.Split('\n').LastOrDefault());
                ServerDied();
            };
            p.EnableRaisingEvents = true;
            ct.ThrowIfCancellationRequested();
        }

        /// <summary>
        /// Starts one short-lived Xray for each WARP configuration, all at once, and tells which of them reached WARP: null = it did, otherwise the reason or "no answer".
        /// Configuration i must offer a local port at firstPort + 10 * i. The first visitor there makes Xray connect.
        /// </summary>
        public async Task<string[]> Connect(IList<string> configs, int firstPort, int seconds, CancellationToken ct)
        {
            string[] result = Enumerable.Repeat("no answer", configs.Count).ToArray();
            var started = new List<Process>();
            var visitors = new List<TcpClient>();
            try
            {
                for (int i = 0; i < configs.Count; i++)
                {
                    int n = i;
                    started.Add(Launch(_server, "run -format yaml -c stdin:", Path.GetDirectoryName(_server), null, configs[i], line =>
                    {
                        if (result[n] == null) return;
                        if (line.Contains("Received handshake response") || line.Contains("tunnel established")) result[n] = null;
                        else if (line.Contains("failed to establish")) result[n] = Reason(line);
                    }));
                }
                for (int i = 0; i < configs.Count; i++)
                {
                    TcpClient c = null;
                    for (int t = 0; t < 30 && c == null && Alive(started[i]); t++)
                    {
                        c = new TcpClient();
                        try { await c.ConnectAsync(IPAddress.Loopback, firstPort + 10 * i).ConfigureAwait(false); visitors.Add(c); }
                        catch (SocketException) { c.Close(); c = null; await Task.Delay(100, ct).ConfigureAwait(false); }
                    }
                }
                // Ways that are open answer at about the same time, so the wait is short after the first answer.
                DateTime end = DateTime.UtcNow.AddSeconds(seconds);
                for (bool any = false; DateTime.UtcNow < end && result.Contains("no answer"); await Task.Delay(50, ct).ConfigureAwait(false))
                    if (!any && result.Contains(null)) { any = true; if (end > DateTime.UtcNow.AddSeconds(1.5)) end = DateTime.UtcNow.AddSeconds(1.5); }
                return result.ToArray();
            }
            finally
            {
                visitors.ForEach(v => v.Close());
                foreach (Process p in started) if (Alive(p)) { try { p.Kill(); } catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException) { } }
            }
        }

        // "... > common/retry: [remote error: tls: handshake failure] > common/retry: all retry attempts failed" -> "remote error: tls: handshake failure"
        static string Reason(string line)
        {
            Match m = Regex.Match(line, @"\[([^\[\]>]+)\] > common/retry");
            string r = m.Success ? m.Groups[1].Value : line.Split('>').Last().Trim();
            r = Regex.Replace(r, @"^(dial|read|write) (tcp|udp) [^ ]*( ?->[^ ]*)?:? ", "");
            return r.Length > 80 ? r.Substring(0, 80) : r;
        }

        public void StopServer()
        {
            Process p = _tunnel;
            _tunnel = null; // first, so that Exited is not taken for a failure
            if (Alive(p)) { try { p.Kill(); p.WaitForExit(3000); } catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException) { } }
        }

        static bool PortFree(int port)
        {
            var l = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
            try { l.Start(); l.Stop(); return true; } catch (SocketException) { return false; }
        }

        public static bool PortOpen(int port)
        {
            using (var c = new TcpClient())
            {
                try { return c.ConnectAsync(IPAddress.Loopback, port).Wait(1000) && c.Connected; }
                catch (AggregateException) { return false; }
            }
        }

        Process Launch(string exe, string args, string dir, StringBuilder output, string input = null, Action<string> line = null)
        {
            var p = new Process
            {
                StartInfo = new ProcessStartInfo(exe, args)
                {
                    WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input != null
                }
            };
            DataReceivedEventHandler keep = (s, e) =>
            {
                if (e.Data == null) return;
                if (line != null) line(e.Data);
                if (output == null) return;
                lock (output) if (output.Length < 8192) output.AppendLine(e.Data);
            };
            p.OutputDataReceived += keep;
            p.ErrorDataReceived += keep;
            try { p.Start(); }
            catch (Win32Exception ex) { throw new EngineException(Path.GetFileName(exe) + ": " + ex.Message, !File.Exists(exe)); }
            _job.Add(p);
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (input != null)
            {
                byte[] b = Encoding.UTF8.GetBytes(input);
                try { p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.Close(); }
                catch (IOException) { } // it has already exited; the caller reports why
            }
            return p;
        }

        public void Dispose() { StopBypass(); StopServer(); StopTelegram(); _job.Dispose(); }
    }

    /// <summary>A Windows job object: if this app dies for any reason, its child processes die too.</summary>
    sealed class ChildJob : IDisposable
    {
        IntPtr _handle;

        public ChildJob()
        {
            _handle = CreateJobObject(IntPtr.Zero, null);
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            SetInformationJobObject(_handle, 9, ref info, (uint)Marshal.SizeOf(info));
        }

        public void Add(Process p) { if (!AssignProcessToJobObject(_handle, p.Handle)) Log.Write("Job assignment failed: " + Marshal.GetLastWin32Error()); }
        public void Dispose() { if (_handle != IntPtr.Zero) { CloseHandle(_handle); _handle = IntPtr.Zero; } }

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit;
            public UIntPtr Affinity; public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS { public ulong A, B, C, D, E, F; }
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation; public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int type, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint len);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    }

    public static class Tools
    {
        public static string System32(string exe) { return Path.Combine(Environment.SystemDirectory, exe); }

        public static int Run(string exe, string args) { string ignored; return Run(exe, args, 15000, out ignored); }

        public static int Run(string exe, string args, int timeoutMs, out string output)
        {
            using (var p = new Process { StartInfo = new ProcessStartInfo(System32(exe), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
            {
                var sb = new StringBuilder();
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { };
                try { p.Start(); } catch (Win32Exception ex) { output = ex.Message; return -1; }
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch (InvalidOperationException) { } output = ""; return -1; }
                p.WaitForExit();
                lock (sb) output = sb.ToString();
                return p.ExitCode;
            }
        }

        public static bool ServiceExists(string name) { return Run("sc.exe", "query \"" + name + "\"") == 0; }

        public static bool ServiceRunning(string name)
        {
            string o; // "4  RUNNING": the number is the same in every Windows language
            return Run("sc.exe", "query \"" + name + "\"", 15000, out o) == 0 && System.Text.RegularExpressions.Regex.IsMatch(o, @":\s+4\s+RUNNING");
        }
    }
}
