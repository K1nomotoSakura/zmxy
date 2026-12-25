using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// TLS always carries the complete ordered stream. UDP can deliver pure input
// batches earlier, but never cross a gap (a menu, loading barrier or lost key).
// Idle polls are not barriers. Counts start after the initial TLS save transfer.
sealed class InputLane {
    const string Edge=@"\{(?:""s"":[0-9]{1,10},""m"":[0-9]{1,4},""e"":[0-9]{1,10}|""s"":[0-9]{1,10},""e"":[0-9]{1,10},""m"":[0-9]{1,4}|""m"":[0-9]{1,4},""s"":[0-9]{1,10},""e"":[0-9]{1,10}|""m"":[0-9]{1,4},""e"":[0-9]{1,10},""s"":[0-9]{1,10}|""e"":[0-9]{1,10},""s"":[0-9]{1,10},""m"":[0-9]{1,4}|""e"":[0-9]{1,10},""m"":[0-9]{1,4},""s"":[0-9]{1,10})\}";
    const string Body=@"\[(?:"+Edge+"(?:,"+Edge+@")*)?\]";
    const string Proto=@"""proto"":[0-9]{1,6}",Ready=@"""ready"":true",Items=@"""items"":"+Body;
    static readonly Regex Pattern=new Regex(@"\A\{(?:"+
        Proto+","+Ready+","+Items+"|"+Proto+","+Items+","+Ready+"|"+
        Ready+","+Proto+","+Items+"|"+Ready+","+Items+","+Proto+"|"+
        Items+","+Proto+","+Ready+"|"+Items+","+Ready+","+Proto+@")\}\z",RegexOptions.CultureInvariant);
    enum Kind { Barrier, Idle, Input }
    static Kind Classify(byte[] data){
        if(data.Length>300)return Kind.Barrier;
        var s=Encoding.ASCII.GetString(data);
        if(s=="{\"ready\":false,\"items\":[]}")return Kind.Idle;
        if(!Pattern.IsMatch(s))return Kind.Barrier;
        return s.Contains("\"items\":[]")?Kind.Idle:Kind.Input;
    }
    readonly Queue<byte[]> recent=new Queue<byte[]>();
    int sent,tcp,delivered;
    internal int Early;
    // Only the single outgoing bridge thread touches these counters.
    internal byte[] Preview(byte[] data){
        Kind kind=Classify(data);
        if(kind==Kind.Idle)return null;
        sent++;
        if(kind==Kind.Barrier){recent.Clear();return null;}
        recent.Enqueue(data);if(recent.Count>3)recent.Dequeue();
        using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
            w.Write(sent-recent.Count+1);
            foreach(var item in recent){w.Write((ushort)item.Length);w.Write(item);}
            return ms.ToArray();
        }
    }
    // Both receivers are serialized here, including their writes to Python.
    readonly object gate=new object();
    internal void Reliable(byte[] data,Action<byte[]> write){
        lock(gate){
            if(Classify(data)==Kind.Idle){write(data);return;}
            if(++tcp>delivered){write(data);delivered=tcp;}
        }
    }
    internal void Accelerate(byte[] packet,Action<byte[]> write){
        lock(gate){
            if(packet.Length<6)return;
            int n=BitConverter.ToInt32(packet,0);
            if(n<1 || n>delivered+1)return;
            for(int i=4,count=0;i+2<=packet.Length && count<3;count++,n++){
                int len=BitConverter.ToUInt16(packet,i);i+=2;
                if(len>300 || len+i>packet.Length)return;
                if(n==delivered+1){
                    var item=new byte[len];Buffer.BlockCopy(packet,i,item,0,len);
                    if(Classify(item)!=Kind.Input)return;
                    write(item);delivered=n;Early++;
                }
                i+=len;
            }
        }
    }
}

