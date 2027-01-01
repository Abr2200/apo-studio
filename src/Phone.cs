using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace ApoStudio
{
    /// A small web page for a phone on the same Wi-Fi, with buttons for sounds, music and app mutes. Off until it is switched on, and off again after a restart.
    /// A phone must send the PIN shown on the PC. Only addresses inside a home network are answered.
    public class Phone : IDisposable
    {
        public const int First = 8377, Tries = 5, MaxHead = 8192, MaxBody = 512; TcpListener l; readonly object gate = new object(); readonly HashSet<string> tokens = new HashSet<string>(); int wrong; volatile bool stop;
        public string Pin { get; private set; } public int Port { get; private set; } public bool On { get { return l != null; } } public bool Locked { get { return wrong >= Tries; } } public int Phones { get { lock (gate) return tokens.Count; } } public event Action Changed; readonly Func<string> list; readonly Func<string, bool> press; readonly Func<string[]> colors;
        /// Phones that were let in before, kept as hashes only. Null = forget phones when the remote goes off.
        /// The picture of a sound, or null.
        public Func<string, byte[]> Pic = id => null;
        public Func<List<string>> Known = () => null; public Action<string> Keep = h => { };
        public static string Hash(string t) { using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.ASCII.GetBytes(t))).Replace("-", ""); }
        /// list gives the buttons as JSON; press runs one of them and says whether it was allowed.
        public Phone(Func<string> list, Func<string, bool> press, Func<string[]> colors) { this.list = list; this.press = press; this.colors = colors; }
        static byte[] Random(int n) { byte[] b = new byte[n]; using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
        public void Start(bool onlyHere)
        {
            Dispose(); stop = false; wrong = 0; lock (gate) tokens.Clear(); Pin = (BitConverter.ToUInt32(Random(4), 0) % 1000000).ToString("000000"); for (int p = First; ; p++) try { TcpListener t = new TcpListener(onlyHere ? IPAddress.Loopback : IPAddress.Any, p); t.Server.ExclusiveAddressUse = true; t.Start(20); l = t; Port = p; break; } catch (SocketException) { if (p >= First + 20) throw; }
            TcpListener mine = l; Thread th = new Thread(() => { while (!stop) { TcpClient c; try { c = mine.AcceptTcpClient(); } catch (SocketException) { if (mine != l || stop) return; Thread.Sleep(50); continue; } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; } string from; try { from = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(); } catch (Exception) { c.Close(); continue; } if (!Enter(from)) { c.Close(); continue; } /* not a pool thread: a slow phone must not hold up the rest of the app */ new Thread(() => { try { Serve(c); } catch (Exception) { } finally { Exit(from); c.Close(); } }) { IsBackground = true }.Start(); } }); th.IsBackground = true; th.Start(); Ping();
        }
        readonly Dictionary<string, int> open = new Dictionary<string, int>();
        /// At most 16 connections, and 8 from one device, so a single one cannot lock every phone out.
        bool Enter(string from) { lock (open) { int n; open.TryGetValue(from, out n); if (n >= 8 || open.Values.Sum() >= 16) return false; open[from] = n + 1; return true; } }
        void Exit(string from) { lock (open) { if (--open[from] <= 0) open.Remove(from); } }
        public void Dispose() { stop = true; TcpListener t = l; l = null; if (t != null) { t.Stop(); Ping(); } }
        /// Every phone has to type the PIN again.
        public void Drop() { lock (gate) tokens.Clear(); Ping(); }
        void Ping() { Action c = Changed; if (c != null) c(); }
        /// Home network, or this PC itself.
        public static bool Near(IPAddress a) { if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4(); if (IPAddress.IsLoopback(a)) return true; byte[] b = a.GetAddressBytes(); return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254)); }
        /// This PC's address on the network that leads to the router.
        public static string Address() { try { foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback)) { IPInterfaceProperties p = n.GetIPProperties(); if (!p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))) continue; UnicastIPAddressInformation a = p.UnicastAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && Near(x.Address)); if (a != null) return a.Address.ToString(); } } catch (NetworkInformationException) { } return null; }
        static bool Same(string a, string b) { if (a == null || b == null || a.Length != b.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }

        void Serve(TcpClient c)
        {
            c.ReceiveTimeout = c.SendTimeout = 4000; if (!Near(((IPEndPoint)c.Client.RemoteEndPoint).Address)) return; NetworkStream s = c.GetStream(); DateTime end = DateTime.UtcNow.AddSeconds(6); byte[] b = new byte[MaxHead]; int n = 0, head = -1; while (head < 0) { if (n == b.Length || DateTime.UtcNow > end) return; int k = s.Read(b, n, b.Length - n); if (k == 0) return; n += k; for (int i = Math.Max(3, n - k); i < n; i++) if (b[i] == 10 && b[i - 1] == 13 && b[i - 2] == 10 && b[i - 3] == 13) { head = i + 1; break; } }
            string[] lines = Encoding.ASCII.GetString(b, 0, head).Split(new[] { "\r\n" }, StringSplitOptions.None), r = lines[0].Split(' '); if (r.Length != 3) { Send(s, 400, "text/plain", ""); return; } Dictionary<string, string> h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (string x in lines.Skip(1)) { int i = x.IndexOf(':'); if (i > 0) h[x.Substring(0, i)] = x.Substring(i + 1).Trim(); }
            // Only a plain address is a valid host name here, so another website cannot point its own name at this PC.
            string host; h.TryGetValue("Host", out host); IPAddress ip; if (host == null || !IPAddress.TryParse(host.Split(':')[0], out ip) || !ip.Equals(((IPEndPoint)c.Client.LocalEndPoint).Address)) { Send(s, 403, "text/plain", ""); return; }
            string from; if (h.TryGetValue("Origin", out from) && from != "http://" + host) { Send(s, 403, "text/plain", ""); return; } // a page from somewhere else
            string body = ""; if (r[0] == "POST") { string cl; int len; if (!h.TryGetValue("Content-Length", out cl) || !int.TryParse(cl, out len) || len < 0 || len > MaxBody) { Send(s, 413, "text/plain", ""); return; } byte[] d = new byte[len]; int have = Math.Min(len, n - head); Buffer.BlockCopy(b, head, d, 0, have); while (have < len) { if (DateTime.UtcNow > end) return; int k = s.Read(d, have, len - have); if (k == 0) return; have += k; } body = Encoding.UTF8.GetString(d); }
            string at = r[0] + " " + r[1]; if (at == "GET /") { Send(s, 200, "text/html; charset=utf-8", Html()); return; } if (at == "POST /pin") { Unlock(s, body.Trim()); return; } string tok; h.TryGetValue("X-Token", out tok); bool ok; lock (gate) ok = tok != null && tokens.Any(t => Same(t, tok)); if (!ok && tok != null && tok.Length == 48) { List<string> old = Known(); string mine = Hash(tok); if (old != null && old.Any(x => Same(x, mine))) { lock (gate) { if (tokens.Count >= 20) tokens.Clear(); tokens.Add(tok); } ok = true; Ping(); } } if (!ok) { Send(s, 401, "text/plain", ""); return; }
            if (at.StartsWith("GET /pic/")) { byte[] pic = Pic(r[1].Substring(5)); if (pic == null) Send(s, 404, "text/plain", ""); else Send(s, 200, "image/png", pic); return; }
            if (at == "GET /list") Send(s, 200, "application/json", list()); else if (at == "POST /do") Send(s, press(body) ? 200 : 404, "application/json", "{}"); else Send(s, 404, "text/plain", "");
        }
        void Unlock(NetworkStream s, string pin)
        {
            string t = null; lock (gate) { if (Locked) { } else if (Same(pin, Pin)) { wrong = 0; t = BitConverter.ToString(Random(24)).Replace("-", ""); if (tokens.Count >= 20) tokens.Clear(); tokens.Add(t); } else wrong++; } if (t != null && Known() != null) Keep(Hash(t)); Send(s, t != null ? 200 : Locked ? 423 : 401, "text/plain", t ?? ""); Ping(); if (t == null) Thread.Sleep(300);
        }
        static void Send(NetworkStream s, int code, string type, string body) { Send(s, code, type, Encoding.UTF8.GetBytes(body)); }
        static void Send(NetworkStream s, int code, string type, byte[] b)
        {
            byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + (code == 200 ? " OK" : " No") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + b.Length + "\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src blob:; frame-ancestors 'none'\r\n\r\n"); s.Write(h, 0, h.Length); s.Write(b, 0, b.Length); s.Flush();
        }
        string Html() { string[] c = colors(); return Page.Replace("@bg", c[0]).Replace("@panel", c[1]).Replace("@text", c[2]).Replace("@muted", c[3]).Replace("@accent", c[4]).Replace("@on", c[5]).Replace("@btn", c[6]).Replace("@line", c[7]); }
        const string Page = @"<!DOCTYPE html><html lang=en><head><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>APO Studio remote</title><style>
