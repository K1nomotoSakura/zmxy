using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Windows.Forms;


// Both transports negotiate optional input acceleration after TLS authentication.
// Reject older peers before any save data is transmitted.
static class DirectGreeting {
    internal const int RelayVersion=8, DirectVersion=9, Probe=1, Join=0, Confirm=172;
    internal const int Samples=5;
    internal static string Sample(SslStream stream){
        var samples=new double[Samples];
        for(int i=0;i<Samples;i++){
            var timer=Stopwatch.StartNew();stream.WriteByte((byte)(176+i));
            if(stream.ReadByte()!=176+i)throw new IOException("TLS 延迟探测回应无效");
            timer.Stop();samples[i]=timer.Elapsed.TotalMilliseconds;
        }
        Array.Sort(samples);
        return samples[Samples/2].ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" ms";
    }
    internal static int Answer(SslStream stream){
        int mode=stream.ReadByte();
        if(mode!=Join && mode!=Probe)throw new IOException("无效连接目的");
        for(int i=0;i<Samples;i++){
            if(stream.ReadByte()!=176+i)throw new IOException("TLS 延迟探测无效");
            stream.WriteByte((byte)(176+i));
        }
        return mode;
    }
}

// Guard the selected socket throughout the connection; never change the
// user's routing table. A route or source change closes the socket.
sealed class LinkMonitor:IDisposable{
    readonly UdpLink udp;readonly TcpClient connection;readonly RouteChoice local;readonly IPAddress remote;
    readonly Action<string> show;readonly System.Threading.Timer timer;
    volatile bool disposed;int running;
    internal LinkMonitor(TcpClient connection,RouteChoice local,IPAddress remote,Action<string> show,UdpLink udp){
        this.udp=udp;
        this.connection=connection;this.local=local;this.remote=remote;this.show=show;
        timer=new System.Threading.Timer(Check,null,0,1500);
    }
    void Check(object o){
        if(disposed || Interlocked.Exchange(ref running,1)!=0)return;
        try{
            if(local!=null)DirectNet.VerifySocket(connection,local,remote);
            if(!disposed)show((local!=null?"物理接口 "+local.Name+" · ":"兼容连接 · ")+"TCP RTT "+DirectNet.Rtt(connection.Client)+" · "+(udp==null?"纯 TCP":udp.Summary()));
        }catch(Exception ex){
            if(!disposed && local!=null){show("直连已停止："+ex.GetBaseException().Message);connection.Close();}
        }finally{Interlocked.Exchange(ref running,0);}
    }
    public void Dispose(){disposed=true;timer.Dispose();}
}

