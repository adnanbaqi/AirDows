// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Reflection;

internal sealed partial class AirDows {
    // Keep the MIT QR encoder inside the desktop executable.
    static AirDows() {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args) {
            if (new AssemblyName(args.Name).Name!="QRCoder") return null;
            using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("QRCoder.dll"))
            using(var bytes=new MemoryStream()) { input.CopyTo(bytes); return Assembly.Load(bytes.ToArray()); }
        };
    }
    internal static BitmapImage Code(string url) {
        using(var generator=new QRCoder.QRCodeGenerator())
        using(var data=generator.CreateQrCode(url,QRCoder.QRCodeGenerator.ECCLevel.M))
        using(var qr=new QRCoder.PngByteQRCode(data))
        using(var bytes=new MemoryStream(qr.GetGraphic(8))) {
            var image=new BitmapImage();
            image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad; image.StreamSource=bytes;
            image.EndInit(); image.Freeze(); return image;
        }
    }
    void ShareLocal() {
        if(radio!=null || working || quitting) return;
        try {
            var addresses=LocalShare.Addresses().Distinct().ToArray();
            if(addresses.Length==0) { activity.Text="No private IPv4 address found. Connect to a home Wi-Fi or Ethernet network and try again."; return; }
            ShowWifiDialog(addresses);
        } catch(Exception e) { activity.Text=e.Message; }
    }
    void ShowWifiDialog(System.Net.IPAddress[] addresses) {
        var modal=new Window {
            Owner=window, Title="AirDows", Width=348, SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height, WindowStartupLocation=WindowStartupLocation.Manual,
            WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
            ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false, FontFamily=window.FontFamily
        };

        // Keep the larger QR panel inside the usable desktop, even at high DPI.
        modal.SizeChanged += delegate {
            var area = SystemParameters.WorkArea;
            modal.Left = Math.Max(area.Left, Math.Min(window.Left, area.Right - modal.ActualWidth));
            modal.Top = Math.Max(area.Top, Math.Min(window.Top + window.ActualHeight - modal.ActualHeight,
                area.Bottom - modal.ActualHeight));
        };
        var rootStack=new StackPanel();
        var shell=new Border {
            CornerRadius=new CornerRadius(21),
            Background=(Brush)window.FindResource("Shell"),
            BorderBrush=(Brush)window.FindResource("Rim"),
            BorderThickness=new Thickness(1), Child=rootStack
        };

        var header=new Grid { Background=Brushes.Transparent, Margin=new Thickness(15,0,14,0), Height=50 };
        header.MouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e) {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) modal.DragMove();
        };
        header.Children.Add(new TextBlock {
            Text="Share over Wi-Fi", FontSize=17, FontWeight=FontWeights.Bold,
            Foreground=Brushes.White, VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,44,0)
        });
        var closeIcon=new System.Windows.Shapes.Path {
            Data=Geometry.Parse("M2 2L12 12M12 2L2 12"),
            Stroke=Brushes.White, StrokeThickness=1.9,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
            Width=12, Height=12, Stretch=Stretch.Uniform
        };
        var closeBtn=new Button {
            Style=(Style)window.FindResource("GlassCircleButton"),
            Content=closeIcon, ToolTip="Close", IsCancel=true,
            HorizontalAlignment=HorizontalAlignment.Right, VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0)
        };
        closeBtn.Click += delegate { modal.Close(); };
        header.Children.Add(closeBtn);
        rootStack.Children.Add(header);

        var stack=new StackPanel { Margin=new Thickness(14,0,14,14) };
        rootStack.Children.Add(new ScrollViewer {
            Content=stack, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            MaxHeight=Math.Max(120, SystemParameters.WorkArea.Height - 54)
        });

        var info=new TextBlock {
            TextWrapping=TextWrapping.Wrap, Margin=new Thickness(2,0,2,9), FontSize=12, LineHeight=16,
            Foreground=(Brush)window.FindResource("LabelSecondary"),
            Text="Scan with Camera or open the link in Safari. Use a trusted network. Transfers are unencrypted."
        };
        stack.Children.Add(info);

        var pick=new ComboBox {
            ItemsSource=addresses, SelectedIndex=0, Height=34,
            Style=(Style)window.FindResource(typeof(ComboBox))
        };
        var pickCard=new Border {
            Style=(Style)window.FindResource("Group"),
            Margin=new Thickness(0,0,0,9),
            Visibility=addresses.Length>1 ? Visibility.Visible : Visibility.Collapsed,
            Child=pick
        };
        stack.Children.Add(pickCard);

        var image=new Image { Height=164, Width=164, HorizontalAlignment=HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
        var qrWrap=new Border {
            Background=Brushes.White, CornerRadius=new CornerRadius(12),
            Padding=new Thickness(2), HorizontalAlignment=HorizontalAlignment.Center,
            Child=image
        };
        var hint=new TextBlock {
            TextWrapping=TextWrapping.Wrap, FontSize=12, LineHeight=16,
            TextAlignment=TextAlignment.Center, Foreground=Brushes.White,
            Margin=new Thickness(3,7,3,0),
            Text=files.Length==0 ? "Ready to receive. To send, choose files first." :
            "Ready to receive and share "+files.Length+" selected file(s). Anyone with the link can see their names. Approve each transfer here."
        };
        var qrStack=new StackPanel();
        qrStack.Children.Add(qrWrap);
        qrStack.Children.Add(hint);
        var qrCard=new Border {
            Style=(Style)window.FindResource("Group"),
            Padding=new Thickness(10),
            Child=qrStack
        };
        stack.Children.Add(qrCard);

        var note=new TextBlock {
            FontSize=12.5, LineHeight=18, TextAlignment=TextAlignment.Center, TextWrapping=TextWrapping.Wrap,
            Foreground=(Brush)window.FindResource("LabelSecondary"),
            Margin=new Thickness(4,8,4,9), Text="The link expires in 10 minutes."
        };
        stack.Children.Add(note);

        var copy=new Button { Content="Copy link", Style=(Style)window.FindResource("Primary"), Margin=new Thickness(0,0,4,0) };
        var stop=new Button { Content="Stop Sharing", Style=(Style)window.FindResource(typeof(Button)), Margin=new Thickness(4,0,0,0) };
        var actions=new System.Windows.Controls.Primitives.UniformGrid { Columns=2 };
        actions.Children.Add(copy);
        actions.Children.Add(stop);
        stack.Children.Add(actions);
        modal.Content=shell;

        LocalShare session=null;
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMinutes(10)};
        EventHandler start=delegate {
            if(session!=null)session.Dispose();
            session=null; image.Source=null; copy.IsEnabled=false;
            try {
                LocalShare current=null;
                current=new LocalShare((System.Net.IPAddress)pick.SelectedItem,files,Inbox,
                    question=>modal.Dispatcher.Invoke(new Func<bool>(()=>modal.IsVisible && session==current &&
                        Confirm(modal,"Wi-Fi transfer",question,"Allow",false) && session==current)),
                    msg=>modal.Dispatcher.BeginInvoke(new Action(delegate { if(session==current)note.Text=msg; })));
                session=current;
                image.Source=Code(current.Url); copy.IsEnabled=true;
                note.Text="The link expires in 10 minutes.";
                timer.Stop();timer.Start();
            } catch(Exception ex) { if(session!=null)session.Dispose(); session=null; note.Text=ex.Message; }
        };
        timer.Tick+=delegate { modal.Close(); };
        pick.SelectionChanged+=delegate { start(null,EventArgs.Empty); };
        copy.Click+=delegate {
            try { Clipboard.SetText(session.Url); note.Text="Link copied. Keep this window open."; }
            catch(Exception) { note.Text="Could not copy. Try again."; }
        };
        stop.Click+=delegate { modal.Close(); };
        try { start(null,EventArgs.Empty); modal.ShowDialog(); }
        finally { timer.Stop(); if(session!=null)session.Dispose(); session=null; }
    }
}
