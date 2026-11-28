// SPDX-License-Identifier: GPL-2.0-only
// Modified by the AirDows project on 2026-12-25 for the Windows release.
using System;
using System.IO;
using System.IO.Pipes;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;
using Json = System.Collections.Generic.Dictionary<string,object>;

// Check the service's station interface, not the PC's overall connectivity.
// An unrelated Ethernet connection (or a VPN) must not count as Wi-Fi.
internal sealed class WifiGuard
{
    public bool Ready { get; private set; }
    DateTime deadline;
    readonly DateTime freshAfter;
    public WifiGuard(DateTime now) {
        deadline = now.AddSeconds(45);
        // The first event is a snapshot queued before the mode request.
        freshAfter = now.AddSeconds(3);
    }
    public static bool HasGateway(string stationId) {
        Guid requested;
        if (!Guid.TryParse(stationId, out requested)) return false;
        try {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                Guid actual;
                if (!Guid.TryParse(nic.Id,out actual) || actual != requested ||
                    nic.OperationalStatus != OperationalStatus.Up) continue;
                return nic.GetIPProperties().GatewayAddresses.Count != 0;
            }
        } catch (NetworkInformationException) { }
        return false;
    }
    // Only offer a one-session alternative when there is no active Wi-Fi link.
    // A wired gateway must never satisfy the concurrent Wi-Fi guard.
    public static bool CanOfferWiredMode() {
        try {
            bool wired = false;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return false;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet &&
                    nic.GetIPProperties().GatewayAddresses.Count > 0) wired = true;
            }
            return wired;
        } catch (NetworkInformationException) { return false; }
    }
    public string Check(Json state, DateTime now, bool gateway) {
        if (now < freshAfter) return null;
        string mode = state.Get("effectiveMode"), fallback = state.Get("concurrentFallback");
        if (state != null && !state.Yes("modeChanging")) {
            if (fallback == "24ghz-only" || fallback == "2.4ghz-only")
                return "No matching 5 GHz network was found. Connect Windows to 5 GHz Wi-Fi, then try again.";
            if (mode == "ondemand" || mode == "off" || fallback.Length > 0)
                return "This connection can’t run Wi-Fi and AirDrop together. Try another 5 GHz network.";
            if (mode == "concurrent" && state.Get("radio") == "on" &&
                state.Get("wifi") == "connected" && gateway) {
                Ready = true;
                deadline = now.AddSeconds(15);
                return null;
            }
        }
        if (now >= deadline)
            return Ready ? "The Wi-Fi link was lost. Reconnect in Windows before retrying." :
                "Wi-Fi didn’t reconnect. Join a compatible 5 GHz network in Windows, then retry.";
        return null;
    }
}