sealed class Room : IDisposable {
    readonly RSA key;
    readonly X509Certificate2 cert;
    readonly byte[] ticket=new byte[48];
    readonly TcpListener listener;
    readonly RouteChoice direct;
    volatile bool admitted;
    internal bool Admitted{get{return admitted;}}
    volatile bool closed;volatile TcpClient active;
    public readonly string Code;
    internal int UdpPort=-1;
    internal string StunServer="";
    internal RouteChoice StunRoute=null;
    public Action<string> Status=delegate{};
    public Action<string> Diagnostic=delegate{};
#if DIRECT_TEST
    internal Action<SslStream,bool,Action<string>> RunMatch=Match.Run;
#else
    void RunMatch(SslStream link,bool host,Action<string> report){Match.Run(link,host,report);}
#endif
    internal int Port {get{return ((IPEndPoint)listener.LocalEndpoint).Port;}}
    void GuardActive(TcpClient peer,IPAddress remote){
        if(direct!=null)DirectNet.VerifySocket(peer,direct,remote);
    }
    public Room(IPAddress ip,int port):this(ip,port,null){}
    public Room(IPAddress ip,int port,RouteChoice direct) {
        this.direct=direct;
        if(direct!=null){if(!ip.Equals(direct.Address))throw new IOException("物理网卡地址不一致");DirectNet.VerifyLocal(direct);}
        key=RSA.Create(2048);
        try{
            var req=new CertificateRequest("CN=Coop",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            using(var c=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddDays(2)))
                cert=new X509Certificate2(c.Export(X509ContentType.Pfx));
            using(var rng=RandomNumberGenerator.Create())rng.GetBytes(ticket);
            using(var sha=SHA256.Create())sha.ComputeHash(cert.RawData).CopyTo(ticket,0);
            Code=Convert.ToBase64String(ticket);
            listener=new TcpListener(ip,port);
            listener.Server.ExclusiveAddressUse=true;
            if(ip.AddressFamily==AddressFamily.InterNetworkV6)listener.Server.DualMode=false;
            if(direct!=null)DirectNet.Pin(listener.Server,direct);
            listener.Start(1);
        }catch{
            if(listener!=null)listener.Stop();
            if(cert!=null)cert.Dispose();
            key.Dispose();throw;
        }
    }
    public void Serve() {
        try {
            while(!closed){
                try {
                    using(var peer=listener.AcceptTcpClient()){
                        active=peer;
                        if(closed)break;
                        var remote=((IPEndPoint)peer.Client.RemoteEndPoint).Address;
                        if(direct!=null){
                            DirectNet.Pin(peer.Client,direct);
                            DirectNet.VerifySocket(peer,direct,remote);
                        }
                        peer.NoDelay=true;
                        peer.ReceiveTimeout=4000;peer.SendTimeout=3000;
                        using(var tls=new SslStream(peer.GetStream(),false)){
                            tls.AuthenticateAsServer(cert,false,SslProtocols.Tls12,false);
                            var reader=new BinaryReader(tls);
                            int bad=0;
                            for(int i=32;i<48;i++)bad|=ticket[i]^reader.ReadByte();
                            if(bad!=0)throw new IOException("邀请码无效");
                            int version=direct!=null?DirectGreeting.DirectVersion:DirectGreeting.RelayVersion;
                            tls.WriteByte((byte)version);
                            if(tls.ReadByte()!=version)throw new IOException(direct!=null?"直连模式不一致，请双方使用新版直连":"兼容模式不一致，请双方选择兼容连接");
                            if(direct!=null){
                                int intent=DirectGreeting.Answer(tls);
                                DirectNet.VerifySocket(peer,direct,remote);
                                tls.WriteByte(DirectGreeting.Confirm);
                                if(intent==DirectGreeting.Probe){
                                    Diagnostic("TLS 测试正常 · "+DirectNet.InterfaceName(direct.Index,remote.AddressFamily)+" · TCP RTT "+DirectNet.Rtt(peer.Client));
                                    Status("等待好友连接 · 已通过认证测试，尚未发送存档。");
                                    continue;
                                }
                            }
                            // Keep the port bound, without allowing a third peer.
                            new Thread(new ThreadStart(delegate{
                                try{while(!closed)listener.AcceptTcpClient().Close();}
                                catch(SocketException){}catch(ObjectDisposedException){}catch(InvalidOperationException){}
                            })){IsBackground=true}.Start();
                            peer.ReceiveTimeout=30000;
                            Diagnostic((direct==null?"兼容连接 · ":"直连认证成功 · 物理接口 "+direct.Name+" · ")+
                                "对端 "+DirectNet.Endpoint(remote,((IPEndPoint)peer.Client.RemoteEndPoint).Port)+" · TCP RTT "+DirectNet.Rtt(peer.Client));
                            try{
                                GuardActive(peer,remote);
                                admitted=true;
                                Status("双端已启动 · 已认证，正在准备双方游戏；请稍候。");
                                using(var udp=UdpLink.Negotiate(tls,peer,true,direct,UdpPort,null,StunServer,StunRoute))
                                using(var watch=new LinkMonitor(peer,direct,remote,Diagnostic,udp))RunMatch(tls,true,Status);
                            }catch(Exception ex){Match.Note(true,"start",ex);Status(ex.GetBaseException().Message);}
                            finally{closed=true;admitted=false;listener.Stop();}
                            return;
                        }
                    }
                }catch(Exception e){if(!closed) Status("等待重新连接  ·  "+e.GetBaseException().Message);}
                finally{active=null;}
            }
        }finally{cert.Dispose();key.Dispose();}
    }
    public void Dispose(){closed=true;listener.Stop();var p=active;if(p!=null)p.Close();}
}
sealed class Guest : IDisposable {
    TcpClient client;
    volatile bool disposed;
    LinkMonitor watch;UdpLink udp;
    internal int UdpPort=-1;
    internal string StunServer="";
    internal RouteChoice StunRoute=null;
    internal string UdpHost="";
    public SslStream Link;
    public string ProbeRtt {get;private set;}
    public Action<string> Diagnostic=delegate{};
    internal string Endpoint {get;private set;}
    static string Explain(SocketException error){
        switch(error.SocketErrorCode){
            case SocketError.ConnectionRefused:return "对端拒绝连接：请确认房主已开房、IP 与端口正确。";
            case SocketError.TimedOut:return "连接超时：可能被路由器 NAT/防火墙阻挡，或 IP/端口错误。";
            case SocketError.HostUnreachable:case SocketError.NetworkUnreachable:return "网络或对端不可达：检查网络、地址版本和路由。";
            case SocketError.HostNotFound:return "域名无法解析：核对兼容地址。";
            default:return "TCP 连接失败（"+error.SocketErrorCode+"）："+error.Message;
        }
    }
    TcpClient Dial(IPAddress remote,int port,RouteChoice direct,int timeout=6000){
        var socket=new TcpClient(remote.AddressFamily);client=socket;
        try{
            if(disposed)throw new OperationCanceledException();
            socket.NoDelay=true;
            if(direct!=null){
                DirectNet.Check(direct,remote);
                DirectNet.Pin(socket.Client,direct);
                socket.Client.Bind(new IPEndPoint(direct.Address,0));
            }
            var task=socket.ConnectAsync(remote,port);
            if(!task.Wait(timeout))throw new IOException("TCP 连接超时：请确认房主开房、IP、端口、路由及 NAT/防火墙。");
            if(direct!=null)DirectNet.VerifySocket(socket,direct,remote);
            return socket;
        }catch(Exception ex){
            socket.Close();
            var err=ex.GetBaseException() as SocketException;
            if(err!=null)throw new IOException(Explain(err),err);
            throw;
        }
    }
    public void Connect(string host,int port,string code){Connect(host,port,code,null,false);}
    public void Connect(string host,int port,string code,RouteChoice direct,bool probe){
        if(probe && direct==null)throw new IOException("连接测试仅在新版直连模式提供。");
        byte[] ticket;
        try{ticket=Convert.FromBase64String(code.Trim());}
        catch(FormatException){throw new IOException("请粘贴完整的房间码。");}
        if(ticket.Length!=48)throw new IOException("请粘贴完整的房间码。");
        if(port<1 || port>65535)throw new IOException("端口范围 1–65535");
        host=host.Trim();if(host.Length>=2 && host[0]=='[' && host[host.Length-1]==']')host=host.Substring(1,host.Length-2);
        IPAddress remote;
        IPAddress[] candidates=null;
        if(direct!=null)remote=DirectNet.ParsePeer(host);
        else if(!IPAddress.TryParse(host,out remote)){
            if(host.Contains("/") || host.Contains(":") || host.Contains("@") || host.Contains("\\"))throw new IOException("只填 IP 或域名，端口单独填写，不使用 URL。");
            try{
                // Compat retains existing DNS support; direct never calls DNS.
                var lookup=System.Net.Dns.GetHostAddressesAsync(host);
                if(!lookup.Wait(6000))throw new IOException("域名解析超时，请核对兼容地址");
                candidates=lookup.Result;
            }catch(AggregateException e){
                var se=e.GetBaseException() as SocketException;
                if(se!=null)throw new IOException(Explain(se),se);throw;
            }
            remote=null;
            if(candidates.Length==0)throw new IOException("域名没有可用 IPv4/IPv6 地址");
        }
        try{
            if(candidates==null)Dial(remote,port,direct);
            else{
                var timer=Stopwatch.StartNew();Exception lastError=null;
                // Preserve legacy IPv4 preference but try alternative addresses within the same deadline.
                foreach(var family in new[]{AddressFamily.InterNetwork,AddressFamily.InterNetworkV6}){
                    foreach(var target in candidates){
                        if(target.AddressFamily!=family)continue;
                        int remaining=6000-(int)timer.ElapsedMilliseconds;
                        if(remaining<=0 || disposed)break;
                        try{Dial(target,port,null,Math.Min(remaining,2500));remote=target;break;}
                        catch(Exception ex){lastError=ex;}
                    }if(remote!=null)break;
                }
                if(remote==null)throw lastError??new IOException("兼容地址没有可用连接");
            }
            client.ReceiveTimeout=6000;client.SendTimeout=3000;
            Endpoint=DirectNet.Endpoint(remote,port);
            bool mismatch=false;
            var tls=new SslStream(client.GetStream(),false,delegate(object o,X509Certificate c,X509Chain chain,SslPolicyErrors errors){
                if(c==null)return false;
                using(var sha=SHA256.Create()){
                    var digest=sha.ComputeHash(c.GetRawCertData());int bad=0;
                    for(int i=0;i<32;i++)bad|=ticket[i]^digest[i];
                    mismatch=bad!=0;return !mismatch;
                }
            });
            try{
                try{tls.AuthenticateAsClient("Coop",null,SslProtocols.Tls12,false);}
                catch{
                    if(mismatch)throw new IOException("房间证书不匹配，请重新复制当前房间码，并核对穿透地址和端口。");
                    throw;
                }
                tls.Write(ticket,32,16);
                var version=direct!=null?DirectGreeting.DirectVersion:DirectGreeting.RelayVersion;
                if(tls.ReadByte()!=version)throw new IOException("请双方更新到相同版本并选择相同的联机方式。");
                tls.WriteByte((byte)version);
                if(direct!=null){
                    tls.WriteByte((byte)(probe?DirectGreeting.Probe:DirectGreeting.Join));
                    ProbeRtt=DirectGreeting.Sample(tls);
                    if(tls.ReadByte()!=DirectGreeting.Confirm)throw new IOException("房主未确认直连。请检查房主的VPN分流与路由。");
                    DirectNet.VerifySocket(client,direct,remote);
                    Diagnostic("物理接口 "+direct.Name+" · "+Endpoint+" · TLS 往返 "+ProbeRtt+" · TCP RTT "+DirectNet.Rtt(client.Client));
                    if(probe){tls.Dispose();client.Close();return;}
                }
                client.ReceiveTimeout=30000;
                udp=UdpLink.Negotiate(tls,client,false,direct,UdpPort,UdpHost,StunServer,StunRoute);
                Link=tls;
                watch=new LinkMonitor(client,direct,remote,Diagnostic,udp);
            }catch{tls.Dispose();throw;}
        }catch{Dispose();throw;}
    }
    public void Dispose(){disposed=true;if(udp!=null)udp.Dispose();var mon=watch;if(mon!=null)mon.Dispose();var socket=client;if(socket!=null)socket.Close();}
}