*{box-sizing:border-box;margin:0}body{background:@bg;color:@text;font:16px 'Segoe UI',system-ui,sans-serif;padding:16px 14px 90px;max-width:760px;margin:auto}h1{font-size:19px;margin-bottom:14px}h2{font-size:14px;color:@muted;margin:20px 0 8px;font-weight:600}
.g{display:grid;grid-template-columns:repeat(auto-fill,minmax(140px,1fr));gap:9px}button{font:inherit;color:@text;background:@btn;border:1px solid @line;border-radius:7px;min-height:58px;padding:8px 10px;overflow-wrap:anywhere;touch-action:manipulation}button:active,button.on{background:@accent!important;color:@on!important}button.p{display:flex;align-items:center;gap:10px;text-align:left}button.p img{width:42px;height:42px;border-radius:6px;flex:none;object-fit:cover}#app{display:block;margin:10px 0;color:@accent}#bar button.x{background:#B3261E;color:#fff}button:focus-visible,input:focus-visible{outline:3px solid @accent;outline-offset:2px}
#bar{position:fixed;left:0;right:0;bottom:0;background:@panel;border-top:1px solid @line;padding:10px 14px;display:flex;gap:9px}#bar button{flex:1;min-height:50px}form{display:flex;gap:9px;margin:14px 0}input{font:inherit;font-size:22px;letter-spacing:4px;width:170px;padding:10px;background:@panel;color:@text;border:1px solid @line;border-radius:7px}#say{color:@muted;min-height:22px}.s{display:flex;align-items:center;gap:12px;min-height:50px}.s span{width:38%;overflow-wrap:anywhere}.s input{flex:1;width:auto;min-width:0;padding:0;border:0;background:none;height:44px;accent-color:@accent}[hidden]{display:none!important}</style></head><body>
<h1>APO Studio remote</h1><div id=lock><p>Type the PIN shown on your PC.</p><form id=f><input id=pin inputmode=numeric maxlength=6 autocomplete=off aria-label=PIN><button>Connect</button></form></div><a id=app hidden>Open in the APO Studio app</a><p id=say role=status></p><div id=all hidden></div><div id=bar hidden></div><script>
var t=localStorage.getItem('t')||'',$=function(i){return document.getElementById(i)};function say(s){$('say').textContent=s}
function call(m,u,b){return fetch(u,{method:m,body:b,headers:{'X-Token':t}}).then(function(r){if(r.status==401){t='';localStorage.removeItem('t');show(false);throw 0}return r})}
function show(on){$('lock').hidden=on;$('all').hidden=$('bar').hidden=!on}
function btn(p,b){var e=document.createElement('button');e.textContent=b.n;if(b.on)e.className='on';if(b.i=='panic')e.className='x';if(b.c){e.style.background=b.c;e.style.color=b.k?'#000':'#fff'}if(b.p){e.className+=' p';var m=document.createElement('img');m.alt='';pic(b.i.slice(5),b.p,m);e.insertBefore(m,e.firstChild)}e.onclick=function(){call('POST','/do',b.i).then(function(r){say(r.ok?'':'That is no longer there.');setTimeout(load,250)}).catch(lost)};p.appendChild(e)}
var pics={};function pic(id,v,m){if(pics[v]){m.src=pics[v];return}call('GET','/pic/'+id).then(function(r){if(!r.ok)throw 0;return r.blob()}).then(function(x){pics[v]=URL.createObjectURL(x);m.src=pics[v]}).catch(function(){m.hidden=true})}
var held=0;function bar(p,q){var l=document.createElement('label'),n=document.createElement('span'),r=document.createElement('input'),w=0;l.className='s';n.textContent=q.n;r.type='range';r.min=0;r.max=q.m||100;r.value=q.v;function go(){w=0;call('POST','/do',q.i+'='+r.value).catch(lost)}r.oninput=function(){held=Date.now();if(!w)w=setTimeout(go,120)};l.appendChild(n);l.appendChild(r);p.appendChild(l)}
function lost(){if(t)say('Your PC does not answer. Is the phone remote still on?')}
var last='';function load(){if(!t||document.hidden||Date.now()-held<1500)return;call('GET','/list').then(function(r){return r.text()}).then(function(x){show(true);if($('say').textContent.indexOf('Your PC')==0)say('');if(x==last||Date.now()-held<1500)return;last=x;var d=JSON.parse(x),a=$('all'),b=$('bar');a.textContent='';b.textContent='';d.groups.forEach(function(g){if(!g.b.length)return;var h=document.createElement('h2');h.textContent=g.n;a.appendChild(h);var k=document.createElement('div');k.className='g';g.b.forEach(function(q){btn(k,q)});a.appendChild(k)});if(d.vol&&d.vol.length){var h=document.createElement('h2');h.textContent='Volume';a.appendChild(h);d.vol.forEach(function(q){bar(a,q)})}d.bar.forEach(function(q){btn(b,q)})}).catch(lost)}
function pin(v){fetch('/pin',{method:'POST',body:v}).then(function(r){return r.text().then(function(x){if(r.ok){t=x;localStorage.setItem('t',t);$('pin').value='';say('');last='';load()}else say(r.status==423?'Too many wrong tries. Turn the remote off and on again on your PC.':'That PIN is not right.')})}).catch(function(){say('Your PC does not answer.')})}
$('f').onsubmit=function(e){e.preventDefault();pin($('pin').value)};
var q=/^#(\d{6})$/.exec(location.hash);if(q){history.replaceState(null,'','/');if(/Android/.test(navigator.userAgent)){$('app').href='apostudio://'+location.host+'/#'+q[1];$('app').hidden=false}}
show(false);if(q&&!t)pin(q[1]);else load();setInterval(load,2500);document.addEventListener('visibilitychange',load)</script></body></html>";
    }

    public partial class MainWindow
    {
        public Phone Remote;
        Phone MakeRemote()
        {
            Func<Func<object>, object> ui = f => { object r = null; Dispatcher.Invoke((Action)(() => r = f()), TimeSpan.FromSeconds(3)); return r; };
            Phone p = new Phone(() => (string)ui(() => RemoteList()) ?? "{}", id => { object r = ui(() => RemotePress(id)); return r is bool && (bool)r; }, () => (string[])ui(() => { Func<string, string, string> c = (h, d) => Theming.Hex(Theming.Col(h, Theming.Col(d, System.Windows.Media.Colors.Black))); ThemeData t = S.Theme; return new[] { c(t.Bg, "#202020"), c(t.Panel, "#2A2A2A"), c(t.Text, "#F2F2F2"), c(t.Muted, "#A0A0A0"), c(t.Accent, "#4CC2FF"), Theming.Lum(Theming.Col(t.Accent, System.Windows.Media.Colors.White)) > 0.55 ? "#000000" : "#FFFFFF", c(t.Button, "#484848"), c(t.Border, "#5A5A5A") }; }) ?? new[] { "#202020", "#2A2A2A", "#F2F2F2", "#A0A0A0", "#4CC2FF", "#000000", "#484848", "#5A5A5A" });
            p.Changed += () => Dispatcher.BeginInvoke((Action)(() => { if (phoneShow != null) phoneShow(); })); p.Pic = id => (byte[])ui(() => BoardTab().PictureOf(id)); p.Known = () => S.PhoneKeep ? S.PhoneKeys : null; p.Keep = h => Dispatcher.BeginInvoke((Action)(() => { S.PhoneKeys = S.PhoneKeys.Where(x => x != h).Concat(new[] { h }).Skip(Math.Max(0, S.PhoneKeys.Count - 19)).ToList(); SaveSettings(); })); return p;
        }
        /// Turned on with the app when the user chose that.
        public void RemoteAuto() { if (!S.PhoneKeep) return; Remote = Remote ?? MakeRemote(); try { Remote.Start(Env.TestConfig); } catch (SocketException) { } }
        double fakePc = 50;
        double PcVolume(double? set) { if (Env.TestConfig) return set != null ? fakePc = set.Value : fakePc; try { FreshDevices(); AudioDevice d = Devices.FirstOrDefault(x => !x.Input && x.Default); if (d == null) return -1; Endpoint e = Audio.Open(d); if (set != null) e.Volume = (float)(set.Value / 100); return e.Volume * 100; } catch (System.Runtime.InteropServices.COMException) { return -1; } }
        /// How far a volume goes on the phone, in percent. The same as on the PC.
        static int VolTop(string k) { return k == "board" || k == "songs" || k.StartsWith("mic:") ? 300 : k == "me" ? 200 : 100; }
        bool RemoteVolume(string id)
        {
            int e = id.LastIndexOf('='); double v; if (e < 0 || !double.TryParse(id.Substring(e + 1), System.Globalization.NumberStyles.Float, Num.C, out v) || !(v >= 0)) return false; string k = id.Substring(4, e - 4); if (v > VolTop(k)) return false;
            if (k == "pc") return PcVolume(v) >= 0; if (k == "board") { S.BoardVol = v; SaveSettings(); return true; } if (k == "songs") { S.SongVol = v; SaveSettings(); return true; } if (k == "me") { S.BoardHearVol = v; SaveSettings(); return true; } if (k.StartsWith("app:") && Mix.Apps.Any(a => "app:" + a.Key == k)) { Mix.Volume(k.Substring(4), v / 100); return true; } if (k.StartsWith("mic:") && S.Apps.ContainsKey(k.Substring(4))) { S.Apps[k.Substring(4)].MicVol = v; MixChanged(); return true; } return false;
        }
        /// The only things a phone can do: play and stop sounds and songs, music buttons, app mutes and volumes, and for the mic: mute, packing, the voice changer, voice styles and panic. No files, no other settings.
        bool RemotePress(string id)
        {
            if (id.StartsWith("style:") && Fx.Voices.ContainsKey(id.Substring(6))) { if (!System.IO.Directory.Exists(Env.ConfigDir)) return false; Hot.SetVoice(id.Substring(6)); return true; } if (id == "panic" || id == "mute" || id == "pack" || id == "skip" || id == "song:play" || id == "song:next" || id == "song:prev" || (id.StartsWith("vox:") && Vox.Names.Contains(id.Substring(4)))) { Hot.Do(id); return true; } if (id == "stopclips" || id == "random" || id == "music:play" || id == "music:next" || id == "music:prev") { Hot.Do(id); return true; } if (id.StartsWith("vol:")) return RemoteVolume(id); if (id.StartsWith("clip:") && S.Clips.Any(c => "clip:" + c.Id == id)) { BoardTab().Toggle(id.Substring(5)); return true; } if (id.StartsWith("mute:") && Mix.Apps.Any(a => "mute:" + a.Key == id)) { MixPage.Flip(this, id.Substring(5), "mute"); MixRedraw(); return true; } return false;
        }
        string RemoteList()
        {
            Func<string, string, bool, object> b = (n, i, on) => new Dictionary<string, object> { { "n", n }, { "i", i }, { "on", on } }; List<object> g = new List<object>(); foreach (string f in new[] { "" }.Concat(S.Folders)) { string x = f; g.Add(new Dictionary<string, object> { { "n", x == "" ? "Sounds" : x }, { "b", S.Clips.Where(c => c.Folder == x).Select(c => { Dictionary<string, object> o = (Dictionary<string, object>)b(c.Name, "clip:" + c.Id, Board.Playing(c.Id)); if (c.Color != "") { o["c"] = c.Color; if (Theming.Lum(Theming.Col(c.Color, System.Windows.Media.Colors.Gray)) > 0.55) o["k"] = 1; } if (c.Picture != "") o["p"] = c.Picture; return o; }).ToList() } }); }
            if (BoardTab().Waiting > 0) g.Add(new Dictionary<string, object> { { "n", "Queue" }, { "t", "sounds" }, { "b", new[] { b("Next sound (" + BoardTab().Waiting + " waiting)", "skip", false) } } }); bool? muted = Quick.MicMute; List<object> mic = new List<object>(); if (muted != null) mic.Add(b("Mute my mic", "mute", muted == true)); mic.Add(b("Packing", "pack", S.Audio.Packing)); g.Add(new Dictionary<string, object> { { "n", "My mic" }, { "t", "mic" }, { "b", mic } }); g.Add(new Dictionary<string, object> { { "n", "Voice changer" }, { "t", "mic" }, { "b", Vox.Names.Select(x => b(x, "vox:" + x, Vox.Now == x)).ToList() } });
            if (S.Songs.Count > 0) { string song = BoardTab().SongName; g.Add(new Dictionary<string, object> { { "n", song == "" ? "My songs" : "My songs: " + song }, { "t", "sounds" }, { "b", new[] { b("Previous song", "song:prev", false), b(BoardTab().SongPlaying ? "Pause" : "Play", "song:play", BoardTab().SongPlaying), b("Next song", "song:next", false) } } }); }
            Mix.Refresh(); g.Add(new Dictionary<string, object> { { "n", "Music" }, { "b", new[] { b("Previous", "music:prev", false), b("Play or pause", "music:play", false), b("Next", "music:next", false) } } }); g.Add(new Dictionary<string, object> { { "n", "Mute an app" }, { "b", Mix.Apps.Select(a => b(a.Name, "mute:" + a.Key, a.Mute)).ToList() } }); g.Add(new Dictionary<string, object> { { "n", "Voice style" }, { "t", "mic" }, { "b", Fx.Voices.Keys.Select(x => b(x, "style:" + x, S.Audio.On ? (S.Audio.Voice ?? "None") == x : x == "None")).ToList() } }); List<object> vol = new List<object>(); Action<string, string, double> sl = (n, i, v) => { if (v >= 0) vol.Add(new Dictionary<string, object> { { "n", n }, { "i", "vol:" + i }, { "v", (int)Math.Round(Num.Clamp(v, 0, VolTop(i))) }, { "m", VolTop(i) } }); }; sl("PC volume", "pc", PcVolume(null)); sl("Sounds for friends", "board", S.BoardVol); sl("Sounds for me", "me", S.BoardHearVol); if (S.Songs.Count > 0) sl("My songs", "songs", S.SongVol); foreach (KeyValuePair<string, AppMix> x in S.Apps.Where(x => x.Value.Mic)) sl(MixPage.Label(x.Key) + " for friends", "mic:" + x.Key, x.Value.MicVol); foreach (MixApp x in Mix.Apps) sl(x.Name, "app:" + x.Key, x.Volume * 100);
            return new JavaScriptSerializer { MaxJsonLength = 5000000 }.Serialize(new Dictionary<string, object> { { "groups", g }, { "vol", vol }, { "bar", new[] { b("Stop sounds", "stopclips", false), b("Random", "random", false), b("Panic", "panic", false) } } });
        }
        Action phoneShow;
        public void PhonePage(StackPanel p)
        {
            if (Remote == null) Remote = MakeRemote(); TextBlock at = Ui.Text("", "Text", 20, true), pin = Ui.Text("", "Text", 26, true), st = Ui.Wrap(""); QrView qr = new QrView(); qr.Named("QR code for your phone"); at.Named("Address for your phone"); pin.Named("PIN"); StackPanel on = Ui.V(Ui.Wrap("Point your phone's camera at this code and open the link. That's all.", "Text").Margin(0, 0, 0, 8), qr.Margin(0, 0, 0, 12), Ui.Wrap("No camera? Open this address in your phone's browser, or type it in the Android app"), at.Margin(0, 3, 0, 12), Ui.Wrap("Then type this PIN"), pin.Margin(0, 3, 0, 10)); Button go = Ui.Btn("", () => { if (Remote.On) Remote.Dispose(); else try { Remote.Start(Env.TestConfig); } catch (SocketException ex) { Say("The remote could not start: " + ex.Message, true); } phoneShow(); }, "Primary"); go.HorizontalAlignment = HorizontalAlignment.Left; CheckBox keep = Ui.Check("Remember my phones and turn on with APO Studio", S.PhoneKeep, v => { S.PhoneKeep = v; if (!v) { S.PhoneKeys = new List<string>(); Remote.Drop(); } SaveSettings(); if (v && Remote.On && Remote.Phones > 0) Say("Type the PIN on your phone once more, then it is remembered."); }); keep.ToolTip = "Turning this off forgets every phone.";
            phoneShow = () => { bool o = Remote.On; string ip = !o ? null : Env.TestConfig ? "127.0.0.1" : Phone.Address(); go.Content = o ? "Turn off the phone remote" : "Turn on the phone remote"; on.Visibility = o && ip != null ? Visibility.Visible : Visibility.Collapsed; at.Text = "http://" + ip + ":" + Remote.Port; pin.Text = o ? Remote.Pin : ""; qr.Text = o && ip != null && !Remote.Locked ? "http://" + ip + ":" + Remote.Port + "/#" + Remote.Pin : ""; qr.Visibility = qr.Text == "" ? Visibility.Collapsed : Visibility.Visible; bool warn = o && (Remote.Locked || ip == null); st.Text = !o ? "Off. It also turns off when you close APO Studio." : ip == null ? "This PC is not connected to a home network right now." : Remote.Locked ? "Too many wrong PINs, so new phones are blocked. Turn it off and on again for a new PIN." : Remote.Phones == 0 ? "Waiting for your phone. Both must be on the same Wi-Fi." : Remote.Phones + (Remote.Phones == 1 ? " phone has" : " phones have") + " connected."; st.Res(TextBlock.ForegroundProperty, warn ? "Warn" : "Muted"); }; phoneShow();
            p.Children.Add(Ui.Card("Phone remote", "Play your sounds and change the volume from your phone, in its browser or with the APO Studio Android app.", Ui.V(on, go, st.Margin(0, 10, 0, 0), keep.Margin(0, 8, 0, 0), Ui.Wrap("The first time, Windows Firewall asks for permission. Allow private networks only. Use this at home, not on public Wi-Fi: the connection is not encrypted.").Margin(0, 6, 0, 0))));
        }
    }
}
