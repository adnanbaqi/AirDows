// SPDX-License-Identifier: GPL-2.0-only
// Modified by the AirDows project on 2026-12-25 for the Windows release.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string,object>;

internal static class Wire
{
    public static readonly Encoding Utf8 = new UTF8Encoding(false);
    public static string Get(this Json obj, string key) {
        object value;
        return obj != null && obj.TryGetValue(key, out value) && value != null ? value.ToString() : "";
    }
    public static bool Yes(this Json obj, string key) {
        object value;
        return obj.TryGetValue(key, out value) && true.Equals(value);
    }
    public static object[] List(this Json obj, string key) {
        object value;
        return obj.TryGetValue(key, out value) ? value as object[] ?? new object[0] : new object[0];
    }
    public static Json Parse(string line) {
        try { return new JavaScriptSerializer { MaxJsonLength = 16777216 }.DeserializeObject(line) as Json; }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
    }
    public static string Line(object data) { return new JavaScriptSerializer().Serialize(data) + "\n"; }
    public static string Quote(string s) {
        if (s.Contains("\"") || s.EndsWith("\\")) throw new ArgumentException("Invalid path or name");
        return "\"" + s + "\"";
    }
}

// Only this class knows the line-delimited JSON protocol of the Rust child.
internal sealed class Engine : IDisposable
{
    readonly Process child;
    readonly object gate = new object();
    bool closed;
    public Engine(string exe, string name, string folder, string keys, Action<Json> emit, string testArgs = "") {
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(keys);
        var info = new ProcessStartInfo(exe, "airdrop --name " + Wire.Quote(name) + " --outdir " +
            Wire.Quote(folder) + " --keys " + Wire.Quote(keys) + " --max-receive-percent 50 " + testArgs) {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true,
            RedirectStandardOutput = true, StandardOutputEncoding = Wire.Utf8,
            WorkingDirectory = Path.GetDirectoryName(exe)
        };
        info.EnvironmentVariables.Remove("AIRDOWS_IDENTITY");
        info.EnvironmentVariables["AIRDOWS_MEDIA_MODE"] = "original";
        child = new Process { StartInfo = info };
        child.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) {
            if (e.Data == null) { emit(new Json {{"event","exit"}}); return; }
            var msg = Wire.Parse(e.Data);
            if (msg != null) emit(msg);
        };
        child.Start();
        child.BeginOutputReadLine();
    }
    bool Write(object command) {
        var bytes = Wire.Utf8.GetBytes(Wire.Line(command));
        lock (gate) {
            if (closed) return false;
            try {
                child.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                child.StandardInput.BaseStream.Flush();
                return true;
            } catch (IOException) { return false; }
              catch (InvalidOperationException) { return false; }
        }
    }
    public bool Look(bool on) { return Write(new { @do="look", on }); }
    public bool Send(string id, string target, string[] files) {
        return target.Length > 0 && files.Length > 0 && Write(new { @do="send", id, peer=target, files });
    }
    public bool Answer(string id, bool accept) { return Write(new { @do="answer", id, accept }); }
    public bool Cancel(string id) { return Write(new { @do="cancel", id }); }
    public void Dispose() {
        lock (gate) {
            if (closed) return;
            Write(new { @do="quit" });
            closed = true;
            try {
                child.StandardInput.Close();
                if (!child.WaitForExit(3500)) child.Kill();
            } catch (InvalidOperationException) { }
              catch (IOException) { }
            finally { child.Dispose(); }
        }
    }
}