// Per-room keys travel only over authenticated TLS. Independent keys per
// direction; AES-CBC with a fresh IV, HMAC-SHA256 over IV+ciphertext before
// decryption. Sequence numbers reject replays. No UDP carries saves or menus.
sealed class UdpLink:IDisposable {
    static readonly ConditionalWeakTable<SslStream,UdpLink> Sessions=new ConditionalWeakTable<SslStream,UdpLink>();
    internal static UdpLink For(SslStream tls){UdpLink lane;Sessions.TryGetValue(tls,out lane);return lane;}
    readonly bool host;
    readonly bool punch;
    readonly Socket socket;
    readonly RouteChoice direct;
    readonly IPAddress tcpAddress;
    readonly Stopwatch time=Stopwatch.StartNew();
    readonly InputLane inputs=new InputLane();
    readonly byte[] tx=new byte[32],rx=new byte[32],txMac=new byte[32],rxMac=new byte[32];
    volatile IPEndPoint peer;
    volatile bool closed;
    volatile Action<byte[]> sink;
    readonly object sendGate=new object();
    long sent,received,alive=-10000,lastProbe=-1;
    volatile int rtt=-1,answered,expired;
    int disposed;
    const byte Ping=1,Pong=2,Keys=3;
    internal bool Online{get{return !closed && time.ElapsedMilliseconds-Interlocked.Read(ref alive)<3000;}}
    internal int Early{get{return inputs.Early;}}
    internal string Summary(){
        if(!Online)return closed||time.ElapsedMilliseconds>3000?"纯 TCP（UDP 不可用）":"TCP · UDP 探测中";
        int total=answered+expired;
        return (punch?"TCP+UDP 打洞":"TCP+UDP")+" · UDP RTT "+(rtt<0?"--":rtt+" ms")+" · 探测超时 "+(total<1?"--":(expired*100.0/total).ToString("0.#")+"%")+(host?" · 提前输入 "+Early:"");
    }
    UdpLink(Socket udp,RouteChoice route,IPAddress remote,bool server,byte[] secrets,IPEndPoint target,bool punch){
        this.punch=punch;
        socket=udp;direct=route;tcpAddress=remote;host=server;peer=target;
        Buffer.BlockCopy(secrets,server?0:64,tx,0,32);Buffer.BlockCopy(secrets,server?32:96,txMac,0,32);
        Buffer.BlockCopy(secrets,server?64:0,rx,0,32);Buffer.BlockCopy(secrets,server?96:32,rxMac,0,32);
    }
    static Socket Bind(IPAddress local,RouteChoice route,int port){
        var sock=new Socket(local.AddressFamily,SocketType.Dgram,ProtocolType.Udp);
        try{
            sock.ExclusiveAddressUse=true;
            if(local.AddressFamily==AddressFamily.InterNetworkV6)sock.DualMode=false;
            if(route!=null)DirectNet.Pin(sock,route);
            sock.Bind(new IPEndPoint(local,port));sock.SendTimeout=50;sock.ReceiveTimeout=250;
            return sock;
        }catch{sock.Close();throw;}
    }
    static IPAddress Resolve(string name,IPAddress fallback){
        if(String.IsNullOrWhiteSpace(name))return fallback;
        IPAddress a;
        if(IPAddress.TryParse(name.Trim(),out a))return a.AddressFamily==fallback.AddressFamily?a:null;
        var lookup=Dns.GetHostAddressesAsync(name.Trim());
        if(lookup.Wait(1500))foreach(var ip in lookup.Result)if(ip.AddressFamily==fallback.AddressFamily)return ip;
        return null;
    }
    static byte Mode(SslStream tls){
        int mode=tls.ReadByte();
        if(mode<0 || mode>2)throw new IOException("UDP 协商中断");
        return (byte)mode;
    }
    internal static UdpLink Negotiate(SslStream tls,TcpClient tcp,bool host,RouteChoice route,int port,string name,string stun,RouteChoice punchRoute=null){
        var local=(IPEndPoint)tcp.Client.LocalEndPoint;
        var remote=(IPEndPoint)tcp.Client.RemoteEndPoint;
        if(port<0)port=host?local.Port:remote.Port;
        Socket socket=null;IPEndPoint target=null;
        var keys=new byte[128];
        try{
            // Exchange consent before resolving a STUN host or revealing endpoints.
            bool punch=!String.IsNullOrWhiteSpace(stun) && punchRoute!=null;
            byte mode=(byte)(port<=0 || port>65535 || (punch && route!=null)?0:punch?2:1);
            if(host){
                tls.WriteByte(mode);
                if(mode==0)return null;
                if(Mode(tls)!=mode)return null;
                if(mode==2)tls.WriteByte(2); // both have consented; commit before STUN
            }else{
                byte offered=Mode(tls);
                if(offered==0)return null;
                if(offered!=mode)mode=0;
                tls.WriteByte(mode);
                if(mode==0)return null;
                if(mode==2 && Mode(tls)!=2)return null;
            }
            byte[] candidate=null;
            try{
                if(punch){
                    candidate=StunDiscovery.Probe(stun,punchRoute,out socket);
                }else{
                    if(!host){
                        var ip=route==null?Resolve(name,remote.Address):remote.Address;
                        if(ip!=null)target=new IPEndPoint(ip,port);
                    }
                    if(host||target!=null)socket=Bind(local.Address,route,host?port:0);
                }
            }catch(Exception){/* Optional lane. TLS remains mandatory. */}
            var active=socket!=null && (!punch || candidate!=null);
            tls.WriteByte((byte)(active?1:0));
            var other=Mode(tls);
            if(!active || other!=1)return null;
            if(punch){
                tls.Write(candidate,0,6);
                byte[] addr=new BinaryReader(tls).ReadBytes(6);
                target=StunDiscovery.ParseCandidate(addr);
                if(target!=null)try{DirectNet.Check(punchRoute,target.Address);}catch{target=null;}
                tls.WriteByte((byte)(target!=null?1:0));
                other=Mode(tls);
                if(other!=1 || target==null)return null;
            }
            if(host){
                using(var rng=RandomNumberGenerator.Create())rng.GetBytes(keys);
                tls.Write(keys,0,keys.Length);
            }else{
                int n=0;
                while(n<keys.Length){
                    int read=tls.Read(keys,n,keys.Length-n);if(read==0)throw new EndOfStreamException();
                    n+=read;
                }
            }
            var link=new UdpLink(socket,punch?punchRoute:route,punch?target.Address:remote.Address,host,keys,target,punch);
            Sessions.Add(tls,link);
            new Thread(link.Loop){IsBackground=true,Name="Coop UDP"}.Start();
            socket=null;return link;
        }finally{if(socket!=null)socket.Close();Array.Clear(keys,0,keys.Length);}
    }
    internal void SetReceiver(Action<byte[]> write){sink=write;}
    internal void ReceiveTcp(byte[] data,Action<byte[]> write){inputs.Reliable(data,write);}
    internal void SendInput(byte[] data){
        if(closed||host)return;
        var preview=inputs.Preview(data);
        if(preview!=null && Online)Send(Keys,0,preview);
    }
    static byte[] Encode(byte[] key,byte[] mac,long number,byte kind,long stamp,byte[] body){
        using(var aes=Aes.Create())using(var hash=new HMACSHA256(mac)){
            aes.Key=key;aes.GenerateIV();
            using(var ms=new MemoryStream())using(var bw=new BinaryWriter(ms)){
                bw.Write(number);bw.Write(kind);bw.Write(stamp);if(body!=null)bw.Write(body);
                byte[] data;
                using(var enc=aes.CreateEncryptor())data=enc.TransformFinalBlock(ms.ToArray(),0,(int)ms.Length);
                var packet=new byte[16+data.Length+32];
                aes.IV.CopyTo(packet,0);data.CopyTo(packet,16);
                hash.ComputeHash(packet,0,packet.Length-32).CopyTo(packet,packet.Length-32);
                return packet;
            }
        }
    }
    byte[] Decode(byte[] packet,int count){
        if(count<80 || count>1104 || count%16!=0)return null;
        using(var hash=new HMACSHA256(rxMac)){
            var tag=hash.ComputeHash(packet,0,count-32);int diff=0;
            for(int i=0;i<32;i++)diff|=tag[i]^packet[count-32+i];
            if(diff!=0)return null;
        }
        using(var aes=Aes.Create()){
            var iv=new byte[16];Buffer.BlockCopy(packet,0,iv,0,16);
            using(var dec=aes.CreateDecryptor(rx,iv))return dec.TransformFinalBlock(packet,16,count-48);
        }
    }
    void Send(byte kind,long stamp,byte[] body){
        lock(sendGate)try{
            var target=peer;if(closed||target==null)return;
            if(direct!=null){
                if(!target.Address.Equals(tcpAddress)){Dispose();return;}
                if(DirectNet.Best(target.Address)!=direct.Index || !DirectNet.HardwareOrTest(direct.Index,direct.Address)){Dispose();return;}
            }
            socket.SendTo(Encode(tx,txMac,++sent,kind,stamp,body),target);
        }catch(SocketException){}catch(ObjectDisposedException){}catch(Exception){Dispose();}
    }
    void Loop(){
        try{
            var packet=new byte[1152];long next=0,lastRouteCheck=-1500;
            while(!closed){
                long now=time.ElapsedMilliseconds;
                if(direct!=null && now-lastRouteCheck>=1500){
                    DirectNet.VerifyLocal(direct);
                    if(peer!=null)DirectNet.Check(direct,peer.Address);
                    lastRouteCheck=now;
                }
                if(punch && answered==0 && now>=5000)return;
                if(peer!=null && now>=next){
                    if(lastProbe>=0)expired++;
                    lastProbe=now;Send(Ping,now,null);
                    next=now+(punch && answered==0?400:Online||now<3000?1000:3000);
                }
                EndPoint from=new IPEndPoint(socket.AddressFamily==AddressFamily.InterNetwork?IPAddress.Any:IPAddress.IPv6Any,0);
                int size;
                try{size=socket.ReceiveFrom(packet,ref from);}
                catch(SocketException ex){
                    if(ex.SocketErrorCode==SocketError.TimedOut || ex.SocketErrorCode==SocketError.ConnectionReset || ex.SocketErrorCode==SocketError.MessageSize)continue;
                    return;
                }
                var source=(IPEndPoint)from;
                if(peer!=null && !peer.Equals(source) || direct!=null && !source.Address.Equals(tcpAddress))continue;
                var plain=Decode(packet,size);if(plain==null||plain.Length<17)continue;
                long seq=BitConverter.ToInt64(plain,0);if(seq<=received)continue;
                long stamp=BitConverter.ToInt64(plain,9);
                if(peer==null){
                    if(!host || plain[8]!=Ping)continue;
                    peer=source;
                }
                received=seq;
                if(plain[8]==Ping)Send(Pong,stamp,null);
                else if(plain[8]==Pong && stamp>=0 && stamp==lastProbe){
                    long t=time.ElapsedMilliseconds;
                    rtt=(int)(t-stamp);lastProbe=-1;answered++;
                    Interlocked.Exchange(ref alive,t);
                }else if(plain[8]==Keys && host){
                    var write=sink;if(write==null)continue;
                    var content=new byte[plain.Length-17];Buffer.BlockCopy(plain,17,content,0,content.Length);
                    inputs.Accelerate(content,write);
                }
            }
        }catch(Exception){/* UDP failure must not close the authenticated TCP match. */}
        finally{Dispose();}
    }
    public void Dispose(){
        if(Interlocked.Exchange(ref disposed,1)!=0)return;
        closed=true;sink=null;socket.Close();
    }
}

