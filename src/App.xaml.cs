using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace ZapretSwitch
{
    public partial class App : Application
    {
#if TESTBUILD
        const string Shared = @"Local\ZapretSwitchTest."; // a test must never reach the installed app
#else
        const string Shared = @"Local\ZapretSwitch.";
#endif
        static Mutex _single;
        EventWaitHandle _show, _quit;
        Controller _controller;
        MainWindow _window;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            bool quit = e.Args.Contains("--quit");
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, Shared + "Show");
            _quit = new EventWaitHandle(false, EventResetMode.AutoReset, Shared + "Quit");
            bool first;
            _single = new Mutex(true, Shared + "Instance", out first);
            if (!first) { (quit ? _quit : _show).Set(); Shutdown(); return; }
            if (quit) { Shutdown(); return; }

            string root = AppDomain.CurrentDomain.BaseDirectory, hosts = HostsFile.SystemPath;
#if TESTBUILD
            root = Environment.GetEnvironmentVariable("ZS_ROOT") ?? root;
            hosts = Path.Combine(root, "test-hosts");
            Vpn.TestFile = Path.Combine(root, "test-vpn");
            ChatGpt.TestFile = Path.Combine(root, "test-russia");
            Probe.TestFile = Path.Combine(root, "test-offline");
            Warp.TestFile = Path.Combine(root, "test-silent");
            Cloud.TestFile = Path.Combine(root, "test-clouds");
            Cloud.TestList = Path.Combine(root, "engine", "lists", "ipset-all.txt");
            TikTok.TestFile = Path.Combine(root, "test-tiktok");
            TikTok.TestLists = Path.Combine(root, "engine", "lists");
            string breaks = Path.Combine(root, "test-breaks"); // names the method that breaks every connection, or "all"
            Probe.TestBroken = () => _controller != null && _controller.Engine.BypassRunning && File.Exists(breaks) && new[] { "all", _controller.Engine.Method }.Contains(File.ReadAllText(breaks).Trim());
            Warp.Api = "http://127.0.0.1:18199/reg"; // nothing listens there unless a test does
#endif
            try { _controller = new Controller(root, hosts); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                MessageBox.Show(ex.Message, "ZapretSwitch", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }
            T.Ru = (_controller.Config.Language ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "ru";
            _controller.RefreshText(); // its first status was written before the language was known

            _window = new MainWindow(_controller);
            bool tray = e.Args.Contains("--tray");
            if (!tray) _window.Show();
            Listen(_show, () => _window.Reveal());
            Listen(_quit, () => _window.Quit());
#if TESTBUILD
            Listen(new EventWaitHandle(false, EventResetMode.AutoReset, Shared + "Network"), () => _controller.OnNetworkChanged(null, null));
#endif
            DispatcherUnhandledException += (s, a) => { Log.Write(a.Exception.ToString()); a.Handled = true; };
            SessionEnding += (s, a) => _controller.Dispose();
            if (tray && _controller.Config.WasOn) { var ignored = _controller.TurnOn(); }
        }

        void Listen(EventWaitHandle handle, Action action)
        {
            new Thread(() => { while (handle.WaitOne()) Dispatcher.BeginInvoke(action); }) { IsBackground = true }.Start();
        }
    }
}
