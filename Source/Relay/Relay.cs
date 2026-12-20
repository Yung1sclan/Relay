using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

partial class Desk
{
    private sealed record RelayAdapter(IPAddress Address, int Prefix, string Name);
    private sealed class RelaySession
    {
        public WebApplication Host;
        public string Url, Token, Peer;
        public string Pin = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        public int Failures;
        public DateTime Expiry = DateTime.UtcNow.AddMinutes(5);
        public DateTime NextCommand;
        public RelayAdapter Adapter;
    }

    private readonly static Dictionary<string, byte> relayKeys = new() {
        ["Quieter"]=174, ["Mute"]=173, ["Louder"]=175,
        ["Previous"]=177, ["Play / pause"]=179, ["Next"]=176
    };
    static readonly string[] relayApps = { "Mixdown", "Flow", "SaveVault", "DropZone", "Universal Converter" };
    [DllImport("user32.dll", EntryPoint="keybd_event")]
    static extern void RelayKey(byte key, byte scan, uint flags, UIntPtr extra);

    RelaySession relaySession;
    RelayAdapter[] relayAdapters = Array.Empty<RelayAdapter>();
    int relayIndex;
    TextBlock relayTitle, relayHeading, relayDetail, relayCode;
    Button relayToggle, relayNext, relayCopy;
    TextBox relayInbox;
    readonly Image relayQr = new() {Width=128,Height=128,Margin=new Thickness(16,0,0,0),Visibility=Visibility.Collapsed};
    string relayTestEvent;
    bool relayBusy;
    static bool RelayPrivate(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] <= 31);
    }

    void FindRelayAdapters()
    {
        relayIndex = 0;
        relayAdapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses
                .Where(a => RelayPrivate(a.Address) && a.PrefixLength > 0)
                .Select(a => new { Adapter = new RelayAdapter(a.Address, a.PrefixLength, n.Name), Gateway = n.GetIPProperties().GatewayAddresses.Count > 0 }))
            .OrderByDescending(x => x.Gateway).Select(x => x.Adapter).ToArray();
        DrawRelay();
    }

    void DrawRelay()
    {
        var session = relaySession;
        relayQr.Visibility = session != null && session.Token == null ? Visibility.Visible : Visibility.Collapsed;
        var adapter = session?.Adapter ?? relayAdapters.ElementAtOrDefault(relayIndex);
        relayTitle.Text = session == null ? "Phone remote" : session.Token == null ? "Pair your phone" : "Connected";
        relayToggle.Content = session != null ? "Stop Relay" : adapter == null ? "Refresh" : "Start Relay";
        relayNext.Visibility = session == null && relayAdapters.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        relayHeading.Text = session?.Url ?? (adapter == null ? "No private network found" : $"{adapter.Name}   ·   {adapter.Address}");
        relayCode.Text = session?.Token != null ? session.Peer : session == null ? "Offline" : "PIN  " + session.Pin;
        relayDetail.Text = session == null ? "Start Relay, then open the address on your phone over the same Wi-Fi." :
            session.Token == null ? "Scan the code or open the address. Enter the PIN within 5 minutes and approve the connection here." :
            "Closing Relay or 20 minutes of inactivity ends this session.";
    }

    async Task ToggleRelay()
    {
        if (relayBusy) return;
        relayBusy = true;
        relayToggle.IsEnabled = relayNext.IsEnabled = false;
        try
        {
            if (relaySession != null)
            {
                var previous = relaySession;
                relaySession = null;
                DrawRelay();
                await previous.Host.StopAsync();
                await previous.Host.DisposeAsync();
                status.Text = "Remote access is off";
                FindRelayAdapters();
            }
            else if (relayAdapters.Length == 0) FindRelayAdapters();
            else await StartRelay(relayAdapters[relayIndex]);
        }
        catch (Exception ex)
        {
            status.Text = "Relay could not change state. " + ex.GetBaseException().Message;
            status.ToolTip = status.Text;
            FindRelayAdapters();
        }
        finally { relayBusy = false; relayToggle.IsEnabled = relayNext.IsEnabled = true; }
    }

    async Task StartRelay(RelayAdapter adapter)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = Array.Empty<string>(), ContentRootPath = AppContext.BaseDirectory });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => {
            k.AddServerHeader = false;
            k.Limits.MaxConcurrentConnections = 12;
            k.Limits.MaxRequestBodySize = 8192;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(8);
            k.Listen(adapter.Address, testing ? 0 : 47259);
        });
        var host = builder.Build();
        var session = new RelaySession { Host = host, Adapter = adapter };
        host.Run(context => RelayRequest(context, session));
        try
        {
            await host.StartAsync();
            session.Url = host.Urls.Single();
            using var code = QRCoder.QRCodeGenerator.GenerateQrCode(session.Url, QRCoder.QRCodeGenerator.ECCLevel.M);
            using var png = new QRCoder.PngByteQRCode(code);
            using var data = new MemoryStream(png.GetGraphic(6));
            relayQr.Source = System.Windows.Media.Imaging.BitmapFrame.Create(data,
                System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            relaySession = session;
            DrawRelay();
            status.Text = "Waiting for a pairing request";
        }
        catch { await host.DisposeAsync(); throw; }
    }

    async Task RelayRequest(HttpContext ctx, RelaySession s)
    {
        var req = ctx.Request;
        var peer = ctx.Connection.RemoteIpAddress;
        var headers = ctx.Response.Headers;
        headers.CacheControl = "no-store";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; font-src 'self'";
        if (peer == null
            || !SameRelaySubnet(peer, s.Adapter) || "http://" + req.Host.Value != s.Url)
        { ctx.Response.StatusCode = 403; return; }
        if (req.Method == "GET" && (req.Path == "/hk.ttf" || req.Path == "/inter.ttf"))
        {
            ctx.Response.ContentType = "font/ttf";
            using var font = Application.GetResourceStream(new Uri("pack://application:,,,/" + (req.Path == "/hk.ttf" ? "HK.ttf" : "Inter.ttf"))).Stream;
            await font.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
            return;
        }
        if (req.Method == "GET" && req.Path == "/")
        {
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.WriteAsync(RelayPage); return;
        }
        if (req.Method != "POST" || req.Path != "/remote" || req.Headers.Origin.ToString() != s.Url ||
            req.Headers["X-Relay"].Count != 1 || req.ContentLength is null or > 8192)
        { ctx.Response.StatusCode = 403; return; }
        var credential = req.Headers["X-Relay"].ToString();
        using var reader = new StreamReader(req.Body);
        var command = await reader.ReadToEndAsync(ctx.RequestAborted);
        var reply = await Dispatcher.InvokeAsync(() => HandleRelay(s, peer.ToString(), credential, command));
        ctx.Response.StatusCode = reply.code;
        await ctx.Response.WriteAsync(reply.message);
    }

    static bool SameRelaySubnet(IPAddress peer, RelayAdapter adapter)
    {
        if (peer.AddressFamily != AddressFamily.InterNetwork) return false;
        if (IPAddress.IsLoopback(adapter.Address)) return IPAddress.IsLoopback(peer);
        if (!RelayPrivate(peer)) return false;
        var a = peer.GetAddressBytes();
        var b = adapter.Address.GetAddressBytes();
        for (int i = 0; i < adapter.Prefix; i++)
            if (((a[i / 8] ^ b[i / 8]) & (128 >> i % 8)) != 0) return false;
        return true;
    }

    (int code, string message) HandleRelay(RelaySession s, string peer, string credential, string command)
    {
        if (s != relaySession || s.Expiry <= DateTime.UtcNow) return (401, "Session expired");
        if (command == "Pair")
        {
            if (s.Token != null || s.Peer != null || s.Failures >= 5 || credential != s.Pin)
            {
                if (s.Peer == null && ++s.Failures >= 5) { s.Expiry = DateTime.UtcNow; return (429, "Too many attempts. Restart Relay."); }
                return (403, "Check the PIN and pairing status on your PC.");
            }
            s.Peer = peer;
            bool accepted = testing || MessageBox.Show(this, $"Allow {peer} to control media, launch utilities and send text?\n\nOnly approve a request you just made.", "Pair with Relay", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
            if (!accepted || s != relaySession || s.Expiry <= DateTime.UtcNow)
            {
                s.Peer = null;
                s.Pin = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                DrawRelay();
                return (403, "Pairing declined");
            }
            s.Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            s.Expiry = DateTime.UtcNow.AddMinutes(20);
            DrawRelay();
            status.Text = "Phone connected";
            return (200, s.Token);
        }
        if (s.Peer != peer || s.Token == null || s.Token != credential) return (401, "Pair again");
        if (DateTime.UtcNow < s.NextCommand) return (429, "Try again in a moment");
        try
        {
            if (relayKeys.TryGetValue(command, out var key))
            {
                if (!testing) { RelayKey(key, 0, 1, UIntPtr.Zero); RelayKey(key, 0, 3, UIntPtr.Zero); }
            }
            else if (relayApps.Contains(command))
            {
                var path = SuiteApp(command);
                if (!testing && !File.Exists(path)) return (404, "App unavailable");
                if (!testing) Open(path);
            }
            else if (command.StartsWith("Text\n", StringComparison.Ordinal) && command.Length > 5)
            {
                relayInbox.Text = command.Substring(5);
                relayCopy.IsEnabled = true;
                command = "Text received";
            }
            else return (400, "Unsupported command");
            if (testing) relayTestEvent = command;
            s.NextCommand = DateTime.UtcNow.AddMilliseconds(relayApps.Contains(command) ? 1500 : 100);
            s.Expiry = DateTime.UtcNow.AddMinutes(20);
            status.Text = $"{command}   ·   {DateTime.Now:T}";
            return (200, command);
        }
        catch { return (500, "Could not complete that action"); }
    }

    void Relay()
    {
        relayTitle = Label("Phone remote", 28, white, true);
        relayToggle = Btn("Start Relay", async () => await ToggleRelay(), true);
        relayNext = Btn("Switch network", () => { relayIndex = (relayIndex + 1) % relayAdapters.Length; DrawRelay(); });
        AddTop(Pair(relayTitle, Row(relayNext, relayToggle)));
        relayHeading = Label("", 20, white, true);
        relayCode = Label("", 18, lime, true);
        relayDetail = Label("", 15, soft);
        relayDetail.TextWrapping = TextWrapping.Wrap;
        relayDetail.Margin = new Thickness(0, 6, 0, 0);
        relayInbox = new TextBox { Background = bg, Foreground = white, IsReadOnly = true, Padding = new Thickness(10),
            TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0),
            Height = 78, Margin = new Thickness(0, 10, 0, 0) };
        relayCopy = Btn("Copy", () => Clipboard.SetText(relayInbox.Text));
        relayCopy.IsEnabled = false;
        var clear = Btn("Clear", () => { relayInbox.Clear(); relayCopy.IsEnabled = false; });
        var note = Label("Use only on trusted private Wi-Fi. The local HTTP connection is unencrypted. If Windows asks, allow access on private networks only.", 14, soft);
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(4, 4, 4, 0);
        Bottom(status);
        Scroll(Column(Box(Pair(Column(Pair(relayHeading, relayCode), relayDetail),relayQr), 18),
            Box(Column(Label("Remote controls", 17, white, true), Label("Volume   ·   Music playback   ·   Launch utilities   ·   Send text to PC", 15, soft)), 18),
            Box(Column(Pair(Label("Phone inbox", 17, white, true), Row(clear, relayCopy)), relayInbox), 18), note));
        status.Text = "Remote access is off";
        FindRelayAdapters();
        if (!testing)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += async (_, _) => { if (relaySession != null && relaySession.Expiry <= DateTime.UtcNow) await ToggleRelay(); };
            timer.Start();
            Closed += (_, _) => { timer.Stop(); relaySession = null; };
        }
    }

    async Task TestRelay(Action<bool,string> check)
    {
        check(relaySession == null, "Relay off by default");
        check(!SameRelaySubnet(IPAddress.Parse("192.168.2.4"), new RelayAdapter(IPAddress.Parse("192.168.1.5"),24,"Test")), "Off-subnet peers rejected");
        await StartRelay(new RelayAdapter(IPAddress.Loopback, 32, "Test"));
        var s = relaySession;
        using var http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
        async Task<HttpResponseMessage> Post(string key, string action, bool sameOrigin = true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, s.Url + "/remote") { Content = new StringContent(action) };
            request.Headers.Add("X-Relay",key);
            request.Headers.Add("Origin",sameOrigin ? s.Url : "http://localhost");
            return await http.SendAsync(request);
        }
        try
        {
            check((await http.GetStringAsync(s.Url)).Contains("Pair phone"), "Mobile page served on loopback");
            check(relayQr.Source != null && relayQr.Visibility == Visibility.Visible, "Pairing QR rendered");
            check((await http.GetByteArrayAsync(s.Url+"/hk.ttf")).Length > 10000 && (await http.GetByteArrayAsync(s.Url+"/inter.ttf")).Length > 10000, "Phone theme fonts served");
            check((await Post("000000","Pair")).StatusCode == HttpStatusCode.Forbidden, "Wrong PIN blocked");
            check((await Post(s.Pin,"Pair",false)).StatusCode == HttpStatusCode.Forbidden, "Cross-origin pairing blocked");
            check((await Post("invalid","Mute")).StatusCode == HttpStatusCode.Unauthorized, "Unpaired commands blocked");
            var token = await (await Post(s.Pin, "Pair")).Content.ReadAsStringAsync();
            check(token.Length == 64 && (await Post(s.Pin,"Pair")).StatusCode == HttpStatusCode.Forbidden, "Pairing PIN is single-use");
            check((await Post(token,"cmd.exe")).StatusCode == HttpStatusCode.BadRequest, "Unknown command rejected");
            check((await Post(token,"Mute")).IsSuccessStatusCode && relayTestEvent == "Mute", "Media command routed in dry run");
            await Task.Delay(170);
            check((await Post(token,"Text\nTest")).IsSuccessStatusCode && relayInbox.Text == "Test", "Text delivered to local inbox");
            await Task.Delay(170);
            check((await Post(token,"Flow")).IsSuccessStatusCode && relayTestEvent == "Flow", "Allowlisted launcher routed in dry run");
            s.Expiry = DateTime.UtcNow;
            check((await Post(token,"Mute")).StatusCode == HttpStatusCode.Unauthorized, "Expired sessions blocked");
        }
        finally { await ToggleRelay(); }
        check(relaySession == null, "Relay stopped");
        relayInbox.Clear();
        relayCopy.IsEnabled = false;
    }

    const string RelayPage = """
<!doctype html>
<html lang="en"><head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Relay</title>
<style>
@font-face{font-family:HK;src:url(/hk.ttf)}@font-face{font-family:Inter;src:url(/inter.ttf)}
*{box-sizing:border-box}body{color-scheme:dark;background:#191a1b;color:#f5f6f6;margin:0 auto;padding:22px;max-width:560px;font:16px HK,system-ui}
h1,h2{font-family:Inter,system-ui;font-weight:normal}
h1,h2{letter-spacing:-.04em}h2{font-size:18px;margin:24px 0 12px}
h1 span{background:#bcfa72;color:#191a1b;border-radius:10px;padding:0 8px}
button,input,textarea{width:100%;border-radius:14px;padding:16px 4px;font:inherit;color:inherit;background:#222425;border:1px solid #383b3d;touch-action:manipulation}
input,textarea{padding:14px;margin-bottom:8px}input{text-align:center;font-size:24px;letter-spacing:.15em}
button:active,.green{color:#191a1b;background:#bcfa72}
.grid{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;font-size:14px}
#apps{grid-template-columns:1fr 1fr}
p{color:#a9adae;line-height:1.45}#msg{color:#bcfa72;position:sticky;top:0;background:#191a1b;padding:10px 0}
</style></head>
<body><h1><span>↔</span> Relay</h1>
<p id="msg" role="status">Ready to pair</p>
<form id="pair"><p>Enter the PIN shown on your PC. Keep this tab open while using Relay.</p>
<input aria-label="Pairing PIN" id="pin" inputmode="numeric" autocomplete="off" pattern="[0-9]{6}" maxlength="6" placeholder="000000" required>
<button class="green">Pair phone</button></form>
<main hidden id="remote"><h2>Media</h2><div class="grid" id="media"></div>
<h2>Launch on PC</h2><div class="grid" id="apps"></div>
<h2>Phone inbox</h2><textarea id="text" maxlength="1500" rows="3" placeholder="Send text to your PC"></textarea>
<button id="send" class="green">Send text</button></main>
<script>
const el=id=>document.getElementById(id);
let token=sessionStorage.getItem('relay')||'';
function show(){el('pair').hidden=!!token;el('remote').hidden=!token}
show();if(token)el('msg').textContent='Phone remote';
async function post(command){
 const pairing=command==='Pair';
 el('msg').textContent=pairing?'Approve the request on your PC…':'Sending…';
 try{
 const res=await fetch('/remote',{method:'POST',headers:{'X-Relay':pairing?el('pin').value:token},body:command});
 let msg=await res.text();
 if(res.ok&&pairing){token=msg;sessionStorage.setItem('relay',token);el('pin').value='';msg='Connected'}
 if(res.status===401){token='';sessionStorage.removeItem('relay')}
 show();el('msg').textContent=msg||'Try again';
 }catch{el('msg').textContent='Check Wi-Fi and Relay on your PC.'}
}
function grid(id,labels){for(const label of labels){const b=document.createElement('button');b.textContent=label;b.onclick=()=>post(label);el(id).append(b)}}
grid('media',['Quieter','Mute','Louder','Previous','Play / pause','Next']);
grid('apps',['Mixdown','Flow','SaveVault','DropZone','Universal Converter']);
el('pair').onsubmit=e=>{e.preventDefault();post('Pair')};
el('send').onclick=()=>{if(el('text').value)post('Text\n'+el('text').value)};
</script></body></html>
""";
}