// RFC 8489 Binding, IPv4 XOR-MAPPED-ADDRESS. A single caller-specified
// discovery endpoint, no redirects, scanning, relay or port guesses.
static class StunDiscovery {
#if DIRECT_TEST
    internal static bool AllowLoopback;
#endif
    static bool Allowed(IPAddress ip,int port){
        if(port<1024 || port>65535 || ip.AddressFamily!=AddressFamily.InterNetwork)return false;
#if DIRECT_TEST
        if(AllowLoopback && ip.Equals(IPAddress.Loopback))return true;
#endif
        var a=ip.GetAddressBytes();
        switch(a[0]){
            case 0:case 10:case 127:return false;
            case 100:return a[1]<64 || a[1]>127;
            case 169:return a[1]!=254;
            case 172:return a[1]<16 || a[1]>31;
            case 192:return a[1]!=168 && a[1]!=0 && !(a[1]==88 && a[2]==99);
            case 198:return a[1]!=18 && a[1]!=19 && !(a[1]==51 && a[2]==100);
            case 203:return !(a[1]==0 && a[2]==113);
            default:return a[0]<224;
        }
    }
    internal static IPEndPoint ParseCandidate(byte[] bytes){
        if(bytes==null || bytes.Length!=6)return null;
        var ip=new IPAddress(new[]{bytes[0],bytes[1],bytes[2],bytes[3]});
        int port=bytes[4]*256+bytes[5];
        return Allowed(ip,port)?new IPEndPoint(ip,port):null;
    }
    static IPEndPoint Destination(string label){
        var words=label.Trim().Split(':');int port=3478;
        if(words.Length>2 || words.Length==2 && !int.TryParse(words[1],out port) ||
            port<1024 || port>65535 || String.IsNullOrEmpty(words[0]))return null;
        IPAddress ip;
        if(IPAddress.TryParse(words[0],out ip))return Allowed(ip,port)?new IPEndPoint(ip,port):null;
        if(Uri.CheckHostName(words[0])!=UriHostNameType.Dns)return null;
        return null; // Native STUN uses an explicitly supplied numeric IPv4, never DNS.
    }
    static int U16(byte[] data,int p){return 256*data[p]+data[p+1];}
    internal static byte[] Mapped(byte[] data,int size,byte[] query){
        if(size<20 || size%4!=0 || U16(data,0)!=0x101 || U16(data,2)!=size-20)return null;
        for(int i=4;i<20;i++)if(query[i]!=data[i])return null;
        byte[] mapped=null;
        for(int p=20;p<size;){
            if(size-p<4)return null;int tag=U16(data,p),length=U16(data,p+2);p+=4;
            if(p+length>size)return null;
            if(tag==0x20){
                if(length!=8 || data[p+1]!=1 || mapped!=null)return null;
                mapped=new byte[6];
                for(int j=0;j<6;j++)mapped[(j+4)%6]=(byte)(data[p+2+j]^query[4+(j<2?j:j-2)]);
            }
            p+=(length+3)&~3;
        }
        return ParseCandidate(mapped)==null?null:mapped;
    }
    internal static byte[] Probe(string name,RouteChoice route,out Socket udp){
        udp=null;var server=Destination(name);if(server==null || route==null)return null;
        DirectNet.Check(route,server.Address);
        udp=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);
        udp.ExclusiveAddressUse=true;DirectNet.Pin(udp,route);
        udp.Bind(new IPEndPoint(route.Address,0));udp.SendTimeout=100;udp.ReceiveTimeout=250;
        byte[] request=new byte[20],response=new byte[1500];
        using(var rng=RandomNumberGenerator.Create())rng.GetBytes(request);
        new byte[]{0,1,0,0,0x21,0x12,0xa4,0x42}.CopyTo(request,0);
        var timer=Stopwatch.StartNew();
        long next=0;
        while(timer.ElapsedMilliseconds<1800){
            if(timer.ElapsedMilliseconds>=next){DirectNet.Check(route,server.Address);udp.SendTo(request,server);next=next==0?500:next+1000;}
            EndPoint from=new IPEndPoint(IPAddress.Any,0);
            try{
                int size=udp.ReceiveFrom(response,ref from);
                if(!server.Equals(from))continue;
                var mapped=Mapped(response,size,request);if(mapped!=null)return mapped;
            }catch(SocketException ex){if(ex.SocketErrorCode!=SocketError.TimedOut)return null;}
        }
        return null;
    }
}
