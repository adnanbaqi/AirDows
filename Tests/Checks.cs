// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Json = System.Collections.Generic.Dictionary<string,object>;

// Included in AirDowsChecks.exe only. Exercise the actual controller and XAML
// without starting the radio, touching the registry or opening a desktop window.
internal sealed partial class AirDows
{
    internal string SelectDiscoveredDevice(Engine testEngine, Json discovery, string path) {
        servicePath = "loopback";
        engine = testEngine;
        try {
            scanning = true;
            SelectFiles(new[] { path });
            Event(discovery);
            var peer = peers.SelectedItem as Peer;
            if (peer == null || peer.Target != discovery.Get("targetId") || !send.IsEnabled ||
                radarEmpty.Visibility != Visibility.Collapsed || !scan.IsEnabled)
                throw new Exception("The discovered receiver was not selectable in AirDows");
            Event(new Json {{"event","peer_gone"},{"id",discovery.Get("id")}});
            if (send.IsEnabled || peers.Items.Count != 0 || radarEmpty.Visibility != Visibility.Visible)
                throw new Exception("A departed receiver was still selectable");
            return peer.Target;
        } finally {
            engine = null;
            scanning = false;
            Cleanup();
        }
    }
    internal void CheckControls() {
        var workArea = SystemParameters.WorkArea;
        if (window.Width > 360 || window.Height > 380 || window.ShowInTaskbar ||
            Math.Abs(workArea.Bottom - window.Top - Math.Min(window.Height,window.MaxHeight) - 12) > 1 ||
            Math.Abs(workArea.Right - window.Left - Math.Min(window.Width,window.MaxWidth) - 12) > 1)
            throw new Exception("Popup must fit above the taskbar in the bottom right corner");
        if (toggle.Visibility != Visibility.Collapsed || Ui<StackPanel>("WifiHelp").Visibility != Visibility.Visible ||
            Ui<StackPanel>("NativePanel").Visibility != Visibility.Collapsed ||
            !Ui<Button>("Recheck").IsEnabled || !Ui<Button>("Local").IsEnabled)
            throw new Exception("Missing service must leave Wi-Fi sharing and service lookup available");
        Ui<Button>("SettingsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Ui<Grid>("SettingsSheet").Visibility != Visibility.Visible) throw new Exception("Settings did not open");
        Ui<Button>("CloseSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Ui<Grid>("SettingsSheet").Visibility != Visibility.Collapsed) throw new Exception("Settings did not close");
        servicePath = "test-only";
        Refresh();
        if (toggle.Visibility != Visibility.Visible || !toggle.IsEnabled ||
            Ui<StackPanel>("NativePanel").Visibility != Visibility.Visible ||
            Ui<StackPanel>("WifiHelp").Visibility != Visibility.Collapsed || scan.IsEnabled || send.IsEnabled)
            throw new Exception("Incorrect native controls while AirDrop is off");
        var view = (FrameworkElement)window.Content;
        Ui<TextBlock>("Files").Text = new string('a',180) + ".jpg";
        view.Measure(new Size(window.Width,window.Height));
        view.Arrange(new Rect(0,0,window.Width,window.Height));
        view.UpdateLayout();
        if (Ui<ScrollViewer>("Scroll").ScrollableHeight > 0 || choose.ActualWidth > window.Width ||
            Ui<TextBlock>("Files").ActualWidth > choose.ActualWidth || send.ActualHeight < 30)
            throw new Exception("A long filename pushed a control outside the popup");
        offer = "incoming";
        Refresh();
        if (Ui<Border>("Offer").Visibility != Visibility.Visible ||
            Ui<StackPanel>("SharingPane").Visibility != Visibility.Collapsed ||
            Ui<StackPanel>("Footer").Visibility != Visibility.Collapsed)
            throw new Exception("The file offer must replace the sending controls");
        offer = null;
        Refresh();
        Console.WriteLine("PASS popup bounds, long filenames and incoming layout");
        var ring = Ui<System.Windows.Shapes.Ellipse>("RadarPulse");
        for (int i=0; i<2; i++) {
            SetPulse(true);
            if (!ring.HasAnimatedProperties || !ring.RenderTransform.HasAnimatedProperties)
                throw new Exception("Radar animation did not start");
            SetPulse(false);
            if (ring.HasAnimatedProperties || ring.RenderTransform.HasAnimatedProperties || ring.Opacity != 0)
                throw new Exception("Radar animation did not stop");
        }
        Console.WriteLine("PASS Wi-Fi only and native controls, settings, radar start and stop");
    }
}

internal sealed class Checks
{
    static void TestWifi() {
        var now = DateTime.UtcNow;
        var guard = new WifiGuard(now);
        // Recorded MT7922 state. The requested mode differs from the effective mode.
        var fallback = new Json {{"mode","concurrent"},{"effectiveMode","ondemand"},
            {"concurrentFallback","24ghz-only"},{"radio","on"},{"wifi",""}};
        if (guard.Check(fallback, now, false) != null || guard.Ready)
            throw new Exception("Should wait for a fresh service snapshot");
        var explanation = guard.Check(fallback, now.AddSeconds(4), false);
        if (explanation == null || !explanation.Contains("5 GHz") || guard.Ready)
            throw new Exception("2.4 GHz fallback was not detected");
        var connected = new Json {{"mode","concurrent"},{"effectiveMode","concurrent"},
            {"wifi","connected"},{"radio","on"}};
        guard = new WifiGuard(now);
        if (WifiGuard.HasGateway("") || guard.Check(connected,now.AddSeconds(6),false) != null || guard.Ready)
            throw new Exception("A Wi-Fi association alone is not a route");
        if (guard.Check(connected,now.AddSeconds(46),false) == null)
            throw new Exception("Missing gateway did not time out");
        guard = new WifiGuard(now);
        if (guard.Check(connected,now.AddSeconds(10),true) != null || !guard.Ready)
            throw new Exception("Concurrent Wi-Fi with a gateway should allow sharing");
        if (guard.Check(connected,now.AddSeconds(12),false) != null ||
            guard.Check(connected,now.AddSeconds(26),false) == null)
            throw new Exception("Lost Wi-Fi route was not handled");
        Console.WriteLine("PASS Wi-Fi fallback, concurrent link, missing gateway and link loss");
    }
    sealed class Endpoint : IDisposable {
        readonly BlockingCollection<Json> queue = new BlockingCollection<Json>();
        readonly string folder;
        public readonly Engine Engine;
        public Endpoint(string exe, string root, string name, int port, int other) {
            folder = Path.Combine(root,name);
            Engine = new Engine(exe,name,folder,Path.Combine(root,name+"-keys"),queue.Add,
                "--loopback --port " + port + " --peer [::1]:" + other);
            Wait("ready", x => x.Yes("ask"));
            Wait("receiving", x => x.Yes("on"));
        }
        public Json Wait(string kind, Func<Json,bool> match) {
            var stop = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < stop) {
                Json msg;
                if (!queue.TryTake(out msg, 500)) continue;
                string ev = msg.Get("event");
                if (ev == kind && match(msg)) return msg;
                if (ev=="fatal" || ev=="error" || ev=="exit" || ev=="lost" ||
                    (ev=="send" && new[]{"failed","declined","cancelled","refused"}.Contains(msg.Get("state"))))
                    throw new Exception(Wire.Line(msg));
            }
            throw new TimeoutException("Waiting for " + kind);
        }
        public void Test(Endpoint receiver, string name, bool accept) {
            Engine.Look(true);
            Json discovery = Wait("peer", x => x.Get("targetId") != "");
            string path = Path.Combine(folder,name);
            byte[] data = new byte[3145729];
            new Random(100).NextBytes(data);
            File.WriteAllBytes(path,data);
            string target = new AirDows(false).SelectDiscoveredDevice(Engine,discovery,path);
            Console.WriteLine("PASS engine discovery, radar selection, Send button and peer departure");
            string id = Guid.NewGuid().ToString("N");
            if (!Engine.Send(id,target,new[] { path })) throw new Exception("Send failed");
            Json ask = receiver.Wait("asked", x => x.Yes("waits"));
            if (((Json)ask.List("files").Single()).Get("name") != name || File.Exists(Path.Combine(receiver.folder,name)))
                throw new Exception("File offer mismatch");
            receiver.Engine.Answer(ask.Get("id"),accept);
            Wait("send", x => x.Get("id")==id && x.Get("state") == (accept ? "sent" : "declined"));
            if (accept) {
                var saved = receiver.Wait("stored", x => x.Get("id")==ask.Get("id"));
                string file = Directory.GetFiles(receiver.folder, name, SearchOption.AllDirectories).Single();
                if (saved.List("names").Single().ToString() != name) throw new Exception("Unexpected filename");
                if (!File.ReadAllBytes(file).SequenceEqual(data)) throw new Exception("Byte mismatch");
            } else if (Directory.GetFiles(receiver.folder,name,SearchOption.AllDirectories).Length > 0)
                throw new Exception("Declined file was saved");
            Engine.Look(false);
            Wait("looking", x => !x.Yes("on"));
            Console.WriteLine("PASS " + name + (accept ? " • 3 MiB verified byte for byte" : " • declined without writing"));
        }
        public void Dispose() { Engine.Dispose(); }
    }
    static void TestLocal(string dir) {
        var source=Path.Combine(dir,"from PC.bin");
        var data=new byte[256*1024+37]; new Random(14).NextBytes(data);
        File.WriteAllBytes(source,data);
        var target=Path.Combine(dir,"received");
        bool accept=false;
        using(var server=new LocalShare(IPAddress.Loopback,new[]{source},target,q=>accept,s=>{}))
        using(var browser=new WebClient {Proxy=null}) {
            if(AirDows.Code(server.Url).PixelWidth<90) throw new Exception("Missing QR image");
            if(!browser.DownloadString(server.Url).Contains("from PC.bin")) throw new Exception("Missing offer");
            foreach(var uri in new[]{"get/0","put/test.bin","put/..%5Ce.txt","put/aux.txt","put/evil%3Adata","put/hidden.lnk","get/1","/bad/"}) {
                bool rejected=false;
                accept=uri!="get/0" && uri!="put/test.bin";
                try {
                    var url=new Uri(new Uri(server.Url),uri);
                    if(uri.StartsWith("put/"))browser.UploadData(url,"PUT",new byte[0]); else browser.DownloadData(url);
                } catch(WebException e) {
                    var resp=e.Response as HttpWebResponse;
                    if(resp!=null){rejected=(int)resp.StatusCode>=400 && (int)resp.StatusCode<500;resp.Dispose();}
                }
                if(!rejected)throw new Exception("Failed to reject "+uri);
            }
            if(Directory.Exists(target))throw new Exception("Rejected data saved");
            accept=true;
            if(!browser.DownloadData(server.Url+"get/0").SequenceEqual(data))throw new Exception("Bad download");
            browser.UploadData(server.Url+"put/"+Uri.EscapeDataString("猫 file.bin"),"PUT",data);
            browser.UploadData(server.Url+"put/"+Uri.EscapeDataString("猫 file.bin"),"PUT",new byte[0]);
            if(!File.ReadAllBytes(Path.Combine(target,"猫 file.bin")).SequenceEqual(data) ||
                new FileInfo(Path.Combine(target,"猫 file (1).bin")).Length!=0)throw new Exception("Bad upload");
        }
        Console.WriteLine("PASS local QR, two-way HTTP, refusal, unsafe names and duplicate handling");
    }

    static int Port() {
        var socket = new TcpListener(IPAddress.IPv6Loopback,0);
        socket.Start();
        try { return ((IPEndPoint)socket.LocalEndpoint).Port; }
        finally { socket.Stop(); }
    }
    static void TestRadar(Window w, FrameworkElement view) {
        var list = w.FindName("Peers") as ListBox;
        if (list == null || !(w.FindName("Toggle") is System.Windows.Controls.Primitives.ToggleButton))
            throw new Exception("Main.xaml must match the radar controls in AirDows.cs");
        var peer = new AirDows.Peer { Label = "Test iPhone", Initials = "TI" };
        list.Items.Add(peer);
        list.SelectedItem = peer;
        view.Measure(new Size(w.Width,w.Height));
        view.Arrange(new Rect(0,0,w.Width,w.Height));
        view.UpdateLayout();
        var item = list.ItemContainerGenerator.ContainerFromItem(peer) as ListBoxItem;
        if (item == null || !item.IsSelected) throw new Exception("Could not select radar device");
        var label = item.Template.FindName("LabelText", item) as TextBlock;
        var avatar = item.Template.FindName("Avatar", item) as Border;
        var initials = avatar == null ? null : avatar.Child as TextBlock;
        if (label == null || label.Text != peer.Label || initials == null || initials.Text != peer.Initials)
            throw new Exception("Radar device name or initials failed to render");
        list.Items.Clear();
        Console.WriteLine("PASS radar controls, device selection, name and initials");
    }
    [STAThread]
    static int Main(string[] args) {
        if (args.Length == 1 && args[0] == "--icon") {
            var icon = AirDows.IconBytes(AirDows.Load(), 16, 20, 24, 32, 40, 48, 64, 128, 256);
            File.WriteAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AirDows.ico"), icon);
            return 0;
        }
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"AirDows-"+Guid.NewGuid().ToString("N"))).FullName;
        try {
            TestWifi();
            TestLocal(dir);
            var client = new AirDows(false);
            try { client.CheckControls(); }
            finally { client.Cleanup(); }
            Console.WriteLine("PASS tray client startup and cleanup");
            var w = AirDows.Load();
            if (((CheckBox)w.FindName("KeepWifi")).IsChecked != true)
                throw new Exception("Wi-Fi protection must default to on");
            foreach (var name in "Status Detail Files Offer From Names Dot Local Choose Peers Toggle Scan Accept Decline Activity Send Startup Device Progress Scroll Inbox".Split(' '))
                if (w.FindName(name) == null) throw new Exception("Missing " + name);
            ((TextBlock)w.FindName("Detail")).Text="Native AirDrop may interrupt Wi-Fi. For 2.4 GHz or any adapter, use Safari on the same network.";
            ((Button)w.FindName("Scan")).IsEnabled=false;
            ((Button)w.FindName("Send")).IsEnabled=false;
            ((TextBlock)w.FindName("Device")).Text="WINDOWS-PC";
            ((TextBlock)w.FindName("Activity")).Text=@"Inbox  ·  Downloads\AirDows";
            var view = (FrameworkElement)w.Content;
            view.Measure(new Size(w.Width,w.Height)); view.Arrange(new Rect(0,0,w.Width,w.Height)); view.UpdateLayout();
            var image = new RenderTargetBitmap((int)w.Width,(int)w.Height,96,96,PixelFormats.Pbgra32);
            image.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AirDows-preview.png"))) png.Save(stream);
            Console.WriteLine("PASS window layout and controls");
            TestRadar(w, view);
            Console.WriteLine("Service detected: " + (Radio.InstalledEngine()!=null));
            int a = Port(), b = Port();
            while (b==a) b=Port();
            using (var first = new Endpoint(args[0],dir,"First",a,b))
            using (var second = new Endpoint(args[0],dir,"Second",b,a)) {
                first.Test(second,"hello 猫.bin",true);
                second.Test(first,"return file.bin",true);
                first.Test(second,"no.bin",false);
            }
            return 0;
        } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { Directory.Delete(dir,true); }
    }
}
