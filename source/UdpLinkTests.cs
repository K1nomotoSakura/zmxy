#if DIRECT_TEST
// Build alongside Coop.cs, DirectNet.cs, UdpLink.cs, Library.cs and RoomUI.cs
// with /define:DIRECT_TEST /main:UdpLinkTests. Loopback only, no game or save.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

static class UdpLinkTests {
    static string stun;
    static void Stun(){
        Assert(StunDiscovery.ParseCandidate(new byte[]{127,0,0,1,35,8})==null,"accepted loopback");
        Assert(StunDiscovery.ParseCandidate(new byte[]{192,168,1,1,99,8})==null,"accepted private IP");
        Assert(StunDiscovery.ParseCandidate(new byte[]{8,8,8,8,0,53})==null,"accepted privileged port");
        Assert(StunDiscovery.ParseCandidate(new byte[]{8,8,8,8,30,53})!=null,"expected public endpoint");
        StunDiscovery.AllowLoopback=true;
        using(var fixture=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
            stun=fixture.Client.LocalEndPoint.ToString();
            Round(IPAddress.Loopback,"single-consent");
            Assert(fixture.Available==0,"unilateral STUN exposure");
            var t=new Thread(new ThreadStart(delegate{
                for(int i=0;i<2;i++){
                    IPEndPoint sender=null;
                    var req=fixture.Receive(ref sender);
                    var reply=new byte[32];req.CopyTo(reply,0);
                    reply[0]=1;reply[3]=12;
                    reply[21]=32;reply[23]=8;reply[25]=1;
                    reply[26]=(byte)((sender.Port>>8)^0x21);
                    reply[27]=(byte)(sender.Port^0x12);
                    for(int j=0;j<4;j++)reply[28+j]=(byte)(sender.Address.GetAddressBytes()[j]^req[4+j]);
                    reply[15]^=1;Assert(StunDiscovery.Mapped(reply,32,req)==null,"transaction mismatch");
                    fixture.Send(reply,reply.Length,sender);
                    reply[15]^=1;fixture.Send(reply,reply.Length,sender);
                }
            })){IsBackground=true};t.Start();
            Round(IPAddress.Loopback,"stun");
            Assert(t.Join(3000),"STUN not completed");
            Round(IPAddress.Loopback,"stun-timeout");
        }
        StunDiscovery.AllowLoopback=false;
    }
    static void Assert(bool ok,string message){if(!ok)throw new Exception(message);}
    static byte[] Batch(int s){
        return Encoding.UTF8.GetBytes("{\"items\":[{\"s\":"+s+",\"m\":32,\"e\":1}],\"proto\":171,\"ready\":true}");
    }
    static void Order(){
        var rng=new Random(5);
        for(int attempt=0;attempt<100;attempt++){
            var tx=new InputLane();var rx=new InputLane();
            var tls=new Queue<byte[]>();var udp=new List<byte[]>();
            var expected=new List<string>();var got=new List<string>();
            Action<byte[]> write=b=>got.Add(Convert.ToBase64String(b));
            for(int i=1;i<=160;i++){
                var d=i%13==0?Encoding.UTF8.GetBytes("{\"proto\":171,\"ready\":true,\"items\":[{\"s\":"+i+",\"m\":0},{\"loaded\":1,\"area\":1,\"part\":2}]}"):Batch(i);
                expected.Add(Convert.ToBase64String(d));
                tls.Enqueue(d);
                var dup=tx.Preview(d);
                Assert((i%13==0)==(dup==null),"wrong input/control classification");
                if(dup!=null && rng.Next(3)>0)udp.Add(dup);
                if(udp.Count>0 && rng.Next(5)!=0){
                    int k=rng.Next(udp.Count);
                    rx.Accelerate(udp[k],write);rx.Accelerate(udp[k],write);
                    udp.RemoveAt(k);
                }
                if(tls.Count>rng.Next(6))rx.Reliable(tls.Dequeue(),write);
            }
            while(tls.Count>0)rx.Reliable(tls.Dequeue(),write);
            foreach(var p in udp)rx.Accelerate(p,write);
            Assert(expected.Count==got.Count,"lost or doubled input");
            for(int i=0;i<got.Count;i++)Assert(expected[i]==got[i],"out-of-order input");
            Assert(rx.Early>0,"no UDP input");
        }
        Console.WriteLine("16000 mixed batches in order, no duplicates or missing inputs after simulated loss, reordering and replay");
    }
    static void Round(IPAddress ip,string mode){
        var direct=mode=="direct"?new RouteChoice(ip,DirectNet.Best(ip),"loop"):null;
        UdpLink server=null;
        var ready=new ManualResetEvent(false);var early=new ManualResetEvent(false);
        using(var reserve=new UdpClient(new IPEndPoint(ip,0)))
        using(var r=new Room(ip,0,direct)){
            if(mode.StartsWith("stun") || mode=="single-consent"){r.StunServer=stun;r.StunRoute=new RouteChoice(ip,DirectNet.Best(ip),"test");}
            int reserved=((IPEndPoint)reserve.Client.LocalEndPoint).Port;
            if(mode=="occupied")r.UdpPort=reserved;
            int count=0;
            Action<byte[]> consume=delegate(byte[] data){
                if(Convert.ToBase64String(data)==Convert.ToBase64String(Batch(1))){
                    Interlocked.Increment(ref count);early.Set();
                }
            };
            r.RunMatch=(tls,h,log)=>{
                server=UdpLink.For(tls);
                if(server!=null)server.SetReceiver(consume);
                ready.Set();var rd=new BinaryReader(tls);
                byte[] data=rd.ReadBytes(rd.ReadInt32());
                if(server==null)consume(data);else server.ReceiveTcp(data,consume);
                tls.WriteByte(55);tls.ReadByte();
            };
            var t=new Thread(r.Serve){IsBackground=true};t.Start();
            using(var g=new Guest()){
                if(mode.StartsWith("stun")){g.StunServer=stun;g.StunRoute=new RouteChoice(ip,DirectNet.Best(ip),"test");}
                if(mode=="forced")g.UdpPort=0;
                if(mode=="unreachable")g.UdpPort=reserved;
                g.Connect(ip.ToString(),r.Port,r.Code,direct,false);
                Assert(ready.WaitOne(3000),"host not ready");
                var client=UdpLink.For(g.Link);
                if(mode=="occupied" || mode=="forced" || mode=="single-consent" || mode=="stun-timeout")Assert(client==null && server==null,"fallback failed");
                else if(mode=="unreachable"){
                    Thread.Sleep(3250);Assert(!client.Online && client.Summary().Contains("TCP"),"unreachable UDP fallback failed");
                    client.SendInput(Batch(1));
                }else{
                    Assert(SpinWait.SpinUntil(()=>client.Online&&server.Online,4000),"probe failed");
                    client.SendInput(Batch(1));
                    Assert(early.WaitOne(1500)&&server.Early==1,"no accelerated delivery");
                    Console.WriteLine(server.Summary());
                }
                var w=new BinaryWriter(g.Link);var b=Batch(1);w.Write(b.Length);w.Write(b);
                Assert(g.Link.ReadByte()==55 && count==1,"TLS fallback or dedup failed");
                g.Link.WriteByte(42);
            }
            Assert(t.Join(3000),"room exit");
            Console.WriteLine(ip+" "+mode+" passed");
        }
    }
    public static void Main(){
        Order();Stun();
        Round(IPAddress.Loopback,"normal");
        Round(IPAddress.Loopback,"direct");
        Round(IPAddress.IPv6Loopback,"direct");
        Round(IPAddress.Loopback,"forced");
        Round(IPAddress.Loopback,"occupied");
        Round(IPAddress.Loopback,"unreachable");
    }
}
#endif
