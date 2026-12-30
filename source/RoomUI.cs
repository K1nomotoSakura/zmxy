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
    readonly Button hostTab=new Button(),guestTab=new Button(),advanced=new Button(),done=new Button();
    readonly Label pubTcp=new Label(),pubUdp=new Label(),addrTitle=new Label(),codeTitle=new Label(),tcpTitle=new Label(),udpTitle=new Label(),worldHint=new Label(),extraTitle=new Label(),udpHint=new Label(),privacy=new Label();
    readonly ToolTip tips=new ToolTip();
    readonly Panel paper=new Panel();
    static readonly Color Ink=Color.FromArgb(20,60,60),Paper=Color.FromArgb(249,247,239),Accent=Color.FromArgb(174,64,40),
                          Mist=Color.FromArgb(230,236,228),Muted=Color.FromArgb(81,106,100);
    bool joining,expanded;
    bool Direct {get{return mode.SelectedIndex==0;}}
    static Font TextFace(float size,bool bold=false){
        return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    T Add<T>(T c,string text,int x,int y,int w,int h) where T:Control{
        c.Text=text;c.SetBounds(x,y,w,h);
        if(c is Button){
            var b=(Button)(object)c;
            b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.UseVisualStyleBackColor=false;
            b.Cursor=Cursors.Hand;b.BackColor=Mist;b.ForeColor=Ink;
            if(b==create||b==join||b==invite||b==done){b.BackColor=Accent;b.ForeColor=Color.White;b.Font=TextFace(16,true);}
        }else if(c is Label){
            ((Label)(object)c).TextAlign=ContentAlignment.MiddleLeft;
        }else if(c is TextBox || c is ComboBox){
            c.BackColor=Color.White;c.ForeColor=Ink;
            if(c is ComboBox)((ComboBox)(object)c).FlatStyle=FlatStyle.Flat;
        }
        paper.Controls.Add(c);return c;
    }
    static void ShowGroup(bool show,params Control[] fields){foreach(var c in fields)c.Visible=show;}
    void LayoutPage(){
        bool sharing=room!=null,main=!expanded;
        paper.SuspendLayout();
        hostTab.BackColor=joining?Mist:Ink;guestTab.BackColor=joining?Ink:Mist;
        hostTab.ForeColor=joining?Ink:Color.White;guestTab.ForeColor=joining?Color.White:Ink;
        ShowGroup(main,mode,advanced,hint,privacy);
        ShowGroup(main&&!sharing&&(Direct||!joining),bind,adapterLabel,refresh);
        ShowGroup(main&&!sharing&&Direct,confirm);
        ShowGroup(main&&!sharing,port,tcpTitle);
        ShowGroup(main&&joining&&Direct,probe);
        ShowGroup(main&&(joining||sharing),address,addrTitle,code,codeTitle);
        ShowGroup(main&&sharing,pubTcp,pubUdp,publicPort,publicUdp,copy,invite,addrHint);
        ShowGroup(main&&joining,paste,join);
        ShowGroup(main&&!joining,create);
        worldHint.Visible=main&&(!joining||!Direct);
        worldHint.Top=sharing || joining?adapterLabel.Top:addrTitle.Top+8;
        worldHint.Text=sharing?
            "世界已创建  ·  可直接复制房间码，或补全下方地址后复制完整邀请。":
            joining?"收到完整邀请时，点「粘贴邀请」自动填写。只有房间码时请手动填写地址。":
            Direct?"直连需双方网络可达。房主负责选关和保存进度，好友在自己的电脑上运行游戏。":
            "使用本机穿透时，选 127.0.0.1 并填隧道本地端口。只开了 TCP 隧道时无需设置 UDP。";
        ShowGroup(expanded,done,udp,udpTitle,extraTitle);
        ShowGroup(expanded&&!Direct,udpName,udpHint,punch,punchNic,stun,stunHint);
        addrTitle.Text=sharing?"好友可达的地址":Direct?"房主 IP 地址":"房主 IP 或穿透域名";
        codeTitle.Text=sharing?"当前房间码":"房主提供的房间码";
        code.ReadOnly=sharing||guest!=null;
        create.Text=sharing?"关闭世界":"创建世界";
        create.BackColor=sharing?Mist:Accent;create.ForeColor=sharing?Ink:Color.White;
        create.Left=sharing?addrTitle.Left:join.Left;create.Width=sharing?copy.Width:join.Width;
        privacy.Visible=main&&!sharing;
        advanced.Text=Direct?"网络选项":punch.Checked?"UDP 打洞":udp.Text=="0"?"设置 UDP":"网络选项";
        addrHint.Text=Direct?"确认好友可以通过上方 IP 访问房主。邀请只发给可信好友。":"穿透时填写公网域名和外部端口，邀请只发给可信好友。";
        bool idle=mode.Enabled;
        hostTab.Enabled=guestTab.Enabled=idle&&!expanded;
        if(!hostTab.Enabled){
            hostTab.BackColor=joining?Paper:Mist;guestTab.BackColor=joining?Mist:Paper;
        }
        advanced.Enabled=idle||sharing&&!inGame;
        if(sharing)advanced.Text=Direct?"网络选项":"UDP 地址";
        paper.ResumeLayout();
    }
    void Choose(bool asGuest){
        if(!mode.Enabled||expanded||joining==asGuest)return;
        address.Clear();
        joining=asGuest;confirm.Checked=false;
        if(!joining){code.Clear();udpName.Clear();}
        LayoutPage();
    }
    void SetControls(bool idle){
        mode.Enabled=bind.Enabled=port.Enabled=address.Enabled=confirm.Enabled=refresh.Enabled=idle;
        udp.Enabled=paste.Enabled=idle;udpName.Enabled=address.Enabled=idle || room!=null && !inGame;
        publicPort.Enabled=publicUdp.Enabled=invite.Enabled=room!=null && !inGame;
        punch.Enabled=idle;punchNic.Enabled=stun.Enabled=idle && punch.Checked;
        join.Enabled=idle;probe.Enabled=idle && Direct;create.Enabled=idle || room!=null && !inGame;
        copy.Enabled=room!=null && !inGame;
        LayoutPage();
    }
    static void Landscape(object sender,PaintEventArgs e){
        var g=e.Graphics;var p=(Panel)sender;
        g.ScaleTransform(p.Width/700f,p.Height/96f);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using(var sun=new SolidBrush(Color.FromArgb(240,188,121)))
        using(var far=new SolidBrush(Color.FromArgb(56,99,92)))
        using(var near=new SolidBrush(Color.FromArgb(38,80,76)))
        using(var stroke=new Pen(Color.FromArgb(222,201,155),1.2f)){
            g.FillEllipse(sun,533,15,52,52);
            g.FillPolygon(far,new[]{new Point(294,96),new Point(416,57),new Point(446,64),new Point(508,33),new Point(525,42),new Point(573,65),new Point(625,36),new Point(700,66),new Point(700,96)});
            g.FillPolygon(near,new[]{new Point(337,96),new Point(433,73),new Point(452,79),new Point(526,58),new Point(560,81),new Point(611,58),new Point(627,63),new Point(700,24),new Point(700,96)});
            for(int j=0;j<3;j++){
                int x=445+j*22,y=j==1?21:31;
                g.DrawBezier(stroke,x,y,x+3,y-1,x+6,y+2,x+8,y+5);
                g.DrawBezier(stroke,x+8,y+5,x+9,y+2,x+13,y-2,x+16,y-2);
            }
        }
    }
    void LoadAdapters(){
        var previous=bind.SelectedItem as RouteChoice;
        bind.Items.Clear();
        if(Direct){
            foreach(var it in DirectNet.Choices())bind.Items.Add(it);
            if(previous!=null)for(int i=0;i<bind.Items.Count;i++){var c=bind.Items[i] as RouteChoice;if(c!=null && c.Address.Equals(previous.Address) && c.Index==previous.Index){bind.SelectedIndex=i;break;}}
            // Do not silently enable a public listener by selecting a physical NIC.
            adapterLabel.Text="本机物理网卡";
            confirm.Text="我已确认 Coop.exe / 对端 IP 不走 VPN，且主动允许本次开房监听或连接";
            confirm.Checked=false;
            status.Text=bind.Items.Count==0?"没有在线的可用物理网卡或该网卡未获IP。请检查本机网络。":"请选择真实网卡地址，再勾选确认。";
            diag.Text=DirectNet.TunnelPresent()?"检测到活动虚拟/隧道网卡。程序会拒绝经过它的路由；VPN若通过WFP劫持，必须手动分流。":"未发现活动虚拟网卡；仍无法证明系统级 VPN/WFP 或上游线路未代理。";
        }else{
            foreach(var it in DirectNet.RelayChoices())bind.Items.Add(it.ToString());
            if(bind.Items.Count>0)bind.SelectedIndex=0;
            adapterLabel.Text="房主监听地址";
            confirm.Checked=false;
            status.Text="穿透模式  ·  房主填本地端口，好友填外部端口。";
            diag.Text="兼容模式未限制 VPN/虚拟接口，不能保证不走代理。";
        }

        udp.Text=Direct?"":"0";udpName.Clear();publicPort.Clear();publicUdp.Clear();

        punch.Checked=false;
        punchNic.Items.Clear();
        if(!Direct)foreach(var c in DirectNet.Choices())if(c.Address.AddressFamily==AddressFamily.InterNetwork)punchNic.Items.Add(c);
        SetControls(true);
    }
    public Lobby(){
        Font=TextFace(15);BackColor=Paper;ForeColor=Ink;
        Text="造梦西游 3  ·  房主世界  1.8.0 实验版";
        StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        AutoScaleDimensions=new SizeF(96f,96f);AutoScaleMode=AutoScaleMode.Dpi;AutoScroll=true;
        ClientSize=new Size(700,618);paper.Size=ClientSize;Controls.Add(paper);
        var top=Add(new Panel(),"",0,0,700,96);top.BackColor=Ink;top.Paint+=Landscape;
        top.Controls.Add(new Label{Location=new Point(30,13),Size=new Size(218,44),Font=TextFace(26,true),Text="双人联机",ForeColor=Paper});
        top.Controls.Add(new Label{Location=new Point(32,55),Size=new Size(257,28),Font=TextFace(14),Text="大闹天庭篇    /    房主世界",ForeColor=Color.FromArgb(239,209,160)});
        Add(hostTab,"创建世界",32,116,316,41);Add(guestTab,"加入世界",352,116,316,41);
        hostTab.Font=guestTab.Font=TextFace(16,true);
        hostTab.Click+=delegate{Choose(false);};guestTab.Click+=delegate{Choose(true);};
        Add(hint,"连接方式",32,172,300,25);
        Add(mode,"",32,200,300,30);mode.Items.Add("物理网卡直连  ·  IPv4 / IPv6");mode.Items.Add("穿透 / 虚拟局域网");
        Add(tcpTitle,"TCP 端口",348,172,130,25);Add(port,"28630",348,200,123,30);
        Add(advanced,"网络选项",488,196,180,34);
        Add(adapterLabel,"",32,240,633,26);
        Add(bind,"",32,270,492,34);Add(refresh,"刷新网卡",540,266,128,34);
        bind.DropDownWidth=620;punchNic.DropDownWidth=520;
        Add(addrTitle,"",32,308,636,25);
        Add(pubTcp,"对外 TCP",369,308,140,26);Add(pubUdp,"对外 UDP",524,308,144,26);
        Add(address,"",32,337,321,32);Add(publicPort,"",369,337,139,30);Add(publicUdp,"",524,337,144,30);
        Add(paste,"粘贴邀请",368,333,142,34);Add(probe,"测试直连",524,333,144,34);
        Add(codeTitle,"",32,373,600,25);
        Add(code,"",32,400,637,32).Font=new Font("Consolas",15,FontStyle.Regular,GraphicsUnit.Pixel);
        Add(worldHint,"",32,331,636,59).ForeColor=Muted;
        worldHint.BackColor=Color.FromArgb(237,240,230);worldHint.Padding=new Padding(13,3,13,3);
        Add(confirm,"",32,433,636,32);
        Add(addrHint,"",32,433,636,32).ForeColor=Muted;
        Add(privacy,"仅与可信好友联机，连接后会发送整个联机存档。",32,469,427,44).Font=TextFace(14);
        Add(copy,"复制房间码",194,471,143,43);
        Add(invite,"复制邀请",471,471,197,43);
        Add(join,"加入世界",471,471,197,43);
        Add(create,"创建世界",471,471,197,43);
        Add(new Panel(),"",32,532,636,1).BackColor=Color.FromArgb(208,216,201);
        Add(status,"",32,539,636,34).Font=TextFace(14,true);
        Add(diag,"",32,574,636,40).Font=TextFace(13);diag.ForeColor=Muted;
        Add(extraTitle,"网络选项  /  UDP 仅加速按键，连接失败时继续使用 TCP。",32,180,634,36).Font=TextFace(16,true);
        Add(udpTitle,"UDP 端口  ·  留空同 TCP，填 0 关闭",32,229,313,26);
        Add(udp,"",32,258,292,30);
        Add(udpHint,"好友填写 UDP 地址  ·  默认同 TCP",348,229,320,26);
        Add(udpName,"",348,258,320,30);
        Add(punch,"尝试 UDP 打洞，双方需同意向 STUN 服务及对方公开公网端点",32,307,636,35);
        Add(stunHint,"选择已分流的物理 IPv4 网卡，填写自选 STUN 服务的公网 IPv4 和端口",32,350,636,39).Font=TextFace(14);
        Add(punchNic,"",32,395,340,31);Add(stun,"",389,395,279,30);
        Add(done,"返回大厅",471,471,197,43);
        advanced.Click+=delegate{expanded=true;LayoutPage();};
        done.Click+=delegate{expanded=false;LayoutPage();};
        foreach(Label field in new[]{status,diag})field.TextChanged+=delegate(object sender,EventArgs e){var c=(Label)sender;tips.SetToolTip(c,c.Text);};
        tips.SetToolTip(probe,"只测试地址与 TLS 握手，不会发送存档。");
        tips.SetToolTip(port,"穿透模式下，房主填写本地端口，好友填写外部端口。");
        code.TextChanged+=delegate{if(!joining && code.Text.Length>0 && room==null && mode.Enabled){joining=true;LayoutPage();}};
        Shown+=delegate{
            var screen=Screen.FromControl(this).WorkingArea;
            if(Height>screen.Height||Width>screen.Width){
                Size=new Size(Math.Min(Width+SystemInformation.VerticalScrollBarWidth,screen.Width),Math.Min(Height,screen.Height));
                CenterToScreen();
            }
        };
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
                code.Text=r.Code;code.ReadOnly=true;SetControls(false);create.Text="关闭世界";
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
                Clipboard.SetText(String.Join("|",new[]{ "ZM18",Direct?"D":"F",target,tcp.ToString(),other,(up<0?tcp:up).ToString(),code.Text }));
                status.Text="已复制邀请，包含房间码与地址。请只私发给可信好友。";
            }catch(Exception e){status.Text=e.Message;}
        };
        paste.Click+=delegate{
            try{
                string[] fields=Clipboard.GetText().Trim().Split('|');
                if(fields.Length!=7 || fields[0]!="ZM18" || fields[1]!="D" && fields[1]!="F" ||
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
    protected override void Dispose(bool disposing){if(disposing)tips.Dispose();base.Dispose(disposing);}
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
        code.Clear();expanded=false;address.Clear();code.ReadOnly=false;inGame=false;SetControls(true);create.Text="创建世界";status.Text="房间已关闭，旧房间码失效。";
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
            if(inGame){expanded=false;LayoutPage();create.Enabled=copy.Enabled=invite.Enabled=publicPort.Enabled=publicUdp.Enabled=address.Enabled=udpName.Enabled=false;}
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
