using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ZapretSwitch
{
    /// <summary>One-file installer. The same file, copied next to the app, is the uninstaller.</summary>
    static class Setup
    {
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ZapretSwitch";
        static readonly bool Ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
        static string S(string ru, string en) { return Ru ? ru : en; }

        static string Target, Desktop, StartMenu, Hosts;

        [STAThread]
        static int Main(string[] args)
        {
            Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ZapretSwitch");
            Desktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            StartMenu = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
            Hosts = HostsFile.SystemPath;
            bool silent = false;
#if TESTBUILD
            string box = Environment.GetEnvironmentVariable("ZS_BOX");
            Target = Path.Combine(box, "ZapretSwitch"); Desktop = Path.Combine(box, "desktop"); StartMenu = Path.Combine(box, "start"); Hosts = Path.Combine(box, "hosts");
            silent = true;
#endif
            Application.EnableVisualStyles();
            try
            {
                if (args.Contains("--uninstall")) return Uninstall(silent);
                if (silent) { Install(); return 0; }
                Application.Run(new Window());
                return 0;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                if (silent) Console.Error.WriteLine(ex);
                else MessageBox.Show(ex.Message, "ZapretSwitch", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static string App { get { return Path.Combine(Target, "ZapretSwitch.exe"); } }

        static void CloseApp()
        {
            if (!File.Exists(App)) return;
            using (Process p = Process.Start(new ProcessStartInfo(App, "--quit") { UseShellExecute = false })) p.WaitForExit(5000);
            for (int i = 0; i < 60 && Running(); i++) Thread.Sleep(250);
            if (Running()) throw new IOException(S("Закройте ZapretSwitch и попробуйте снова", "Close ZapretSwitch and try again"));
        }

#if TESTBUILD
        static bool Running() { return false; } // the installed app may be open while the tests run
#else
        static bool Running() { return Process.GetProcessesByName("ZapretSwitch").Length > 0; }
#endif

        static void Install()
        {
            CloseApp();
            // Folders that contain only shipped files; settings and learned sites live elsewhere and are kept.
            foreach (string d in new[] { "bin", "lua", "strategies", "telegram", "server" })
            {
                string old = Path.Combine(Target, "engine", d);
                if (Directory.Exists(old)) Directory.Delete(old, true);
            }
            string root = Path.GetFullPath(Target) + Path.DirectorySeparatorChar;
            using (var zip = new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")))
                foreach (ZipArchiveEntry e in zip.Entries.Where(x => x.Name.Length > 0))
                {
                    string file = Path.GetFullPath(Path.Combine(root, e.FullName));
                    if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(e.FullName);
                    if (File.Exists(file) && Path.GetFileName(file) == "list-auto.txt") continue; // sites the app has learned
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    e.ExtractToFile(file, true);
                }
            string self = Path.Combine(Target, "uninstall.exe");
            File.Copy(Assembly.GetExecutingAssembly().Location, self, true);
            Shortcut(Desktop); Shortcut(StartMenu);
#if !TESTBUILD
            using (RegistryKey k = Registry.LocalMachine.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "ZapretSwitch"); k.SetValue("DisplayVersion", typeof(Config).Assembly.GetName().Version.ToString(3)); k.SetValue("DisplayIcon", App);
                k.SetValue("InstallLocation", Target); k.SetValue("UninstallString", "\"" + self + "\" --uninstall");
                k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
            }
#endif
        }

        static void Shortcut(string folder)
        {
            Directory.CreateDirectory(folder);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(Path.Combine(folder, "ZapretSwitch.lnk"));
            link.TargetPath = App; link.WorkingDirectory = Target; link.Save();
        }

        static int Uninstall(bool silent)
        {
            if (!silent && MessageBox.Show(S("Удалить ZapretSwitch?", "Remove ZapretSwitch?"), "ZapretSwitch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 0;
            CloseApp();
            new HostsFile(Hosts, null).Clear();
            foreach (string f in new[] { Desktop, StartMenu }) File.Delete(Path.Combine(f, "ZapretSwitch.lnk"));
            string sys = Environment.SystemDirectory;
#if !TESTBUILD
            using (Process p = Process.Start(new ProcessStartInfo(Path.Combine(sys, "schtasks.exe"), "/Delete /F /TN ZapretSwitch") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(10000);
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false);
#endif
            // This program is inside the folder, so the folder goes a moment after it exits.
            Process.Start(new ProcessStartInfo(Path.Combine(sys, "cmd.exe"), "/d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Target + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = sys });
            if (!silent) MessageBox.Show(S("Программа удалена", "ZapretSwitch was removed"), "ZapretSwitch");
            return 0;
        }

        sealed class Window : Form
        {
            readonly Label _text = new Label { AutoSize = false, Dock = DockStyle.Fill };
            readonly Button _go = new Button { Dock = DockStyle.Bottom, Height = 44 };

            public Window()
            {
                Text = "ZapretSwitch"; Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                Font = new Font("Segoe UI", 10f); AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(400, 190); Padding = new Padding(20);
                FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen;
                _text.Text = S("Программа открывает заблокированные сайты: Discord, YouTube, Instagram, Telegram и другие.\n\nБудет установлена в:\n", "Opens blocked sites: Discord, YouTube, Instagram, Telegram and others.\n\nInstalls to:\n") + Target;
                _go.Text = S("Установить", "Install");
                _go.Click += async (s, e) =>
                {
                    _go.Enabled = false; _go.Text = S("Устанавливаю…", "Installing…");
                    try { await RunSta(Install); Process.Start(App); Close(); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "ZapretSwitch", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        _go.Enabled = true; _go.Text = S("Установить", "Install");
                    }
                };
                Controls.Add(_text); Controls.Add(_go); AcceptButton = _go;
            }

            static Task RunSta(Action a) // the shortcut object needs an STA thread
            {
                var done = new TaskCompletionSource<bool>();
                var t = new Thread(() => { try { a(); done.SetResult(true); } catch (Exception ex) { done.SetException(ex); } });
                t.SetApartmentState(ApartmentState.STA); t.Start();
                return done.Task;
            }
        }
    }
}
