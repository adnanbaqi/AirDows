// SPDX-License-Identifier: GPL-2.0-only
// Modified by the AirDows project on 2026-12-25 to expose licensing information.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Json = System.Collections.Generic.Dictionary<string,object>;

internal sealed partial class AirDows
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly string Inbox = Path.Combine(Home, "Downloads", "AirDows");
    static readonly string Keys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AirDows", "Identity");
    static readonly string Name = Environment.MachineName;
    static readonly Color[][] AvatarPalette = {
        new[] { Color.FromRgb(227,241,255), Color.FromRgb(0,122,255) },
        new[] { Color.FromRgb(230,249,236), Color.FromRgb(36,138,61) },
        new[] { Color.FromRgb(243,236,255), Color.FromRgb(123,66,246) },
        new[] { Color.FromRgb(255,241,230), Color.FromRgb(217,107,0) },
        new[] { Color.FromRgb(230,248,250), Color.FromRgb(0,136,158) },
        new[] { Color.FromRgb(255,235,240), Color.FromRgb(215,0,64) }
    };
    readonly Window window;
    readonly Forms.NotifyIcon tray;
    readonly System.Drawing.Icon trayIcon;
    readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
    readonly ListBox peers;
    readonly ToggleButton toggle;
    readonly Button send, scan, choose;
    readonly TextBlock activity, radarEmpty;
    readonly ProgressBar progress;
    const string PickLabel = "Add files";
    string[] files = new string[0];
    string servicePath, active, offer, mode, radioState, bindError;
    Radio radio;
    Engine engine;
    WifiGuard wifiGuard;
    Json serviceState;
    bool working, quitting, listening, receiving, scanning;
    DateTime until;
    internal sealed class Peer {
        public string Id, Target;
        public string Label { get; set; }
        public string Initials { get; set; }
        public Brush AvatarBg { get; set; }
        public Brush AvatarFg { get; set; }
        public override string ToString() { return Label; }
    }
    T Ui<T>(string key) where T:class {
        var control = window.FindName(key) as T;
        if (control == null) throw new InvalidOperationException("Main.xaml needs a " + typeof(T).Name + " named " + key + ".");
        return control;
    }
    internal static Window Load() {
        Window view;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            view = (Window)System.Windows.Markup.XamlReader.Load(stream);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Logo.png")) {
            try {
                var logo = new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                ((Image)view.FindName("Mark")).Source = logo;
                view.Icon = RenderLogo(logo, 64);
            }
            catch (Exception e) {
                throw new InvalidDataException("Check App\\Logo.png. It must be a valid PNG image.", e);
            }
        }
        return view;
    }
    [STAThread]
    public static void Main(string[] args) {
        bool first;
        using (var running = new Mutex(false, @"Local\AirDows.Running"))
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AirDows.Show", out first)) {
            if (!first) { signal.Set(); return; }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            RegisteredWaitHandle reg = null;
            app.Startup += delegate {
                var client = new AirDows(true);
                reg = ThreadPool.RegisterWaitForSingleObject(signal, delegate {
                    app.Dispatcher.BeginInvoke(new Action(client.Show));
                }, null, -1, false);
                if (!args.Contains("--tray")) client.Show();
                client.Probe();
                app.SessionEnding += delegate { client.Cleanup(); };
            };
            app.Run();
            reg.Unregister(null);
        }
    }
    static BitmapSource RenderLogo(BitmapSource logo, int size) {
        double scale = (double)size / Math.Max(logo.PixelWidth, logo.PixelHeight);
        double width = logo.PixelWidth * scale, height = logo.PixelHeight * scale;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
            dc.DrawImage(logo, new Rect((size-width)/2, (size-height)/2, width, height));
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
    internal static byte[] IconBytes(Window view, params int[] sizes) {
        var logo = (BitmapSource)((Image)view.FindName("Mark")).Source;
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream)) {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            // Each ICO directory record points to one independently encoded PNG.
            stream.SetLength(6 + sizes.Length * 16);
            foreach (int size in sizes) {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(RenderLogo(logo, size)));
                using (var frame = new MemoryStream()) {
                    png.Save(frame);
                    byte dimension = (byte)(size == 256 ? 0 : size);
                    writer.Write(new byte[] {dimension,dimension,0,0,1,0,32,0});
                    writer.Write((int)frame.Length);
                    writer.Write((int)stream.Length);
                    long next = stream.Position;
                    stream.Position = stream.Length;
                    frame.WriteTo(stream);
                    stream.Position = next;
                }
            }
            return stream.ToArray();
        }
    }
    internal AirDows(bool showTray) {
        window = Load();
        PositionPopup();
        window.SourceInitialized += delegate { PositionPopup(); };
        window.IsVisibleChanged += delegate {
            UpdateRadarState();
            if (window.IsVisible) {
                PositionPopup();
                if (SystemParameters.ClientAreaAnimation) {
                    var rise = new TranslateTransform();
                    ((FrameworkElement)window.Content).RenderTransform = rise;
                    rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(22, 0, TimeSpan.FromMilliseconds(360)) {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                    window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)));
                }
            }
        };
        Ui<Grid>("Header").MouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e) {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) window.DragMove();
        };
        Ui<Button>("Hide").Click += delegate { window.Close(); };
        Ui<Button>("SettingsButton").Click += delegate { SetSettings(true); };
        Ui<Button>("CloseSettings").Click += delegate { SetSettings(false); };
        Ui<Border>("SettingsBackdrop").MouseLeftButtonDown += delegate { SetSettings(false); };
        window.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            if (Ui<Grid>("SettingsSheet").IsVisible) SetSettings(false);
            else if (offer == null) window.Close();
            e.Handled = true;
        };
        peers = Ui<ListBox>("Peers");
        toggle = Ui<ToggleButton>("Toggle");
        send = Ui<Button>("Send");
        scan = Ui<Button>("Scan");
        choose = Ui<Button>("Choose");
        activity = Ui<TextBlock>("Activity");
        radarEmpty = Ui<TextBlock>("RadarEmpty");
        progress = Ui<ProgressBar>("Progress");
        Ui<TextBlock>("Device").Text = Name;
        activity.Text = "";
        using (var stream = new MemoryStream(IconBytes(window, 32))) trayIcon = new System.Drawing.Icon(stream);
        tray = new Forms.NotifyIcon { Icon=trayIcon, Text="AirDows", Visible=showTray };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open AirDows", null, delegate { Show(); });
        menu.Items.Add("Open inbox", null, delegate { OpenInbox(); });
        var licenses = new Forms.ToolStripMenuItem("Licenses");
        licenses.DropDownItems.Add("GNU GPL version 2", null, delegate { OpenNotice("LICENSE"); });
        licenses.DropDownItems.Add("Credits and source code", null, delegate { OpenNotice("THIRD-PARTY-NOTICES.md"); });
        menu.Items.Add(licenses);
        menu.Items.Add("Quit", null, delegate { Quit(); });
        tray.ContextMenuStrip = menu;
        tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Show(); };
        tray.BalloonTipClicked += delegate { Show(); };
        window.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) {
#if DEVELOPMENT
            if (!quitting) { e.Cancel = true; window.Dispatcher.BeginInvoke(new Action(Quit)); }
#else
            if (!quitting) { e.Cancel = true; window.Hide(); }
#endif
        };
        var startup = Ui<CheckBox>("Startup");
