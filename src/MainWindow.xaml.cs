using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace ZapretSwitch
{
    public partial class MainWindow : Window
    {
        readonly Controller _c;
        readonly Forms.NotifyIcon _tray;
        readonly Dictionary<string, TextBlock> _state = new Dictionary<string, TextBlock>();
        Button _telegram;
        TextBlock _humanCheck, _cloudName;
        Grid _cloudRow, _tikTokRow;
        bool _quitting, _editKey;
        bool _drawing; // true while the code, not the user, moves a switch

        public MainWindow(Controller controller)
        {
            _c = controller;
            InitializeComponent();
            Height = Math.Min(Height, SystemParameters.WorkArea.Height); // small laptop screens
            foreach (Service s in Service.All)
            {
                ServiceRows.Children.Add(Row(s));
                if (s.Id == "x") ServiceRows.Children.Add(_tikTokRow = Row(new Service { Id = TikTok.Id, Name = "TikTok" }));
                if (s.Id == "cloudflare") ServiceRows.Children.Add(_cloudRow = Row(new Service { Id = Cloud.Id }));
            }

            _tray = new Forms.NotifyIcon { Text = "ZapretSwitch", Visible = true };
            using (var s = Application.GetResourceStream(new Uri("app.ico", UriKind.Relative)).Stream)
                _tray.Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
            _tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };
            _tray.ContextMenuStrip = new Forms.ContextMenuStrip();
            _tray.ContextMenuStrip.Items.Add("", null, (s, e) => Reveal());
            _tray.ContextMenuStrip.Items.Add("", null, (s, e) => Toggle());
            _tray.ContextMenuStrip.Items.Add("", null, (s, e) => Quit());

            _c.Confirm = q => { Reveal(); return MessageBox.Show(this, q, "ZapretSwitch", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes; };
            _c.Changed += () => { if (Dispatcher.CheckAccess()) Redraw(); else Dispatcher.BeginInvoke(new Action(Redraw)); };
            Set(AutostartBox, _c.Autostart);
            Set(WideBox, _c.Config.WideMode);
            Set(MediaBox, _c.Config.TelegramMediaFix);
            Redraw();
        }

        Grid Row(Service s)
        {
            var g = new Grid { MinHeight = 38 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock { Text = s.Name, VerticalAlignment = VerticalAlignment.Center };
            if (s.Id == "cloudflare") _humanCheck = name;
            if (s.Id == Cloud.Id) _cloudName = name;
            g.Children.Add(name);
            var state = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(state, 1);
            g.Children.Add(state);
            _state[s.Id] = state;
            if (s.Id == "telegram")
            {
                _telegram = new Button { Style = (Style)FindResource("PlainButton"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(10, 5, 0, 5) };
                _telegram.Click += Telegram_Click;
                Grid.SetColumn(_telegram, 2);
                g.Children.Add(_telegram);
            }
            var line = new Border { BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(0, 0, 0, 1), IsHitTestVisible = false };
            Grid.SetColumnSpan(line, 3);
            g.Children.Add(line);
            return g;
        }

        void Redraw()
        {
            bool on = _c.Power == Power.On, busy = _c.Power == Power.Busy;
            Set(Switch, on || (busy && _c.Status != T.Stopping));
            AutomationProperties.SetName(Switch, on ? T.TurnOff : T.TurnOn);
            StatusText.Text = _c.Status;
            StatusText.FontSize = busy ? 18 : 24;
            DetailText.Text = _c.Detail;
            Busy.Visibility = busy ? Visibility.Visible : Visibility.Hidden;
            Busy.IsIndeterminate = busy; // the animation costs CPU even while hidden
            ErrorBox.Visibility = _c.Error == null ? Visibility.Collapsed : Visibility.Visible;
            ErrorText.Text = _c.Error ?? "";

            bool foreign = _c.Config.ForeignIp;
            Set(foreign ? ModeServer : ModeFree, true);
            ModeFree.Content = T.ModeFree;
            ModeServer.Content = T.ModeServer;
            KeyInfo.Visibility = foreign && _c.Key != null && !_editKey ? Visibility.Visible : Visibility.Collapsed;
            KeyPanel.Visibility = foreign && (_c.Key == null || _editKey) ? Visibility.Visible : Visibility.Collapsed;
            KeyServer.Text = _c.Key == null ? "" : T.Server(_c.Key.Address);
            KeyChange.Content = T.KeyChange;
            KeyTitle.Text = T.KeyTitle;
            KeyHint.Text = T.KeyBad;
            KeySave.Content = T.KeySave;
            AutomationProperties.SetName(KeyBox, T.KeyTitle);

            ServicesTitle.Text = T.Services;
            RecheckButton.Content = T.Recheck;
            RecheckButton.IsEnabled = on;
            foreach (Service s in Service.All.Where(x => x.Id != "telegram")) ShowHealth(_state[s.Id], s.Id);
            ChatGptRow.Visibility = foreign ? Visibility.Collapsed : Visibility.Visible; // all sites see the server then
            ChatGptName.Text = T.ChatGptName;
            AutomationProperties.SetName(ChatGptSwitch, T.ChatGptName);
            Set(ChatGptSwitch, _c.Config.ChatGpt);
            ShowHealth(ChatGptState, ChatGpt.Id);
            if (!_c.Config.ChatGpt) ChatGptState.Text = "";
            WarpRow.Visibility = ChatGptRow.Visibility;
            WarpName.Text = T.WarpName;
            AutomationProperties.SetName(WarpSwitch, T.WarpName);
            Set(WarpSwitch, _c.Config.TelegramWarp);
            ShowHealth(WarpState, Warp.Id);
            if (!_c.Config.TelegramWarp) WarpState.Text = "";
            else if (_c.TelegramConnecting) WarpState.Text = T.WarpConnecting;
            ShowHealth(_state[TikTok.Id], TikTok.Id);
            if (_c.TikTokChecking) Show(_state[TikTok.Id], T.CloudsChecking, "Muted");
            Health tikTok;
            lock (_c.Health) _c.Health.TryGetValue(TikTok.Id, out tikTok);
            _tikTokRow.ToolTip = tikTok == Health.Fails ? (foreign ? null : T.TikTokClosed) : foreign ? null : T.TikTokOld;
            _humanCheck.Text = T.HumanCheck;
            _cloudName.Text = T.Clouds;
            _cloudRow.Visibility = ChatGptRow.Visibility;
            ShowHealth(_state[Cloud.Id], Cloud.Id);
            if (_c.CloudsChecking) Show(_state[Cloud.Id], T.CloudsChecking, "Muted");
            _cloudRow.ToolTip = _c.CloudsClosed == null || _c.CloudsClosed.Count == 0 ? null : T.CloudsClosed(string.Join(", ", _c.CloudsClosed));
            bool proxy = _c.Engine.TelegramRunning;
            _telegram.IsEnabled = proxy;
            _telegram.Content = _c.Config.TelegramLinked ? T.TgAgain : T.TgConnect;
            Show(_state["telegram"], proxy ? (_c.Config.TelegramLinked ? T.TgReady : "") : on ? T.TgBroken : T.NotChecked, proxy ? "Green" : on ? "Red" : "Muted");

            SitesTitle.Text = T.AddSite;
            AddButton.Content = T.Add;
            AutomationProperties.SetName(SiteBox, T.AddSite);
            SiteRows.Children.Clear();
            foreach (string site in _c.Config.Sites) SiteRows.Children.Add(SiteRow(site));
            LearnedText.Text = T.Learned(_c.Learned);

            SettingsBox.Header = T.Settings;
            AutostartBox.Content = T.Autostart;
            WideBox.Content = T.Wide;
            MediaBox.Content = T.TgMedia;
            RetuneButton.Content = T.Retune;
            RetuneButton.IsEnabled = !busy && !foreign;
            ForgetButton.Content = T.Forget;
            LogButton.Content = T.OpenLog;
            ProjectButton.Content = T.Project;
            LanguageButton.Content = T.Language;
            IpNote.Text = foreign ? T.IpNoteServer : (_c.Config.ChatGpt ? T.IpNoteChatGpt : T.IpNote) + (_c.Config.TelegramWarp ? "\n" + T.IpNoteWarp : "");

            _tray.Text = "ZapretSwitch: " + _c.Status;
            _tray.ContextMenuStrip.Items[0].Text = T.Open;
            _tray.ContextMenuStrip.Items[1].Text = _c.Power == Power.Off ? T.TurnOn : T.TurnOff;
            _tray.ContextMenuStrip.Items[2].Text = T.Exit;
        }

        void Set(System.Windows.Controls.Primitives.ToggleButton b, bool on)
        {
            bool outer = _drawing;
            _drawing = true;
            b.IsChecked = on;
            _drawing = outer;
        }

        void ShowHealth(TextBlock t, string id)
        {
            Health h;
            lock (_c.Health) if (!_c.Health.TryGetValue(id, out h)) h = Health.Unknown;
            Show(t, h == Health.Works ? T.Works : h == Health.Partly ? T.Partly : h == Health.Fails ? T.Fails : T.NotChecked,
                 h == Health.Works ? "Green" : h == Health.Partly ? "Amber" : h == Health.Fails ? "Red" : "Muted");
        }

        void Show(TextBlock t, string text, string brush) { t.Text = text; t.Foreground = (Brush)FindResource(brush); }

        FrameworkElement SiteRow(string site)
        {
            var d = new DockPanel();
            var b = new Button { Content = T.Remove, Style = (Style)FindResource("LinkButton") };
            AutomationProperties.SetName(b, T.Remove + " " + site);
            b.Click += (s, e) => _c.RemoveSite(site);
            DockPanel.SetDock(b, Dock.Right);
            d.Children.Add(b);
            d.Children.Add(new TextBlock { Text = site, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            return d;
        }

        async void Toggle() { if (_c.Power == Power.Off) await _c.TurnOn(); else await _c.TurnOff(); }

        // Checked/Unchecked instead of Click: screen readers flip switches without clicking.
        void Switch_Flipped(object sender, RoutedEventArgs e) { if (!_drawing) Toggle(); }
        async void Mode_Checked(object sender, RoutedEventArgs e) { if (!_drawing) await _c.SetForeign(sender == ModeServer); }
        void KeyChange_Click(object sender, RoutedEventArgs e) { _editKey = true; Redraw(); KeyBox.Focus(); }

        async void KeySave_Click(object sender, RoutedEventArgs e)
        {
            _editKey = false;
            bool ok = _c.SetKey(KeyBox.Text);
            KeyHint.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
            if (!ok) { _editKey = true; return; }
            KeyBox.Clear();
            if (_c.Power != Power.Off) await _c.TurnOn(); // use the new key at once
        }

        async void Recheck_Click(object sender, RoutedEventArgs e) { await _c.Recheck(); }
        async void Retune_Click(object sender, RoutedEventArgs e) { await _c.TurnOn(true); }
        void Add_Click(object sender, RoutedEventArgs e) { AddSite(); }
        void SiteBox_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) AddSite(); }

        void AddSite()
        {
            bool ok = _c.AddSite(SiteBox.Text);
            SiteHint.Text = T.BadSite;
            SiteHint.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
            if (ok) SiteBox.Clear();
        }

        void Telegram_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, T.TgAsk, "Telegram", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            OpenInExplorer(_c.TelegramLink);
            _c.Config.TelegramLinked = true;
            _c.Save();
            Redraw();
        }

        // Explorer is not elevated, so what it opens does not inherit this app's administrator rights.
        static void OpenInExplorer(string target)
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer, "\"" + target + "\"") { UseShellExecute = false });
        }

        void Autostart_Flipped(object sender, RoutedEventArgs e) { if (_drawing) return; _c.Autostart = AutostartBox.IsChecked == true; Set(AutostartBox, _c.Autostart); }
        void Wide_Flipped(object sender, RoutedEventArgs e) { if (!_drawing) _c.SetWide(WideBox.IsChecked == true); }
        async void Media_Flipped(object sender, RoutedEventArgs e) { if (!_drawing) await _c.SetTelegramMediaFix(MediaBox.IsChecked == true); }
        async void ChatGpt_Flipped(object sender, RoutedEventArgs e)
        {
            if (_drawing) return;
            bool on = ChatGptSwitch.IsChecked == true;
            if (on) await System.Windows.Threading.Dispatcher.Yield(); // lets a screen reader finish the flip before the question opens
            if (on && MessageBox.Show(this, T.ChatGptAsk, T.ChatGptName, MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) { Set(ChatGptSwitch, false); return; }
            await _c.SetChatGpt(on);
        }

        async void Warp_Flipped(object sender, RoutedEventArgs e)
        {
            if (_drawing) return;
            bool on = WarpSwitch.IsChecked == true;
            if (on) await System.Windows.Threading.Dispatcher.Yield(); // as above
            if (on && MessageBox.Show(this, T.WarpAsk, T.WarpName, MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) { Set(WarpSwitch, false); return; }
            await _c.SetTelegramWarp(on);
        }

        void Forget_Click(object sender, RoutedEventArgs e) { _c.ForgetLearned(); }
        void Log_Click(object sender, RoutedEventArgs e) { if (File.Exists(Log.Path)) OpenInExplorer(Log.Path); }
        void Project_Click(object sender, RoutedEventArgs e) { OpenInExplorer("https://github.com/towalet/ZapretSwitch"); }
        void Language_Click(object sender, RoutedEventArgs e) { T.Ru = !T.Ru; _c.Config.Language = T.Ru ? "ru" : "en"; _c.Save(); _c.RefreshText(); }

        public void Reveal() { Show(); WindowState = WindowState.Normal; Activate(); }

        public async void Quit()
        {
            if (_quitting) return;
            _quitting = true;
            _tray.Visible = false;
            Hide();
            await _c.Exit();
            _tray.Dispose();
            Application.Current.Shutdown();
        }

        protected override void OnClosing(CancelEventArgs e) { if (!_quitting) { e.Cancel = true; Hide(); } base.OnClosing(e); }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            int dark = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, 4);
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }
}
