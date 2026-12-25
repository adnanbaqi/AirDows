// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

// Short-lived HTTP session for trusted home networks. Opening a session never
// starts the radio service. The URL is a capability, kept out of the logs.
internal sealed class LocalShare : IDisposable {
    readonly TcpListener listener;
    readonly string prefix, host, inbox;
    readonly string[] files;
    readonly Func<string,bool> approve;
    readonly Action<string> status;
    readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
    volatile bool closed;
    int busy;
    public readonly string Url;
    public static IEnumerable<IPAddress> Addresses() {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up)
            .OrderByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)) {
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
            foreach (var a in nic.GetIPProperties().UnicastAddresses) {
                if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var ip = a.Address.GetAddressBytes();
                if (ip[0]==10 || (ip[0]==172 && ip[1]>=16 && ip[1]<=31) || (ip[0]==192 && ip[1]==168))
                    yield return a.Address;
            }
        }
    }
    public LocalShare(IPAddress addr, string[] selection, string folder, Func<string,bool> confirm, Action<string> update) {
        files = selection.ToArray();
        inbox = folder; approve = confirm; status = update;
        byte[] key = new byte[16];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(key);
        prefix = "/" + BitConverter.ToString(key).Replace("-","") + "/";
        listener = new TcpListener(addr,0);
        listener.Start(8);
        host = listener.LocalEndpoint.ToString();
        Url = "http://" + host + prefix;
        Task.Run((Action)Listen);
    }
    void Listen() {
        while (!closed) {
            TcpClient c;
            try { c = listener.AcceptTcpClient(); }
            catch (Exception e) { if (!closed) status(e.Message); return; }
            lock (clients) {
                if (closed || clients.Count >= 6) { c.Close(); continue; }
                clients.Add(c);
            }
            Task.Run(delegate {
                try {
                    c.ReceiveTimeout=15000; c.SendTimeout=30000;
                    Serve(c.GetStream(),((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString());
                } catch (Exception e) {
                    if (!closed && !(e is IOException)) status("Transfer interrupted. Please retry.");
                } finally { lock (clients) clients.Remove(c); c.Close(); }
            });
        }
    }
    static void Header(Stream s, int code, long len, string type, string extra) {
        string head = "HTTP/1.1 "+code+(code==200 ? " OK" : " Error")+"\r\nConnection: close\r\n"+
            "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n"+
            "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\n"+
            "Content-Type: "+type+"\r\nContent-Length: "+len+"\r\n"+extra+"\r\n";
        byte[] bytes=Encoding.ASCII.GetBytes(head); s.Write(bytes,0,bytes.Length);
    }
    static void Reply(Stream s, int code, string text) {
        byte[] body=Encoding.UTF8.GetBytes(text);
        Header(s,code,body.Length,"text/html; charset=utf-8","");
        s.Write(body,0,body.Length);
    }
    static string Page(string[] files) {
        var links=new StringBuilder();
        for (int i=0;i<files.Length;i++)
            links.Append("<a class='row' href='get/"+i+"'><span class='row-name'>"+WebUtility.HtmlEncode(Path.GetFileName(files[i]))+"</span><span class='row-act' aria-hidden='true'><svg width='18' height='18' viewBox='0 0 20 20' fill='none'><path d='M10 3v10m0 0l-4-4m4 4l4-4M4 16.5h12' stroke='currentColor' stroke-width='1.9' stroke-linecap='round' stroke-linejoin='round'/></svg></span></a>");
        return @"<!doctype html><html lang='en'><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1,viewport-fit=cover'>
<title>AirDows</title><style>
:root{--bg:#f2f2f7;--card:#ffffff;--card-edge:rgba(0,0,0,.06);--glass:rgba(255,255,255,.78);--glass-edge:rgba(255,255,255,.92);--hair:rgba(0,0,0,.12);--label:#000000;--label2:rgba(60,60,67,.6);--fill3:rgba(118,118,128,.12);--track:rgba(120,120,120,.2);--blue:#0088ff;--blue2:#0073e6;--green:#34c759}
@media(prefers-color-scheme:dark){:root{--bg:#000000;--card:#1c1c1e;--card-edge:rgba(255,255,255,.1);--glass:rgba(28,28,30,.72);--glass-edge:rgba(255,255,255,.16);--hair:rgba(255,255,255,.12);--label:#ffffff;--label2:rgba(235,235,245,.6);--fill3:rgba(118,118,128,.24);--track:rgba(120,120,120,.36);--blue:#0091ff;--blue2:#0079eb;--green:#30d158}}
*{box-sizing:border-box}
body{margin:0;min-height:100vh;min-height:100svh;background:radial-gradient(120% 55% at 50% -10%,rgba(0,136,255,.12),transparent 65%),var(--bg);color:var(--label);font:17px/1.3 -apple-system,BlinkMacSystemFont,'SF Pro Text','SF Pro Display',system-ui,sans-serif;-webkit-font-smoothing:antialiased}
main{max-width:440px;margin:0 auto;padding:max(28px,env(safe-area-inset-top)) 16px max(32px,env(safe-area-inset-bottom))}
.hero{display:flex;align-items:center;gap:14px;padding:6px 4px 8px}
.mark{width:48px;height:48px;border-radius:13px;flex:none;display:grid;place-items:center;color:#fff;background:linear-gradient(180deg,#229bff,var(--blue) 58%,var(--blue2));box-shadow:inset 0 1px 0 rgba(255,255,255,.45),0 6px 16px rgba(0,136,255,.26)}
.hero-text{min-width:0;flex:1}
.title-row{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
h1{margin:0;font-size:32px;line-height:1.15;letter-spacing:-.6px;font-weight:700}
.pill{font-size:12px;font-weight:600;color:var(--label);padding:4px 10px;border-radius:9999px;background:var(--glass);backdrop-filter:blur(18px) saturate(180%);-webkit-backdrop-filter:blur(18px) saturate(180%);box-shadow:inset 0 1px 0 var(--glass-edge),0 2px 8px rgba(0,0,0,.06);border:.5px solid var(--hair)}
.lead{margin:8px 4px 20px;font-size:15px;line-height:1.35;color:var(--label2)}
.sec-title{margin:0 16px 8px;font-size:17px;line-height:22px;font-weight:600;letter-spacing:-.2px}
.card{background:var(--card);border-radius:26px;padding:16px;margin-bottom:20px;box-shadow:0 4px 20px rgba(0,0,0,.04);border:.5px solid var(--card-edge)}
.list-card{padding:0;overflow:hidden}
.cta{display:flex;align-items:center;justify-content:center;gap:8px;width:100%;min-height:50px;padding:14px 20px;border-radius:9999px;background:linear-gradient(180deg,rgba(255,255,255,.2),rgba(255,255,255,0)),var(--blue);color:#fff;font-size:17px;font-weight:600;letter-spacing:-.2px;cursor:pointer;border:none;box-shadow:inset 0 1px 0 rgba(255,255,255,.42),0 8px 20px rgba(0,136,255,.26);transition:transform .14s ease,opacity .14s ease}
.cta:active{transform:scale(.98);opacity:.9}
.cta.busy{background:var(--fill3);color:var(--label2);box-shadow:none;pointer-events:none}
.bar-wrap{height:4px;border-radius:9999px;background:var(--track);overflow:hidden;margin:14px 2px 0;display:none}
.bar-wrap.on{display:block}
.bar{height:100%;width:0%;border-radius:9999px;background:var(--blue);transition:width .2s ease}
.status{margin:10px 4px 0;font-size:13px;line-height:18px;color:var(--label2);min-height:18px}
.row{display:flex;align-items:center;justify-content:space-between;gap:12px;min-height:52px;padding:14px 16px;color:var(--label);text-decoration:none;position:relative;transition:background-color .12s ease}
.row:active{background:var(--fill3)}
.row+.row::before{content:'';position:absolute;top:0;left:16px;right:16px;height:.5px;background:var(--hair)}
.row-name{font-size:17px;line-height:22px;overflow-wrap:anywhere}
.row-act{flex:none;width:30px;height:30px;border-radius:9999px;display:grid;place-items:center;background:var(--fill3);color:var(--blue)}
.foot{margin:0 16px;font-size:13px;line-height:18px;color:var(--label2)}
</style>
<main>
<header class='hero'>
<div class='mark' aria-hidden='true'><svg width='26' height='26' viewBox='0 0 46 46' fill='none'><path d='M10 17h24m-7-7l7 7-7 7M36 31H12m7-7l-7 7 7 7' stroke='white' stroke-width='3.2' stroke-linecap='round' stroke-linejoin='round'/></svg></div>
<div class='hero-text'><div class='title-row'><h1>AirDows</h1><span class='pill'>Wi-Fi Transfer</span></div></div>
</header>
<p class='lead'>Keep this page open and approve each transfer on your PC.</p>
<h2 class='sec-title'>Send to Windows</h2>
<section class='card'>
<label id='cta' class='cta'>Choose files<input id='pick' type='file' hidden multiple></label>
<div id='barWrap' class='bar-wrap'><div id='bar' class='bar'></div></div>
<p role='status' id='msg' class='status'>Select one or more files from your device.</p>
</section>"+
            (links.Length==0 ? "" : "<h2 class='sec-title'>Download from Windows</h2><section class='card list-card'>"+links+"</section>")+
            @"<p class='foot'>Use only on trusted Wi-Fi. This local connection is unencrypted.</p>
</main>
<script>const pick=document.getElementById('pick'),cta=document.getElementById('cta'),msg=document.getElementById('msg'),wrap=document.getElementById('barWrap'),bar=document.getElementById('bar');let hideTimer=0;
pick.onchange=async()=>{const total=pick.files.length;if(!total)return;clearTimeout(hideTimer);pick.disabled=true;cta.classList.add('busy');wrap.classList.add('on');bar.style.width='6%';let n=0;try{for(const file of pick.files){
msg.textContent='Sending '+file.name+' ('+(n+1)+' of '+total+')…';const r=await fetch('put/'+encodeURIComponent(file.name),{method:'PUT',body:file});
if(!r.ok)throw Error();n++;bar.style.width=Math.round((n/total)*100)+'%';}msg.textContent=n+' file(s) sent.'}catch(e){msg.textContent='Transfer stopped after '+n+' file(s). Check your PC.'}
finally{pick.disabled=false;pick.value='';cta.classList.remove('busy');hideTimer=setTimeout(()=>{if(!pick.disabled)wrap.classList.remove('on');},1400);}};</script></html>";
    }
    void Serve(NetworkStream s,string peer) {
        byte[] buf=new byte[16384];
        int n=0;
        var start=DateTime.UtcNow;
        do {
            if (closed || n==buf.Length || (DateTime.UtcNow-start).TotalSeconds>15) return;
            int next=s.ReadByte(); if(next<0) return;
            buf[n++]=(byte)next;
        } while(n<4 || buf[n-4]!=13 || buf[n-3]!=10 || buf[n-2]!=13 || buf[n-1]!=10);
        var lines=Encoding.ASCII.GetString(buf,0,n-4).Split(new[]{"\r\n"},StringSplitOptions.None);
        var req=lines[0].Split(' ');
        var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in lines.Skip(1)) {
            int sep=line.IndexOf(':'); if(sep<=0) return;
            var key=line.Substring(0,sep).Trim(); if(headers.ContainsKey(key))return;
            headers.Add(key,line.Substring(sep+1).Trim());
        }
        string value;
        if(req.Length!=3 || !headers.TryGetValue("Host",out value) || value!=host ||
            !req[1].StartsWith(prefix,StringComparison.Ordinal) || headers.ContainsKey("Transfer-Encoding") ||
            (headers.TryGetValue("Origin",out value) && value!="http://"+host)) {
            Reply(s,404,"Unknown link."); return;
        }
        var path=req[1].Substring(prefix.Length);
        if(req[0]=="GET" && path=="") { Reply(s,200,Page(files)); return; }
        if(Interlocked.Exchange(ref busy,1)!=0) { Reply(s,409,"Finish the current transfer first."); return; }
        try {
            int index;
            if(req[0]=="GET" && path.StartsWith("get/") && int.TryParse(path.Substring(4),out index) && index>=0 && index<files.Length) {
                string name=Path.GetFileName(files[index]);
                if (!approve("Send "+name+" to "+peer+"?") || closed) { Reply(s,403,"Declined."); return; }
                using(var input=File.OpenRead(files[index])) {
                    Header(s,200,input.Length,"application/octet-stream","Content-Disposition: attachment; filename*=UTF-8''"+Uri.EscapeDataString(name)+"\r\n");
                    input.CopyTo(s);
                }
                status("Sent "+name); return;
            }
            long size;
            if(req[0]!="PUT" || !path.StartsWith("put/") || !headers.TryGetValue("Content-Length",out value)
                || !long.TryParse(value,out size) || size<0 || size>8L*1024*1024*1024) { Reply(s,400,"Invalid request or file exceeds 8 GB."); return; }
            var filename=Uri.UnescapeDataString(path.Substring(4));
            if(filename.Length==0 || filename.Length>150 || filename!=filename.Trim() || filename.EndsWith(".") ||
                filename.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                Regex.IsMatch(filename,@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|$)|[\p{Cf}\p{Cc}]|\.(lnk|url|scf|library-ms|search-ms|desktop)$", RegexOptions.IgnoreCase)
                || filename.Equals("desktop.ini",StringComparison.OrdinalIgnoreCase)) { Reply(s,400,"Invalid filename."); return; }
            if(!approve("Receive "+filename+" ("+size.ToString("N0")+" bytes) from "+peer+"?") || closed) { Reply(s,403,"Declined."); return; }
            if(headers.TryGetValue("Expect",out value) && value=="100-continue") {
                var ok=Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"); s.Write(ok,0,ok.Length);
            }
            Directory.CreateDirectory(inbox);
            if ((File.GetAttributes(inbox)&FileAttributes.ReparsePoint)!=0) throw new IOException();
            string tmp=Path.Combine(inbox,Guid.NewGuid().ToString("N")+".partial");
            try {
                using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    while(size>0) {
                        int count=s.Read(buf,0,(int)Math.Min(size,buf.Length));
                        if(count<=0 || closed) throw new EndOfStreamException();
                        output.Write(buf,0,count); size-=count;
                    }
                }
                if (closed) return;
                string dest=Path.Combine(inbox,filename);
                for(int i=1;File.Exists(dest) || Directory.Exists(dest);i++)
                    dest=Path.Combine(inbox,Path.GetFileNameWithoutExtension(filename)+" ("+i+")"+Path.GetExtension(filename));
                File.Move(tmp,dest);
                status("Received "+Path.GetFileName(dest)); Reply(s,200,"Saved.");
            } finally { if(File.Exists(tmp))File.Delete(tmp); }
        } catch(IOException) {
            if(!closed) { status("Transfer interrupted. Check the file and available space."); Reply(s,500,"Transfer interrupted."); }
        } finally { Interlocked.Exchange(ref busy,0); }
    }
    public void Dispose() {
        closed=true; listener.Stop();
        lock(clients) foreach(var c in clients)c.Close();
    }
}