internal sealed class Radio : IDisposable
{
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint pid);

    readonly NamedPipeClientStream pipe = new NamedPipeClientStream(".", "airdows", PipeDirection.InOut,
        PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);
    readonly TaskCompletionSource<bool> quit = new TaskCompletionSource<bool>();
    readonly Action<Json> report;
    readonly SemaphoreSlim writes = new SemaphoreSlim(1);
    volatile bool live, closing, onDemand, protectWifi;
    BluetoothLEAdvertisementWatcher watcher;
    long lastWake;
    public Radio(Action<Json> notify) { report = notify; }

    public static string InstalledEngine() {
        using (var query = new ManagementObjectSearcher("SELECT PathName FROM Win32_Service WHERE Name='AirDowsService'"))
        using (var rows = query.Get()) {
            foreach (ManagementObject row in rows) {
                string cmd = Environment.ExpandEnvironmentVariables((string)row["PathName"]).Trim();
                int end = cmd.IndexOf("airdows-engine.exe", StringComparison.OrdinalIgnoreCase);
                if (end < 0) continue;
                string path = cmd.Substring(0, end + "airdows-engine.exe".Length).TrimStart('"');
                string bundled = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runtime","airdows-engine.exe");
#if DEVELOPMENT
                // Use only the installed AirDows service. No dev-folder executable
                // or arbitrary command supplied by a user becomes the backend.
                bundled = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "AirDows","runtime","airdows-engine.exe");
#endif
                if (String.Equals(bundled,path,StringComparison.OrdinalIgnoreCase) && File.Exists(bundled)) return bundled;
            }
        }
        return null;
    }
    bool IsService() {
        uint pid;
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out pid) || pid == 0) return false;
        using (var query = new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Service WHERE Name='AirDowsService'"))
        using (var rows = query.Get()) {
            foreach (ManagementObject row in rows) return (uint)row["ProcessId"] == pid;
        }
        return false;
    }
    public async Task Connect(bool keepWifi) {
        await Task.Run(delegate {
            pipe.Connect(4000);
            if (!IsService()) throw new IOException("Cannot verify the AirDows service.");
        });
        if (closing) return;
        live = true;
        protectWifi = keepWifi;
        // Select both modes explicitly before client-open can start the driver.
        // Otherwise a previous concurrent session can strand a wired PC waiting for Wi-Fi.
        await Command(new { @do="mode", mode=keepWifi ? "concurrent" : "ondemand" });
        await Command(new { @do="client-open" });
        await Command(new { @do="logs", on=false });
        await Command(new { @do="status" });
        Read();
    }
    async void Read() {
        try {
            var reader = new StreamReader(pipe, Wire.Utf8);
            while (live) {
                string line = await reader.ReadLineAsync();
                if (line == null) break;
                Json msg = Wire.Parse(line);
                if (msg.Get("event") == "client-quit") quit.TrySetResult(true);
                if (!closing && msg.Get("event") == "state") {
                    onDemand = msg.Get("effectiveMode") == "ondemand";
                    report(msg);
                }
            }
        } catch (IOException) { }
          catch (InvalidOperationException) { }
        finally {
            live = false;
            quit.TrySetResult(false);
            if (!closing) report(new Json {{"event","disconnected"}});
        }
    }
    async Task Command(object message) {
        if (!live) return;
        await writes.WaitAsync();
        try {
            if (!live) return;
            byte[] data = Wire.Utf8.GetBytes(Wire.Line(message));
            var write = pipe.WriteAsync(data, 0, data.Length);
            if (await Task.WhenAny(write, Task.Delay(2500)) != write) pipe.Dispose();
            await write;
        } catch (IOException) { pipe.Dispose(); }
          catch (InvalidOperationException) { pipe.Dispose(); }
        finally { writes.Release(); }
    }
    public async void Wake(bool ble) {
        if (!protectWifi) await Command(new { @do="wake", fromBle=ble, retry=!ble });
    }
    public async void RequestStatus() { await Command(new { @do="status" }); }
    public async void Touch() { await Command(new { @do="touch" }); }
    public async void Done() { await Command(new { @do="transfer-done" }); }

    // On-demand receive wakes only on an Apple AirDrop BLE advertisement.
    public bool Listen() {
        try {
            watcher = new BluetoothLEAdvertisementWatcher();
            watcher.ScanningMode = BluetoothLEScanningMode.Passive;
            watcher.Received += Nearby;
            watcher.Start();
            return watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started;
        } catch (Exception) { return false; }
    }
    void Nearby(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args) {
        if (closing || !live || !onDemand) return;
        foreach (var data in args.Advertisement.ManufacturerData) {
            if (data.CompanyId != 0x4c || data.Data.Length == 0) continue;
            using (var reader = DataReader.FromBuffer(data.Data)) {
                if (reader.ReadByte() != 5) continue;
            }
            long now = DateTime.UtcNow.Ticks;
            long prev = Interlocked.Read(ref lastWake);
            if (now-prev > TimeSpan.FromSeconds(15).Ticks &&
                Interlocked.CompareExchange(ref lastWake,now,prev) == prev && !closing) Wake(true);
            break;
        }
    }
    public async Task<bool> Release() {
        closing = true;
        bool acknowledged = false;
        if (live) {
            await Command(new { @do="client-quit" });
            if (await Task.WhenAny(quit.Task, Task.Delay(2500)) == quit.Task)
                acknowledged = await quit.Task;
        }
        Dispose();
        return acknowledged;
    }
    public void Dispose() {
        closing = true;
        live = false;
        if (watcher != null) {
            watcher.Received -= Nearby;
            try { watcher.Stop(); } catch (COMException) { }
            watcher = null;
        }
        pipe.Dispose();
    }
}
