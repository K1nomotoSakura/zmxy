using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;

sealed class Lobby : Form {
    readonly ComboBox mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
    readonly ComboBox bind=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
    readonly TextBox address=new TextBox(),code=new TextBox(),port=new TextBox{Text="28630"};
    readonly Button create=new Button(),join=new Button(),copy=new Button(),probe=new Button(),refresh=new Button();
    readonly Label status=new Label(),diag=new Label(),hint=new Label(),adapterLabel=new Label(),addrHint=new Label();
    readonly CheckBox confirm=new CheckBox();
    readonly TextBox udp=new TextBox(),udpName=new TextBox(),publicPort=new TextBox(),publicUdp=new TextBox();
    readonly Button invite=new Button(),paste=new Button();
    readonly CheckBox punch=new CheckBox();
    readonly ComboBox punchNic=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
    readonly TextBox stun=new TextBox();readonly Label stunHint=new Label();
    Room room;
    Guest guest;
    bool closing,inGame;
    bool Direct {get{return mode.SelectedIndex==0;}}
    T Add<T>(T c,string text,int x,int y,int w,int h) where T:Control{
        c.Text=text;c.SetBounds(x,y,w,h);
        if(c is Button){
            c.BackColor=Color.FromArgb(159,54,39);c.ForeColor=Color.White;
            ((Button)(object)c).FlatStyle=FlatStyle.Flat;
        }
        Controls.Add(c);return c;
    }
    void SetControls(bool idle){
        mode.Enabled=bind.Enabled=port.Enabled=address.Enabled=confirm.Enabled=refresh.Enabled=idle;
        udp.Enabled=paste.Enabled=idle;udpName.Enabled=address.Enabled=idle || room!=null && !inGame;
        publicPort.Enabled=publicUdp.Enabled=invite.Enabled=room!=null && !inGame;
        punch.Enabled=idle;punchNic.Enabled=stun.Enabled=idle && punch.Checked;
        join.Enabled=idle;probe.Enabled=idle && Direct;create.Enabled=idle || room!=null && !inGame;
        copy.Enabled=room!=null && !inGame;
    }
    void LoadAdapters(){
        var previous=bind.SelectedItem as RouteChoice;
        bind.Items.Clear();
        if(Direct){
            foreach(var it in DirectNet.Choices())bind.Items.Add(it);
            if(previous!=null)for(int i=0;i<bind.Items.Count;i++){var c=bind.Items[i] as RouteChoice;if(c!=null && c.Address.Equals(previous.Address) && c.Index==previous.Index){bind.SelectedIndex=i;break;}}
            // Do not silently enable a public listener by selecting a physical NIC.
            adapterLabel.Text="双方各选自己的物理网卡（仅网卡实际 IPv4 / IPv6 地址）";
            hint.Text="直接连接房主，无中继、无域名解析或应用代理。必须先有可达的真实 IP；不自动打洞或开放路由器。";
            addrHint.Text="房主可达 IP（公网 IPv4 / IPv6 / 同局域网），端口单独填写。";
            confirm.Text="我已确认 Coop.exe / 对端 IP 不走 VPN，且主动允许本次开房监听或连接";
            confirm.Visible=true;confirm.Checked=false;probe.Visible=true;
            status.Text=bind.Items.Count==0?"没有在线的可用物理网卡或该网卡未获IP。请检查本机网络。":"请选择真实网卡地址，再勾选确认。";
            diag.Text=DirectNet.TunnelPresent()?"检测到活动虚拟/隧道网卡。程序会拒绝经过它的路由；VPN若通过WFP劫持，必须手动分流。":"未发现活动虚拟网卡；仍无法证明系统级 VPN/WFP 或上游线路未代理。";
        }else{
            foreach(var it in DirectNet.RelayChoices())bind.Items.Add(it.ToString());
            if(bind.Items.Count>0)bind.SelectedIndex=0;
            adapterLabel.Text="房主监听地址（原IPv4/IPv6兼容连接）";
            hint.Text="仅 TCP 穿透时 UDP 填 0。双隧道时，房主填本地端口，好友填对应的公网端口。";
            addrHint.Text="好友填写房主地址或穿透域名，端口单独填写。";
            confirm.Visible=false;confirm.Checked=false;probe.Visible=false;
            status.Text="原兼容模式：穿透在本机运行时，默认监听 127.0.0.1。";
            diag.Text="兼容模式未限制 VPN/虚拟接口，不能保证不走代理。";
        }
        udp.Text=Direct?"":"0";udpName.Clear();publicPort.Clear();publicUdp.Clear();
        udpName.Visible=!Direct;
        punch.Checked=false;punch.Visible=punchNic.Visible=stun.Visible=stunHint.Visible=!Direct;
        punchNic.Items.Clear();
        if(!Direct)foreach(var c in DirectNet.Choices())if(c.Address.AddressFamily==AddressFamily.InterNetwork)punchNic.Items.Add(c);
        SetControls(true);
    }
    public Lobby(){
        Font=new Font("Microsoft YaHei UI",10);
        BackColor=Color.FromArgb(248,244,234);ForeColor=Color.FromArgb(32,55,51);
        Text="造梦西游 3 · 双端联机 1.7.0";ClientSize=new Size(760,750);
        StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        AutoScaleMode=AutoScaleMode.Dpi;
        Add(new Label(),"大闹天庭篇  /  双端联机",24,18,680,40).Font=new Font(Font.FontFamily,18,FontStyle.Bold);
        Add(new Label(),"联机方式",25,68,115,28);
        Add(mode,"",142,65,335,31);mode.Items.Add("房主直连（物理网卡 · IPv4/IPv6）");mode.Items.Add("穿透 / 虚拟局域网");
        Add(hint,"",26,111,710,42);
        Add(adapterLabel,"",26,160,675,26);
        Add(bind,"",26,191,463,34);Add(refresh,"刷新网卡",501,191,126,34);
        Add(new Label(),"TCP端口",26,239,120,29);Add(port,"28630",150,235,116,30);
        Add(create,"创建房间",478,236,249,39);
        Add(addrHint,"",26,286,700,29);
        Add(address,"",26,315,462,33);Add(join,"加入房间",501,312,225,40);
        Add(new Label(),"房间码（仅私发给可信好友；联机档将发送给对方）",26,365,660,28);
        Add(code,"",26,395,565,33);Add(copy,"复制",611,393,116,37);
        Add(new Label(),"UDP 端口",280,239,92,29);Add(udp,"",374,235,92,30);
        Add(udpName,"",26,436,280,30);
        var udpHint=Add(new Label(),"UDP 地址（可留空沿用上方地址）",315,440,407,26);mode.SelectedIndexChanged+=delegate{udpHint.Visible=!Direct;};
        Add(confirm,"",26,434,703,37);confirm.BringToFront();
        Add(new Label(),"邀请端口 TCP / UDP",26,481,171,27);
        Add(publicPort,"",202,477,81,30);Add(publicUdp,"",292,477,81,30);
        Add(invite,"复制邀请",389,474,155,37);Add(paste,"粘贴邀请",554,474,173,37);
        Add(new Label(),"房主可在地址栏填对外地址后复制邀请。UDP 留空同 TCP，填 0 关闭。",26,519,710,27);
        Add(probe,"测试直连（不发存档）",488,62,240,37);
        Add(punch,"可选 UDP 打洞（双方同意向自选STUN公开IP/端口，已分流）",26,549,710,28);
        Add(punchNic,"",26,581,340,31);Add(stun,"",374,581,221,31);
        Add(stunHint,"物理IPv4网卡 / 自选公网STUN数字IPv4:端口（不会自动使用服务）",26,615,710,24);
        Add(diag,"",26,642,712,47);
        Add(status,"",26,692,712,50);
        punch.CheckedChanged+=delegate{
            punchNic.Enabled=stun.Enabled=punch.Checked && mode.Enabled;
            if(punch.Checked && udp.Text=="0")udp.Text="";
        };
        mode.SelectedIndexChanged+=delegate{LoadAdapters();};
        refresh.Click+=delegate{LoadAdapters();};
        mode.SelectedIndex=0;
        create.Click+=delegate{
            if(room!=null){if(!room.Admitted)StopRoom();return;}
            try{
                var dc=GetDirect();var ip=dc!=null?dc.Address:IPAddress.Parse(bind.Text);
                int chosenPort=Port();
                int up=ParseUdp(udp.Text);
                var punchRoute=GetPunch();
                var r=new Room(ip,chosenPort,dc){UdpPort=up,StunRoute=punchRoute,StunServer=punchRoute==null?"":stun.Text.Trim()};room=r;
                publicPort.Text=chosenPort.ToString();publicUdp.Text=(up<0?chosenPort:up).ToString();
                if(address.Text.Trim().Length==0 && !IPAddress.IsLoopback(ip))address.Text=ip.ToString();
                r.Status=delegate(string msg){RoomReport(r,msg);};
                r.Diagnostic=delegate(string msg){Post(delegate{if(room==r)diag.Text=msg;});};
                code.Text=r.Code;code.ReadOnly=true;SetControls(false);create.Text="关闭房间";
                status.Text="等待好友连接 · 监听 "+DirectNet.Endpoint(ip,chosenPort)+"。";
                diag.Text=dc!=null?"物理网卡 "+dc.Name+"；好友填写可达的房主 IP。路由未确认前不会分享存档。":"兼容连接 · 如经穿透，本机监听地址并不是好友需要填写的公网地址。";
                new Thread(r.Serve){IsBackground=true}.Start();
            }catch(Exception e){SetControls(true);status.Text=e.GetBaseException().Message;}
        };
        copy.Click+=delegate{try{Clipboard.SetText(code.Text);status.Text="已复制房间码。请私发给好友，另告知可达IP和端口。";}catch{status.Text="请手动选中并复制房间码。";}};
        invite.Click+=delegate{
            try{
                string target=address.Text.Trim(),other=Direct?"":udpName.Text.Trim();
                ValidateHost(target);if(other.Length>0)ValidateHost(other);
                int tcp=ParseTcp(publicPort.Text),up=ParseUdp(publicUdp.Text);
                if(ParseUdp(udp.Text)==0 && up!=0)throw new IOException("本房间没有启用 UDP。");
                Clipboard.SetText(String.Join("|",new[]{ "ZM17",Direct?"D":"F",target,tcp.ToString(),other,(up<0?tcp:up).ToString(),code.Text }));
                status.Text="已复制邀请，包含房间码与地址。请只私发给可信好友。";
            }catch(Exception e){status.Text=e.Message;}
        };
        paste.Click+=delegate{
            try{
                string[] fields=Clipboard.GetText().Trim().Split('|');
                if(fields.Length!=7 || fields[0]!="ZM17" || fields[1]!="D" && fields[1]!="F" ||
                   fields[6].Length!=64 || Convert.FromBase64String(fields[6]).Length!=48)throw new IOException("邀请格式不正确。");
                ValidateHost(fields[2]);if(fields[4]!="")ValidateHost(fields[4]);
                ParseTcp(fields[3]);ParseUdp(fields[5]);
                mode.SelectedIndex=fields[1]=="D"?0:1;confirm.Checked=false;punch.Checked=false;
                address.Text=fields[2];port.Text=fields[3];udpName.Text=fields[4];udp.Text=fields[5];code.Text=fields[6];
                status.Text="已填入邀请，请核对目标地址和端口。打洞需双方另行主动勾选配置。";
            }catch(Exception){status.Text="邀请无效，请让房主重新复制完整邀请。";}
        };
        join.Click+=delegate{Connect(false);};
        probe.Click+=delegate{Connect(true);};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(inGame || room!=null && room.Admitted){e.Cancel=true;status.Text="请先保存并关闭本地游戏窗口。";return;}
            closing=true;
        };
        FormClosed+=delegate{if(room!=null)room.Dispose();if(guest!=null)guest.Dispose();};
    }
    RouteChoice GetDirect(){
        if(!Direct)return null;
        var dc=bind.SelectedItem as RouteChoice;
        if(dc==null)throw new IOException("请先选择自己的物理网卡。");
        if(!confirm.Checked)throw new IOException("请先确认本次连接已设置VPN直连分流，或没有VPN代理。");
#if DIRECT_TEST
        if(IPAddress.IsLoopback(dc.Address))return dc;
#endif
        if(!DirectNet.Hardware(dc.Index))throw new IOException("网卡已变化，点击刷新网卡。");
        return dc;
    }
    RouteChoice GetPunch(){
        if(Direct || !punch.Checked)return null;
        if(ParseUdp(udp.Text)==0)throw new IOException("尝试打洞时，UDP 端口不能填0（留空即可）。");
        var route=punchNic.SelectedItem as RouteChoice;
        if(route==null)throw new IOException("打洞需明确选择自己的物理IPv4网卡。");
        var words=stun.Text.Trim().Split(':');IPAddress ip;int stPort=3478;
        if(words.Length>2 || words.Length==2 && !Int32.TryParse(words[1],out stPort) ||
            stPort<1024 || stPort>65535 || !IPAddress.TryParse(words[0],out ip) ||
            ip.AddressFamily!=AddressFamily.InterNetwork || ip.ToString()!=words[0])
            throw new IOException("请填写你同意使用的STUN服务器数字IPv4:端口，不提供默认服务器。");
        DirectNet.Check(route,ip);return route;
    }
    void Connect(bool onlyProbe){
        try{
            var dc=GetDirect();var name=address.Text.Trim();var token=code.Text;var n=Port();
            if(!Direct && udpName.Text.Trim().Length>0)ValidateHost(udpName.Text.Trim());
            if(name.Length==0 || token.Trim().Length!=64)throw new IOException("请填房主地址及完整 64 位房间码。");
            if(dc!=null)DirectNet.Check(dc,DirectNet.ParsePeer(name));
            var punchRoute=GetPunch();
            var g=new Guest{UdpPort=ParseUdp(udp.Text),UdpHost=Direct?"":udpName.Text.Trim(),StunRoute=punchRoute,StunServer=punchRoute==null?"":stun.Text.Trim()};guest=g;SetControls(false);create.Enabled=false;status.Text="正在建立认证连接…";
            g.Diagnostic=delegate(string msg){Post(delegate{if(guest==g)diag.Text=msg;});};
            new Thread(new ThreadStart(delegate{
                try{
                    g.Connect(name,n,token,dc,onlyProbe);
                    if(onlyProbe){
                        string result="直连测试通过，TLS往返中位 "+g.ProbeRtt+"，未启动游戏或发送存档。";
                        Post(delegate{if(guest==g){status.Text=result;guest=null;SetControls(true);}});
                    }else{
                        Post(delegate{if(guest==g){inGame=true;status.Text="已认证，正在启动游戏…";}});
                        Match.Run(g.Link,false,delegate(string msg){Post(delegate{if(guest==g){inGame=msg.StartsWith("双端已启动");status.Text=msg;}});});
                        Post(delegate{if(guest==g){guest=null;inGame=false;SetControls(true);}});
                    }
                }catch(Exception ex){Post(delegate{if(guest==g){guest=null;inGame=false;SetControls(true);status.Text=ex.GetBaseException().Message;}});}
                finally{g.Dispose();}
            })){IsBackground=true}.Start();
        }catch(Exception e){status.Text=e.GetBaseException().Message;SetControls(true);}
    }
    void StopRoom(){
        var r=room;if(r==null)return;room=null;r.Dispose();
        code.Clear();code.ReadOnly=false;inGame=false;SetControls(true);create.Text="创建房间";status.Text="房间已关闭，旧房间码失效。";
    }
    static void ValidateHost(string value){
        if(value.Length>253 || Uri.CheckHostName(value)==UriHostNameType.Unknown)throw new IOException("请在地址栏填入可达的主机 IP 或穿透域名，不带端口。");
    }
    static int ParseUdp(string value){
        if(String.IsNullOrWhiteSpace(value))return -1;
        int n;if(!Int32.TryParse(value,out n) || n<0 || n>65535)throw new IOException("UDP 端口范围为 0–65535。");
        return n;
    }
    int Port(){return ParseTcp(port.Text);}
    static int ParseTcp(string value){int p;if(!int.TryParse(value,out p)||p<1||p>65535)throw new IOException("请输入有效的 TCP 端口（1–65535）。");return p;}
    void Post(Action a){if(closing || IsDisposed)return;try{BeginInvoke(a);}catch(InvalidOperationException){}}
    void RoomReport(Room source,string msg){
        Post(delegate{
            if(room!=source)return;
            inGame=msg.StartsWith("双端已启动");status.Text=msg;
            if(inGame){create.Enabled=copy.Enabled=invite.Enabled=publicPort.Enabled=publicUdp.Enabled=address.Enabled=udpName.Enabled=false;}
            else if(msg.StartsWith("等待")){
                create.Enabled=true;copy.Enabled=true;
            }else{
                StopRoom();status.Text=msg;
            }
        });
    }
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Lobby());
    }
}