static class Match {
    internal static bool Testing=false;
    internal static void Note(bool host,string phase,Exception error){
        try{
            var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data",host?"host-net.log":"guest-net.log");
            File.AppendAllText(file,DateTime.Now.ToString("s")+" "+phase+" "+error.GetBaseException().Message+Environment.NewLine);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static byte[] Read(BinaryReader reader,int max){
        int n=reader.ReadInt32();
        if(n<0||n>max)throw new IOException("数据长度错误");
        var data=reader.ReadBytes(n);
        if(data.Length!=n)throw new EndOfStreamException();
        return data;
    }
    static void Send(BinaryWriter w,byte[] data){
        w.Write(data.Length);w.Write(data);
    }
    public static void Run(SslStream link,bool host,Action<string> status){
        var lib=new Library(AppDomain.CurrentDomain.BaseDirectory){Native=false};
        ProcessStartInfo info;
        lock(typeof(Match)){info=lib.Prepare(3);}
        if(!Library.IsBundle(lib.Entry(3)))throw new IOException("请使用完整三代游戏包");
        string root=Path.Combine(lib.Root,"data",Testing?"testSync":"sync3");
        string folder=host?Path.Combine(root,"host"):Path.Combine(root,"guest-"+Guid.NewGuid().ToString("N"));
        string save=Path.Combine(folder,@"saves\127.0.0.1\launcher.swf\zmxy3_offline.sol");
        Directory.CreateDirectory(Path.GetDirectoryName(save));
        Directory.CreateDirectory(Path.Combine(folder,"config"));
        var prefs=Path.Combine(folder,"config","preferences.toml");
        if(!File.Exists(prefs))File.WriteAllText(prefs,"enable_openh264 = false\n"+(Testing?"volume = 0.0\n":""));
        var w=new BinaryWriter(link);var r=new BinaryReader(link);
        if(host)Send(w,File.Exists(save)?File.ReadAllBytes(save):new byte[0]);
        else{
            var snapshot=Read(r,4194304);
            if(snapshot.Length>0)File.WriteAllBytes(save,snapshot);
        }
        var py=new ProcessStartInfo(lib.Python,"-I -B sync.py"+(host?"":" --replica")){
            CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=Path.Combine(lib.Root,@"runtime\local3"),
            RedirectStandardInput=true,RedirectStandardOutput=true};
        using(var bridge=Process.Start(py)){
            try{
                var ready=bridge.StandardOutput.ReadLineAsync();
                if(ready.Wait(8000) && ready.Result=="UNSUPPORTED")
                    throw new IOException("联机游戏文件不匹配，请使用 1.8.0 完整版中的三代本体。");
                if(!ready.IsCompleted || String.IsNullOrEmpty(ready.Result) || bridge.HasExited)
                    throw new IOException("联机服务启动失败，请运行一键配置并检查本机 8860–8889 端口。");
                string[] addr=ready.Result.Split(' ');
                string url="http://127.0.0.1:"+addr[0]+"/launcher.swf?token="+addr[1]+"&role="+(host?"host":"guest")+(Testing?"&test=2":"");
                info.Arguments=info.Arguments.Replace(lib.InitData(3),folder).Replace(LocalSite.MovieUrl,url);
                if(!info.Arguments.Contains(Path.Combine(folder,"saves")) || info.Arguments.Contains(lib.InitData(3)) || !info.Arguments.Contains(url))throw new IOException("存档隔离失败");
                if(Testing){info.WindowStyle=ProcessWindowStyle.Hidden;info.EnvironmentVariables["RUST_LOG"]="warn,avm_trace=info";}
                using(var game=Process.Start(info)){
                    status("双端已启动  ·  "+(host?"房主负责选人和存档，等好友进入主菜单后再点击":"你控制二号角色，使用 WASD 和 J K L U I O"));
                    var udp=UdpLink.For(link);
                    Action<byte[]> deliver=delegate(byte[] data){
                        lock(bridge.StandardInput)bridge.StandardInput.WriteLine(Convert.ToBase64String(data));
                    };
                    if(host && udp!=null)udp.SetReceiver(deliver);
                    var receive=new Thread(new ThreadStart(delegate{
                        try{
                            while(true){
                                var data=Read(r,host?16384:131072);
                                if(host && udp!=null)udp.ReceiveTcp(data,deliver);
                                else deliver(data);
                            }
                        }catch(Exception ex){
                            Note(host,"receive",ex);
                            if(udp!=null)udp.Dispose();
                            try{lock(bridge.StandardInput)bridge.StandardInput.WriteLine("END");}catch(Exception){}
                        }
                    })){IsBackground=true};
                    receive.Start();
                    var transmit=new Thread(new ThreadStart(delegate{
                        try{
                            string line;
                            while((line=bridge.StandardOutput.ReadLine())!=null){
                                var data=Convert.FromBase64String(line);
                                if(!host && udp!=null)udp.SendInput(data);
                                Send(w,data);
                            }
                        }catch(Exception ex){Note(host,"send",ex);try{link.Close();}catch(Exception){}}
                    })){IsBackground=true};
                    transmit.Start();
                    if(Testing){
                        #if DIRECT_TEST
                        if(!game.WaitForExit(29000))
#else
                        if(!game.WaitForExit(24000))
#endif
                        {if(!game.CloseMainWindow()||!game.WaitForExit(1500))game.Kill();}
                    }else game.WaitForExit();
                    link.Close();
                    receive.Join(1200);
                    status("本局结束，请关闭联机大厅后重新开房。");
                }
            }finally{
                bridge.StandardInput.Close();bridge.WaitForExit(1500);
                if(!host && File.Exists(save))File.Delete(save);
            }
        }
    }
}