#if DEVELOPMENT
        Ui<TextBlock>("Brand").Text = "AirDows · Test";
        window.Title = "AirDows · Test";
        startup.Visibility = Visibility.Collapsed;
        Ui<Border>("SettingsDivider").Visibility = Visibility.Collapsed;
        Ui<Button>("Hide").ToolTip = "Quit test session";
#endif
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            startup.IsChecked = key != null && key.GetValue("AirDows") != null;
        startup.Click += delegate {
            try {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey)) {
                    if (startup.IsChecked == true) key.SetValue("AirDows", Wire.Quote(Assembly.GetExecutingAssembly().Location) + " --tray");
                    else key.DeleteValue("AirDows", false);
                }
            } catch (Exception ex) { startup.IsChecked = !startup.IsChecked; activity.Text = ex.Message; }
        };
        Ui<Button>("Inbox").Click += delegate { OpenInbox(); };
        Ui<Button>("Local").Click += delegate { ShareLocal(); };
        Ui<Button>("Recheck").Click += delegate { Probe(); };
        toggle.Click += delegate { Toggle(); };
        choose.Click += delegate {
            var picker = new OpenFileDialog { Multiselect=true, Title="Choose files to share" };
            if (picker.ShowDialog(window) == true) SelectFiles(picker.FileNames);
        };
        window.Drop += delegate(object sender, DragEventArgs e) {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) SelectFiles((string[])e.Data.GetData(DataFormats.FileDrop));
        };
        peers.SelectionChanged += delegate { Refresh(); };
        scan.Click += delegate { Search(); };
        send.Click += delegate { Transfer(); };
        Ui<Button>("Accept").Click += delegate { Answer(true); };
        Ui<Button>("Decline").Click += delegate { Answer(false); };
        tick.Tick += delegate {
            if (radio == null) return;
            if (wifiGuard != null && !working) {
                radio.RequestStatus();
                var reason = wifiGuard.Check(serviceState, DateTime.UtcNow,
                    WifiGuard.HasGateway(serviceState.Get("stationTapId")));
                if (reason != null) { ReturnWifi(reason); return; }
                if (wifiGuard.Ready && engine == null) {
                    try { StartEngine(); }
                    catch (Exception ex) { Fail(ex.Message); return; }
                }
            }
            if (engine == null) return;
            if (active != null || offer != null) radio.Touch();
            else if (scanning && DateTime.UtcNow > until) {
                engine.Look(false); scanning = false; peers.Items.Clear();
                activity.Text = "Search finished. Select Find Devices to retry.";
                Refresh();
            } else if (scanning) radio.Touch();
        };
        tick.Start();
        Refresh();
    }
    static string MakeInitials(string label) {
        if (string.IsNullOrWhiteSpace(label)) return "?";
        var parts = label.Split(new[] { ' ', '-', '_', '\'', '\u2019' }, StringSplitOptions.RemoveEmptyEntries);
        var letters = parts.Select(p => p.FirstOrDefault(char.IsLetterOrDigit)).Where(c => c != '\0').ToArray();
        if (letters.Length >= 2) return ("" + char.ToUpperInvariant(letters[0]) + char.ToUpperInvariant(letters[1]));
        var first = label.FirstOrDefault(char.IsLetterOrDigit);
        return first != '\0' ? char.ToUpperInvariant(first).ToString() : "?";
    }
    void UpdateRadarState() {
        bool empty = peers.Items.Count == 0;
        Ui<Grid>("EmptyPanel").Visibility = radarEmpty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        radarEmpty.Text = engine == null ? (radio == null ? "AirDrop Off" : "Connecting…") :
            scanning ? "Searching…" : "Ready";
        Ui<TextBlock>("RadarHint").Text = engine != null && !scanning ?
            "" : "";
        SetPulse(empty && scanning && active == null && offer == null && window.IsVisible);
    }
    void SetPulse(bool pulse) {
        var pulseRing = Ui<System.Windows.Shapes.Ellipse>("RadarPulse");
        if (pulse == pulseRing.HasAnimatedProperties) return;
        if (pulse) {
            var dur = TimeSpan.FromSeconds(1.65);
            var scale = new ScaleTransform();
            pulseRing.RenderTransform = scale;
            var expand = new DoubleAnimation(0.85, 3.0, dur) { RepeatBehavior = RepeatBehavior.Forever };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, expand);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, expand);
            pulseRing.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0.72, 0.0, dur) { RepeatBehavior = RepeatBehavior.Forever });
        } else {
            pulseRing.BeginAnimation(UIElement.OpacityProperty, null);
            pulseRing.ClearValue(UIElement.RenderTransformProperty);
        }
    }
    void SetSettings(bool open) {
        Ui<Grid>("MainPane").IsEnabled = !open;
        var sheet = Ui<Grid>("SettingsSheet");
        sheet.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open && SystemParameters.ClientAreaAnimation) {
            var move = new TranslateTransform(0, 28);
            sheet.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(340)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            sheet.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
        }
        Ui<Button>(open ? "CloseSettings" : "SettingsButton").Focus();
    }
    void PositionPopup() {
        // WPF work area and window bounds use the same DPI-independent units.
        Rect area = SystemParameters.WorkArea;
        const double gap = 12;
        window.MaxHeight = Math.Max(1, area.Height - gap * 2);
        window.MaxWidth = Math.Max(1, area.Width - gap * 2);
        window.Left = area.Right - Math.Min(window.Width, window.MaxWidth) - gap;
        window.Top = area.Bottom - Math.Min(window.Height, window.MaxHeight) - gap;
    }
    void Show() {
        PositionPopup();
        window.Show();
        window.WindowState = WindowState.Normal;
        window.Activate();
    }
    void Notify(string text) {
        tray.ShowBalloonTip(5000, "AirDows", text, Forms.ToolTipIcon.Info);
    }
    void OpenInbox() {
        try { Directory.CreateDirectory(Inbox); Process.Start("explorer.exe", Wire.Quote(Inbox)); }
        catch (Exception e) { activity.Text = e.Message; Show(); }
    }
    void OpenNotice(string fileName) {
        try {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);
            if (!File.Exists(path)) throw new FileNotFoundException("Missing " + fileName);
            Process.Start(Path.Combine(Environment.SystemDirectory, "notepad.exe"), Wire.Quote(path));
        }
        catch (Exception e) { activity.Text = e.Message; Show(); }
    }
    void Status(string title, string note, bool good, bool explain = false) {
        Ui<TextBlock>("Status").Text = title;
        var detail = Ui<TextBlock>("Detail");
        detail.Text = note;
        Ui<TextBlock>("Status").ToolTip = note;
        detail.Visibility = explain ? Visibility.Visible : Visibility.Collapsed;
        Ui<System.Windows.Shapes.Ellipse>("Dot").Fill = good ? new SolidColorBrush(Color.FromRgb(48,209,88)) : new SolidColorBrush(Color.FromRgb(142,142,147));
        tray.Text = "AirDows • " + title;
    }
    async void Probe() {
        if (working || quitting || radio != null) return;
        working = true; Refresh();
        Status("Checking AirDrop…", "Looking for the AirDows service on this PC.", false);
        try {
            servicePath = await Task.Run(() => Radio.InstalledEngine());
            if (servicePath == null)
                Status("Wi-Fi sharing", "Native AirDrop requires the AirDows service.", false);
            else Status("AirDrop is off", "Native AirDrop may interrupt Wi-Fi. For 2.4 GHz or any adapter, use Safari on the same network.", false);
        } catch (Exception e) { Status("Service lookup failed", e.Message, false, true); }
        finally {
            working = false; Refresh();
        }
    }
    void Refresh() {
        bool idle = active == null && offer == null;
        bool native = servicePath != null;
        Ui<StackPanel>("NativePanel").Visibility = toggle.Visibility = native ? Visibility.Visible : Visibility.Collapsed;
        Ui<StackPanel>("WifiHelp").Visibility = native ? Visibility.Collapsed : Visibility.Visible;
        Ui<Button>("Recheck").Visibility = native ? Visibility.Collapsed : Visibility.Visible;
        Ui<Button>("Recheck").IsEnabled = !working && !native;
        send.Visibility = native ? Visibility.Visible : Visibility.Collapsed;
        Ui<StackPanel>("SharingPane").Visibility = Ui<StackPanel>("Footer").Visibility =
            offer == null ? Visibility.Visible : Visibility.Collapsed;
        Ui<Button>("Local").ToolTip = radio == null ? "Open a QR code for Safari" : "Turn off AirDrop to share over Wi-Fi";
        Ui<Button>("Local").IsEnabled = idle && !working && radio==null;
        toggle.IsEnabled = native && !working && idle;
        toggle.IsChecked = radio != null;
        Ui<CheckBox>("KeepWifi").IsEnabled = !working && radio == null;
        toggle.ToolTip = working ? "Please wait…" : radio != null ? (engine == null ? "Cancel" : "Turn Off AirDrop") :
            "Turn On AirDrop";
        scan.IsEnabled = !working && engine != null && idle;
        peers.IsHitTestVisible = peers.Items.Count > 0;
        Ui<TextBlock>("Files").ToolTip = choose.ToolTip;
        choose.IsEnabled = peers.IsEnabled = idle && !working;
        send.Content = active != null ? "Cancel" : "Send";
        send.IsEnabled = !working && (active != null || (idle && peers.SelectedItem != null && files.Length > 0 && engine != null));
        progress.Visibility = active != null ? Visibility.Visible : Visibility.Collapsed;
        Ui<Border>("Offer").Visibility = offer != null ? Visibility.Visible : Visibility.Collapsed;
        UpdateRadarState();
    }
    bool Confirm(string title, string body, string action) {
        return Confirm(window, title, body, action, action == "Quit");
    }
    internal bool Confirm(Window owner, string title, string body, string action, bool destructive) {
        if (owner == window) Show();
        var alert = new Window {
            Owner=owner, WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
            WindowStartupLocation=WindowStartupLocation.CenterOwner, ShowInTaskbar=false,
            ResizeMode=ResizeMode.NoResize, Width=340, SizeToContent=SizeToContent.Height,
            FontFamily=window.FontFamily
        };
        var stack = new StackPanel();
        var card = new Border {
            Background=(Brush)window.FindResource("Shell"),
            BorderBrush=(Brush)window.FindResource("Rim"),
            BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(20),
            Padding=new Thickness(15), Margin=new Thickness(5), Child=stack
        };
        var textGroup = new StackPanel { Margin=new Thickness(2,0,2,14) };
        textGroup.Children.Add(new TextBlock {
            Text=title, TextWrapping=TextWrapping.Wrap,
            FontWeight=FontWeights.SemiBold, FontSize=17, Foreground=Brushes.White,
            Margin=new Thickness(0,0,0,8), TextAlignment=TextAlignment.Left
        });
        var content = new TextBlock {
            Text=body, FontSize=13, LineHeight=18, TextWrapping=TextWrapping.Wrap,
            Foreground=(Brush)window.FindResource("LabelSecondary"),
            TextAlignment=TextAlignment.Left
        };
        textGroup.Children.Add(new ScrollViewer {
            MaxHeight=185, Content=content, VerticalScrollBarVisibility=ScrollBarVisibility.Auto
        });
        stack.Children.Add(textGroup);

        var actions = new Grid();
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1, GridUnitType.Star) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(8) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1, GridUnitType.Star) });

        var secondaryStyle = (Style)window.FindResource(typeof(Button));
        var primaryStyle = (Style)window.FindResource("Primary");
        var no = new Button {
            Content="Cancel", Style=secondaryStyle, IsCancel=true, Height=36,
            Foreground=Brushes.White, FontWeight=FontWeights.Medium, FontSize=13
        };
        var yes = new Button {
            Content=action, Style=primaryStyle, Height=36, FontSize=13, FontWeight=FontWeights.SemiBold
        };
        if (destructive) yes.Background = (Brush)window.FindResource("Red");
        yes.Click += delegate { alert.DialogResult = true; };
        Grid.SetColumn(no, 0);
        Grid.SetColumn(yes, 2);
        actions.Children.Add(no);
        actions.Children.Add(yes);
        stack.Children.Add(actions);
        alert.Content = card;
        return alert.ShowDialog() == true;
    }
    async void Toggle() {
        if (working || active != null || offer != null) { Refresh(); return; }
        if (radio != null) { await Stop("AirDrop is paused",""); return; }
        working = true; Refresh();
        string error = null;
        try {
            servicePath = await Task.Run(() => Radio.InstalledEngine());
            if (servicePath == null) throw new IOException("Run AirDows Setup to install the wireless components.");
            bool keep = Ui<CheckBox>("KeepWifi").IsChecked == true;
            if (keep && WifiGuard.CanOfferWiredMode()) {
                if (!Confirm("Use Wi-Fi for AirDrop?", "Ethernet is connected and Wi-Fi is disconnected. Allow AirDows to use the Wi-Fi adapter for AirDrop only this session? To keep a Wi-Fi connection instead, cancel and join Wi-Fi first.", "Allow")) return;
                keep = false;
            } else if (!Confirm("Turn on AirDrop?", keep ?
                "Some adapters need 5 GHz Wi-Fi. AirDows will retry concurrent mode. Wi-Fi may pause briefly and appear as wired. If the connection fails, AirDows will stop sharing and request Wi-Fi back." :
                "AirDrop may take your Wi-Fi card offline while sharing. Use Ethernet or another adapter if you need internet. You approve each transfer.", "Turn On")) return;
            Status("Starting AirDrop", "Connecting to the Windows service…", false);
            Radio link = null;
            link = new Radio(msg => { if (radio == link) State(msg); });
            radio = link;
            wifiGuard = keep ? new WifiGuard(DateTime.UtcNow) : null;
            await link.Connect(keep);
            if (radio != link || quitting) return;
            if (keep) Describe();
            else StartEngine();
        } catch (Exception e) { error = e.Message; }
        finally { if (error == null) { working = false; Refresh(); } }
        if (error != null) await FailAsync(error);
    }
    void StartEngine() {
        Engine child = null;
        child = new Engine(servicePath, Name, Inbox, Keys, msg => {
            window.Dispatcher.BeginInvoke(new Action(delegate { if (engine == child && !quitting) Event(msg); }));
        });
        engine = child;
        listening = wifiGuard == null && radio.Listen();
        Search();
        Describe();
        Refresh();
    }
    async void ReturnWifi(string reason) {
        await Stop("AirDrop paused",reason);
        if (!window.IsVisible) Notify(reason);
    }
    void State(Json msg) {
        if (msg.Get("event") == "disconnected") { Fail("The service disconnected. Check Wi-Fi and start again."); return; }
        serviceState = msg;
        mode = msg.Get("effectiveMode");
        radioState = msg.Get("radio");
        Describe();
    }
    void Describe() {
        if (wifiGuard != null && engine == null)
            Status("Checking Wi-Fi", "Waiting for the Wi-Fi connection. Windows may show a wired icon while AirDows manages Wi-Fi.", false);
        else if (wifiGuard != null && (mode != "concurrent" || serviceState.Get("wifi") != "connected"))
            Status("Wi-Fi reconnecting", "AirDrop will pause if the Wi-Fi connection doesn’t return.", false, true);
        else if (mode == "off") Status("Wi-Fi is off", "Restart the AirDows service in Windows Services.", false, true);
        else if (radioState == "error") Status("Wi-Fi radio unavailable",
            (Clean(serviceState.Get("detail")) + " Turn AirDrop off and back on to retry.").Trim(), false, true);
        else if (receiving && radioState == "on") Status(wifiGuard != null ? "Wi-Fi + AirDrop" : "Ready to receive",
            mode == "ondemand" ? "The Wi-Fi adapter is dedicated to AirDrop. Ethernet can still carry internet traffic." :
            "Ready to receive from nearby Apple devices.", true);
        else if (!String.IsNullOrEmpty(bindError)) Status("Receiver unavailable", "Retrying the AirDrop connection. " + bindError, false, true);
        else if (radioState == "off" && mode == "ondemand")
            Status("On standby", listening ? "Open AirDrop on your Apple device or click Find Devices to wake this PC." : "Bluetooth wake is unavailable. Click Find Devices to wake the radio.", listening);
        else Status("Waiting for AirDrop", "Waiting for the wireless link. Keep Wi-Fi and Bluetooth on.", false);
    }
    void Search() {
        if (engine == null || active != null || offer != null) return;
        scanning = true;
        until = DateTime.UtcNow.AddSeconds(60);
        radio.Wake(false);
        if (!engine.Look(true)) { Fail("The discovery engine stopped. Turn AirDrop on again."); return; }
        activity.Text = "Looking for devices for one minute…";
        Refresh();
    }
    void SelectFiles(string[] paths) {
        if (active != null || offer != null || working) return;
        if (paths.Length == 0 || !paths.All(File.Exists)) {
            activity.Text = "Select files only. Zip folders before sending."; return;
        }
        files = paths;
        Ui<TextBlock>("Files").Text = files.Length == 1 ? Path.GetFileName(files[0]) : files.Length + " files selected";
        choose.ToolTip = String.Join("\n", files.Take(15).Select(Path.GetFileName));
        if (engine != null && !scanning) Search();
        Refresh();
    }
    void Transfer() {
        if (engine == null) return;
        if (active != null) { engine.Cancel(active); activity.Text = "Cancelling…"; return; }
        var peer = peers.SelectedItem as Peer;
        if (peer == null || !files.All(File.Exists)) { activity.Text = "Choose the files and recipient again."; return; }
        if (!Confirm("Send to " + peer.Label + "?", String.Join("\n",files.Select(Path.GetFileName)), "Send")) return;
        if (engine == null || active != null || offer != null || peers.SelectedItem != peer) return;
        active = Guid.NewGuid().ToString("N");
        if (!engine.Send(active,peer.Target,files)) { Fail("The engine did not accept the transfer."); return; }
        activity.Text = "Waiting for " + peer.Label + "…";
        progress.IsIndeterminate = true;
        Refresh();
    }
    void Answer(bool yes) {
        if (offer == null || engine == null) return;
        string id = offer;
        offer = null;
        if (yes) { active = id; progress.IsIndeterminate = true; }
        if (!engine.Answer(id,yes)) { Fail("The request is no longer available."); return; }
        activity.Text = yes ? "Waiting for the files…" : "Request declined.";
        Refresh();
    }
    static string Clean(string text) {
        return new string(text.Where(c => !Char.IsControl(c) && Char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).Take(256).ToArray());
    }
    void Event(Json msg) {
        string id = msg.Get("id"), kind = msg.Get("event");
        switch (kind) {
            case "exit": case "fatal": Fail("AirDrop engine stopped. " + msg.Get("reason")); return;
            case "receiving": receiving = msg.Yes("on"); bindError = msg.Get("reason"); Describe(); break;
            case "looking":
                if (scanning && msg.Yes("on") && active == null && offer == null && peers.Items.Count == 0)
                    activity.Text = msg.Yes("beacon") ? "Discovery active for one minute." :
                        "Bluetooth discovery unavailable. Check Bluetooth and keep AirDrop open on the other device.";
                break;
            case "peer": case "peer_gone":
                var prev = peers.Items.Cast<Peer>().FirstOrDefault(p => p.Id == id);
                if (prev != null && (kind == "peer_gone" || prev.Target != msg.Get("targetId"))) {
                    peers.Items.Remove(prev);

                }
                if (kind == "peer" && scanning && msg.Get("targetId") != "" && (prev == null || prev.Target != msg.Get("targetId"))) {
                    string label = Clean(msg.Get("name"));
                    var pal = AvatarPalette[(id.GetHashCode() & Int32.MaxValue) % AvatarPalette.Length];
                    var peer = new Peer {
                        Id=id, Target=msg.Get("targetId"), Label=label, Initials=MakeInitials(label),
                        AvatarBg=new SolidColorBrush(pal[0]), AvatarFg=new SolidColorBrush(pal[1])
                    };
                    peers.Items.Add(peer);

                    if (peers.Items.Count == 1) peers.SelectedItem = peer;
                    if (active == null) activity.Text = "Select a device and choose files to send.";
                }
                break;
            case "asked":
                var names = msg.List("files").Select(f => Clean((f as Json).Get("name"))).ToArray();
                if (active != null || offer != null || names.Length == 0 || msg.List("urls").Length > 0 || !msg.Yes("waits")) {
                    engine.Answer(id,false);
                    if (offer == null && active == null) activity.Text = "Only file requests are supported. Links were declined.";
                    return;
                }
                offer = id;
                Ui<TextBlock>("From").Text = Clean(msg.Get("sender")) + " wants to send " + names.Length + " file(s)";
                Ui<TextBlock>("Names").Text = String.Join("\n",names);
                if (Ui<Grid>("SettingsSheet").IsVisible) SetSettings(false);
                Refresh(); Ui<ScrollViewer>("Scroll").ScrollToTop();
                Notify("Incoming files. Review the request in AirDows."); Show();
                Ui<Button>("Decline").Focus();
                break;
            case "answered":
                if (msg.Get("how") != "accepted" && (offer == id || active == id)) Finish("Request " + msg.Get("how"));
                break;
            case "lost": if (id == active || id == offer) Finish("Receive stopped. " + msg.Get("reason")); break;
            case "stored": if (id == active) Finish("Received " + msg.List("names").Length + " file(s) in your inbox."); break;
            case "incoming": case "send":
                if (active != id) break;
                string state = kind == "incoming" ? "Receiving" : msg.Get("state");
                if (state == "sent") {
                    files = new string[0]; choose.ToolTip = null;
                    Ui<TextBlock>("Files").Text = PickLabel;
                    Finish("Files sent."); break;
                }
                if (new[]{"failed","declined","cancelled","refused"}.Contains(state)) {
                    Finish("Transfer " + state + ". " + msg.Get("reason")); break;
                }
                long total, done;
                if (Int64.TryParse(msg.Get("total"),out total) && total > 0 && Int64.TryParse(msg.Get("done"),out done)) {
                    progress.IsIndeterminate = false; progress.Value = 100.0 * done / total;
                    activity.Text = state + " • " + Math.Round(progress.Value) + "%";
                } else activity.Text = state + "…";
                break;
            case "error": activity.Text = msg.Get("reason"); break;
        }
        Refresh();
    }
    void Finish(string text) {
        active = offer = null; activity.Text = text;
        if (scanning) { engine.Look(false); scanning = false; peers.Items.Clear(); }
        radio.Done(); Refresh(); Notify(text);
    }
    async void Fail(string reason) { await FailAsync(reason); }
    Task FailAsync(string reason) { return Stop("AirDrop unavailable",reason); }
    async Task Stop(string title, string detail) {
        working = true;
        Radio old = radio; radio = null;
        wifiGuard = null; serviceState = null;
        Engine child = engine; engine = null;
        if (active != null || offer != null) activity.Text = "Transfer interrupted. Check the inbox before retrying.";
        active = offer = mode = radioState = bindError = null;
        receiving = listening = scanning = false;
        peers.Items.Clear();
        Refresh();
        if (child != null) await Task.Run(() => child.Dispose());
        if (old != null && !await old.Release())
            detail += " No service confirmation. If needed, use Restore Windows Wi-Fi from Start.";
        Status(title,detail,false,true); working = false; Refresh();
    }
    internal void Cleanup() {
        quitting = true;
        tick.Stop();
        SetPulse(false);
        if (engine != null) engine.Dispose();
        if (radio != null) radio.Dispose();
        tray.Dispose();
        trayIcon.Dispose();
    }
    async void Quit() {
        if (working || quitting) return;
        if ((active != null || offer != null) && !Confirm("Quit AirDows?", "This will stop the current transfer.", "Quit")) return;
        quitting = true;
        await Stop("AirDrop is paused","Closing…");
        Cleanup(); Application.Current.Shutdown();
    }
}
