using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

sealed class RouteChoice {
    internal readonly IPAddress Address;
    internal readonly int Index;
    internal readonly string Name;
    internal RouteChoice(IPAddress address,int index,string name){Address=address;Index=index;Name=name;}
    public override string ToString(){return Name+"  ·  "+Address;}
}

static class DirectNet {
    // Win32 MIB_IF_ROW2 with the native default alignment. 257 UTF-16 code
    // units for each string; IF_MAX_PHYS_ADDRESS_LENGTH is 32.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    internal struct IfRow {
        public ulong Luid;
        public uint Index;
        public Guid Guid;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=257)]public string Alias;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=257)]public string Description;
        public uint AddressLength;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] Address;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] PermanentAddress;
        public uint Mtu,Type,Tunnel,Media,PhysicalMedium,Access,Direction;
        public byte Flags;
        public uint Oper,Admin,MediaConnect;
        public Guid NetworkGuid;
        public uint Connection;
        public ulong TxSpeed,RxSpeed,InOctets,InUcastPkts,InNUcastPkts,InDiscards,InErrors,InUnknownProtos,InUcastOctets,InMulticastOctets,InBroadcastOctets,OutOctets,OutUcastPkts,OutNUcastPkts,OutDiscards,OutErrors,OutUcastOctets,OutMulticastOctets,OutBroadcastOctets,OutQLen;
    }
    [DllImport("iphlpapi.dll",ExactSpelling=true)]
    static extern uint GetIfEntry2(ref IfRow row);
    [DllImport("iphlpapi.dll",ExactSpelling=true)]
    static extern uint GetBestInterfaceEx(byte[] destination,out uint index);
    static bool ExcludedTransition(IPAddress a){
        if(a.AddressFamily!=AddressFamily.InterNetworkV6)return false;
        var b=a.GetAddressBytes();return b[0]==0x20 && b[1]==0x02; // 6to4
    }
    internal static bool Hardware(int index){
        if(index<=0)return false;
        var row=new IfRow{Index=(uint)index,Alias="",Description="",Address=new byte[32],PermanentAddress=new byte[32]};
        var error=GetIfEntry2(ref row);
        return error==0 && row.Oper==1 && (row.Flags&1)!=0 && (row.Flags&2)==0 && row.Tunnel==0 &&
            (row.Type==6 || row.Type==71 || row.Type==243 || row.Type==244);
    }
    internal static bool HardwareOrTest(int index,IPAddress address){
#if DIRECT_TEST
        if(IPAddress.IsLoopback(address) && Best(address)==index)return true;
#endif
        return Hardware(index);
    }
    static int Index(NetworkInterface nic,AddressFamily family){
        try{
            var props=nic.GetIPProperties();
            return family==AddressFamily.InterNetwork ? props.GetIPv4Properties().Index : props.GetIPv6Properties().Index;
        }catch(NetworkInformationException){return -1;}catch(NullReferenceException){return -1;}
    }
    static bool ValidLocal(IPAddress a){
        if(IPAddress.IsLoopback(a) || a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any) || a.IsIPv4MappedToIPv6)return false;
        if(a.AddressFamily==AddressFamily.InterNetwork){var b=a.GetAddressBytes();return b[0]!=0 && b[0]<224 && !(b[0]==169 && b[1]==254);}
        if(a.AddressFamily==AddressFamily.InterNetworkV6){var b=a.GetAddressBytes();bool compatible=true;for(int i=0;i<12;i++)if(b[i]!=0)compatible=false;if(compatible)return false;}
        return a.AddressFamily==AddressFamily.InterNetworkV6 && !a.IsIPv6Multicast && !a.IsIPv6SiteLocal && !a.IsIPv6LinkLocal && !a.IsIPv6Teredo && !ExcludedTransition(a);
    }
    internal static List<RouteChoice> Choices(){
        var items=new List<RouteChoice>();
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
            if(nic.OperationalStatus!=OperationalStatus.Up)continue;
            foreach(var u in nic.GetIPProperties().UnicastAddresses){
                var a=u.Address;int index=Index(nic,a.AddressFamily);
                if(!ValidLocal(a) || index<=0 || !Hardware(index))continue;
                if(u.DuplicateAddressDetectionState!=DuplicateAddressDetectionState.Preferred)continue;
                items.Add(new RouteChoice(a,index,nic.Name));
            }
        }
        return items;
    }
    internal static List<IPAddress> RelayChoices(){
        var items=new List<IPAddress>{IPAddress.Loopback,IPAddress.IPv6Loopback};
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
            if(nic.OperationalStatus!=OperationalStatus.Up)continue;
            foreach(var ua in nic.GetIPProperties().UnicastAddresses){
                var a=ua.Address;
                if(!IPAddress.IsLoopback(a) && ValidLocal(a) && !items.Contains(a))items.Add(a);
            }
        }
        return items;
    }
    internal static string InterfaceName(int index,AddressFamily family){
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())
            if(Index(nic,family)==index)return nic.Name;
        return "接口 #"+index;
    }
    internal static bool TunnelPresent(){
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
            if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
            var v4=Index(nic,AddressFamily.InterNetwork);var v6=Index(nic,AddressFamily.InterNetworkV6);
            if((v4>0 || v6>0) && !Hardware(v4) && !Hardware(v6))return true;
        }
        return false;
    }
    internal static int Best(IPAddress remote){
        var s=new IPEndPoint(remote,0).Serialize();var bytes=new byte[s.Size];
        for(int i=0;i<s.Size;i++)bytes[i]=s[i];
        uint index;uint error=GetBestInterfaceEx(bytes,out index);
        if(error!=0 || index==0)throw new IOException("系统无法为对端 IP 确定路由（错误 "+error+"）。请检查网络及对应 IP 版本。");
        return (int)index;
    }
    static bool ValidPeer(IPAddress remote){
#if DIRECT_TEST
        if(IPAddress.IsLoopback(remote))return true;
#endif
        return ValidLocal(remote);
    }
    internal static IPAddress ParsePeer(string text){
        text=text.Trim();if(text.Length>=2 && text[0]=='[' && text[text.Length-1]==']')text=text.Substring(1,text.Length-2);
        IPAddress remote;
        if(!IPAddress.TryParse(text,out remote) || !ValidPeer(remote))throw new IOException("直连只接受 IPv4/IPv6 数字 IP 地址（IPv6 可加方括号），不解析域名、不使用代理。端口单独填写。");
        // .NET accepts hex or shorthand IPv4; only conventional dotted decimal.
        if(remote.AddressFamily==AddressFamily.InterNetwork && remote.ToString()!=text)throw new IOException("请填写四段十进制 IPv4 地址，不使用缩写。");
        return remote;
    }
    internal static void VerifyLocal(RouteChoice local){
        if(local==null)throw new IOException("未选择已连接的物理网卡。");
#if DIRECT_TEST
        if(IPAddress.IsLoopback(local.Address) && Best(local.Address)==local.Index)return;
#endif
        if(!Hardware(local.Index))throw new IOException("已选网卡不是在线的物理网卡，请重新选择。");
        foreach(var c in Choices())if(c.Index==local.Index && c.Address.Equals(local.Address))return;
        throw new IOException("本机 IP 已变化，请关闭连接并重新选择网卡。");
    }
    internal static void Check(RouteChoice local,IPAddress remote){
        if(local==null)throw new IOException("未选择已连接的物理网卡。");
        if(local.Address.AddressFamily!=remote.AddressFamily)throw new IOException("本机与好友使用的 IP 版本不同，请改用同一地址族。");
        VerifyLocal(local);
#if DIRECT_TEST
        if(IPAddress.IsLoopback(local.Address) && IPAddress.IsLoopback(remote) && Best(remote)==local.Index)return;
#endif
        int route=Best(remote);
        if(route!=local.Index || !Hardware(route))throw new IOException("阻止直连：到对端的系统路由经 "+InterfaceName(route,remote.AddressFamily)+"，不是所选物理网卡 "+local.Name+"。请在 VPN 中为对端地址或 Coop.exe 设置直连分流后重试；不会自动切换到虚拟网卡。");
    }
    internal static void Pin(Socket socket,RouteChoice local){
        // Both sockopts use 31, with distinct byte order per Microsoft Winsock.
        var v4=socket.AddressFamily==AddressFamily.InterNetwork;
        if(!v4 && socket.AddressFamily!=AddressFamily.InterNetworkV6)throw new IOException("不支持的地址族");
        var level=v4?SocketOptionLevel.IP:SocketOptionLevel.IPv6;
        socket.SetSocketOption(level,(SocketOptionName)31,v4?IPAddress.HostToNetworkOrder(local.Index):local.Index);
        // Getsockopt returns the IPv4 interface index in host order.
        var actual=(int)socket.GetSocketOption(level,(SocketOptionName)31);
        if(actual!=local.Index && (!v4 || IPAddress.NetworkToHostOrder(actual)!=local.Index))throw new IOException("系统未接受物理接口绑定，已阻止直连。");
    }
    internal static void VerifySocket(TcpClient client,RouteChoice local,IPAddress remote){
        var actual=(IPEndPoint)client.Client.LocalEndPoint;
        var peer=(IPEndPoint)client.Client.RemoteEndPoint;
        if(actual==null || peer==null || !actual.Address.Equals(local.Address) || !peer.Address.Equals(remote))throw new IOException("连接实际地址与指定地址不符，已阻止直连。");
        Check(local,remote);
    }
    internal static string Endpoint(IPAddress ip,int port){return (ip.AddressFamily==AddressFamily.InterNetworkV6?"["+ip+"]":ip.ToString())+":"+port;}
    internal static string Rtt(Socket socket){
        try{
            // TCP_INFO_v0, SIO_TCP_INFO. Do not estimate RTT using game ACK.
            byte[] buffer=new byte[256];
            int len=socket.IOControl(unchecked((int)0xD8000027),new byte[4],buffer);
            if(len<28)return "--";
            return (BitConverter.ToUInt32(buffer,20)/1000.0).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" ms";
        }catch(SocketException){return "--";}catch(ObjectDisposedException){return "--";}
    }
}
