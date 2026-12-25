using System;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

class Launcher : Window {
    static readonly string[] titles={"","七魔王篇","十殿阎罗篇","大闹天庭篇"};
    readonly Library lib;
    readonly LocalSite site=new LocalSite();
    readonly LocalSite bundleSite=new LocalSite();
    readonly Border[] frames=new Border[4];
    readonly TextBlock[] state=new TextBlock[4];
    TextBlock current,detail;
    Button start,change,player;
    Canvas sheet=new Canvas{Width=980,Height=630};
    static readonly ControlTemplate Flat=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
          <Border Background='{TemplateBinding Background}' CornerRadius='6' BorderThickness='{TemplateBinding BorderThickness}' BorderBrush='{TemplateBinding BorderBrush}'>
            <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/>
          </Border><ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter Property='Opacity' Value='0.80'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.60'/></Trigger>
          </ControlTemplate.Triggers></ControlTemplate>");
    static Brush B(string hex) {return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex));}
    static T Put<T>(Canvas p,T item,double x,double y) where T:FrameworkElement {
        Canvas.SetLeft(item,x); Canvas.SetTop(item,y); p.Children.Add(item);return item;
    }
    static TextBlock LabelAt(Canvas c,string s,int size,string color,double x,double y,bool kai=false) {
        return Put(c,new TextBlock{Text=s,FontFamily=new FontFamily(kai?"KaiTi, SimSun":"Microsoft YaHei UI"),
            FontSize=size,Foreground=B(color),FontWeight=kai?FontWeights.Bold:FontWeights.Normal},x,y);
    }
    static Button Btn(Canvas c,object label,int x,int y,int w,int h,string bg,string ink) {
        return Put(c,new Button{Content=label,Width=w,Height=h,Background=B(bg),Foreground=B(ink),Template=Flat,
            BorderThickness=new Thickness(0),Cursor=Cursors.Hand,FontSize=15},x,y);
    }
    void Chapter(int i) {
        int x=39+(i-1)*308;
        var art=new Canvas{Width=280, Height=360};
        Put(art,new Image{Width=280,Height=360,Source=Scenery.Draw(i),Stretch=Stretch.Fill},0,0);
        var title=LabelAt(art,titles[i],35,"FFF4DB",0,273,true);
        title.Width=280;title.TextAlignment=TextAlignment.Center;
        var chapter=LabelAt(art,"—   造 梦 西 游  "+i+"   —",13,"F5D395",0,245);
        chapter.Width=280;chapter.TextAlignment=TextAlignment.Center;
        state[i]=LabelAt(art,"",13,"DADCD5",0,324);
        state[i].Width=280;state[i].TextAlignment=TextAlignment.Center;
        frames[i]=Put(sheet,new Border{Width=294,Height=374,CornerRadius=new CornerRadius(13),BorderThickness=new Thickness(2)},x-7,111);
        var btn=Btn(sheet,art,x,118,280,360,"00FFFFFF","FFFFFF");
        btn.AllowDrop=true;
        System.Windows.Automation.AutomationProperties.SetName(btn,"造梦西游"+i+" "+titles[i]);
        btn.Click+=(s,e)=>Select(i);
        btn.Drop+=(s,e)=>Guard(()=>{
            string[] paths=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(paths==null || paths.Length!=1) throw new InvalidDataException("每次请拖入一个入口 SWF 文件。");
            lib.Import(i,paths[0]); Select(i);
        });
    }
    public Launcher(Library library) {
        lib=library;
        Title="造梦西游 · 离线启动器";
        FontFamily=new FontFamily("Microsoft YaHei UI");
        Width=Math.Min(996,SystemParameters.WorkArea.Width*.97);
        Height=Math.Min(669,SystemParameters.WorkArea.Height*.95);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        MinWidth=600; MinHeight=410;
        Background=B("F7F3E9");sheet.Background=Background;
        Content=new Viewbox{Child=sheet};
        Put(sheet,new Border{Width=43,Height=43,CornerRadius=new CornerRadius(9),Background=B("AB3929")},39,35);
        LabelAt(sheet,"梦",31,"FFF5DB",45,39,true);
        LabelAt(sheet,"造梦西游",36,"212E2D",96,34,true);
        LabelAt(sheet,"本地启动器",16,"746B60",265,48);
        Put(sheet,new Border{Width=1,Height=21,Background=B("CFC7B7")},252,47);
        var coop=Btn(sheet,"三代双端联机",421,37,148,40,"26605A","FFFFFF");
        coop.Click+=(s,e)=>Guard(()=>Process.Start(new ProcessStartInfo(Path.Combine(lib.Root,"Coop.exe")){WorkingDirectory=lib.Root,UseShellExecute=false}));
        player=Btn(sheet,"",579,37,224,40,"EDE8DC","314846");
        player.Click+=(s,e)=>PickPlayer();
        var test=Btn(sheet,"测试播放",813,37,128,40,"EDE8DC","314846");
        test.Click+=(s,e)=>Run(0);
        for(int i=1;i<=3;i++) Chapter(i);
        var dropFile=Path.Combine(lib.Root,"data","boss-drop.txt");
        var drops=Put(sheet,new CheckBox{
            Content="三代 Boss 掉宝率 100%",Foreground=B("26605A"),FontSize=14,
            VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,
            IsChecked=!File.Exists(dropFile) || File.ReadAllText(dropFile).Trim()!="0",
            ToolTip="下次启动生效。仅对有标准掉落且概率大于零的 Boss 生效，每次按原奖池抽取。联机双方需保持一致。"
        },664,485);
        drops.Click+=(s,e)=>Guard(()=>{
            try {File.WriteAllText(dropFile,drops.IsChecked==true?"1":"0");}
            catch {drops.IsChecked=drops.IsChecked!=true;throw;}
        });
        Put(sheet,new Border{Width=902,Height=1,Background=B("DBD4C5")},39,512);
        current=LabelAt(sheet,"",21,"213737",39,536);
        current.FontWeight=FontWeights.SemiBold;
        detail=LabelAt(sheet,"",14,"655F54",39,575);
        detail.Width=420;detail.TextTrimming=TextTrimming.CharacterEllipsis;
        var official=Btn(sheet,"4399 官网 ↗",467,543,134,53,"E9E3D6","374844");
        official.ToolTip="在默认浏览器中打开当前篇章的官网，需要联网";
        official.Click+=(s,e)=>Guard(()=>Process.Start(new ProcessStartInfo(Library.OfficialPage(lib.Selected)){UseShellExecute=true}));
        Closed+=(s,e)=>{site.Dispose();bundleSite.Dispose();};
        change=Btn(sheet,"资源目录",615,543,138,53,"E9E3D6","374844");
        start=Btn(sheet,"",766,543,175,53,"A93624","FFFAEA");
        start.FontSize=17;start.FontWeight=FontWeights.Bold;
        change.Click+=(s,e)=>Guard(()=>{
            if(lib.HasLocalPage(lib.Selected) || File.Exists(lib.Entry(lib.Selected))) Browse();
            else Process.Start(new ProcessStartInfo(lib.Folder(lib.Selected)){UseShellExecute=true});
        });
        start.Click+=(s,e)=>Guard(()=>{
            if(File.Exists(lib.Entry(lib.Selected))) Run(lib.Selected);
            else if(lib.HasLocalPage(lib.Selected)) {
                site.Start(lib);
                Process.Start(new ProcessStartInfo(LocalSite.Url){UseShellExecute=true});
            }
            else Browse();
        });
        Activated+=(s,e)=>Guard(Refresh);
        KeyDown+=(s,e)=>{
            if(e.Key==Key.Left || e.Key==Key.Right) {
                Select((lib.Selected+(e.Key==Key.Left?1:3))%3+1);e.Handled=true;
            }
        };
        Refresh();
    }
    void PickPlayer() {
        var menu=new ContextMenu();
        foreach(bool native in new[]{false,true}) {
            var item=new MenuItem{Header=native?"Adobe Flash 独立播放器":"Ruffle 0.8.0（模拟器）",IsChecked=lib.Native==native};
            item.Click+=(s,e)=>Guard(()=>{
                if(native&&!File.Exists(lib.Adobe)) {
                    MessageBox.Show(this,"如已有可信的 Adobe 独立播放器，请放到以下位置后再选择：\n\n"+lib.Adobe+"\n\n当前可直接使用随附的 Ruffle。","独立播放器未配置");return;
                }
                lib.Write("player",native?"Adobe":"Ruffle");
                lib.Native=native;Refresh();
            });
            menu.Items.Add(item);
        }
        menu.PlacementTarget=player;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;
    }
    void Select(int i) {
        Guard(()=>{lib.Write("selected",i.ToString());lib.Selected=i;Refresh();});
    }
    void Browse() {
        int i=lib.Selected;
        var picker=new OpenFileDialog{Title="为"+titles[i]+"选择入口文件",InitialDirectory=lib.Folder(i),
            Filter="Flash 入口文件 (*.swf)|*.swf",CheckFileExists=true};
        if(picker.ShowDialog(this)==true) {lib.Import(i,picker.FileName);Refresh();}
    }
    void Refresh() {
        player.Content=lib.Native?"Adobe Flash Player   ▾":"Ruffle 0.8.0  模拟器   ▾";
        for(int i=1;i<=3;i++) {
            bool selected=i==lib.Selected;
            frames[i].BorderBrush=selected?B("AE4029"):Brushes.Transparent;
            string path=lib.Entry(i);
            bool ready=File.Exists(path);
            bool web=!ready && lib.HasLocalSite(i);
            state[i].Text=ready?"已指定入口":web?"已识别本地网页包":path==null?"未导入本体":"入口已失效";
            if(!selected) continue;
            current.Text="造梦西游 "+i+"  ·  "+titles[i];
            detail.Text=ready?path:web?"使用本地服务，请在保存进度后再关闭启动器。":path!=null?"找不到上次选择的文件，请重新指定入口。":"本地缺少游戏文件。访问 4399 官网需要联网。";
            detail.ToolTip=path;
            start.Content=ready?"▶   开始游戏":web?"▶   本地网页运行":"＋   选择 SWF";
            change.Content=ready?"更换入口":"打开目录";
            if(!ready && lib.HasLocalPage(i)) {
                change.Content="选择 SWF";
                if(!web) {
                    state[i].Text="已接入存档服务";
                    detail.Text="可将本地 run 文件夹拖到第三张卡片，或选择入口 SWF。";
                    start.Content="三代存档管理";
                }
            }
            if(ready && i==3 && Library.IsBundle(path)) {
                state[i].Text="本地 Flash 包";
                detail.Text="游戏期间请保持启动器打开。入口为 "+path;
            }
        }
    }
    void Run(int i) {
        Guard(()=>{
            var info=lib.Prepare(i);
            if(i==3 && Library.IsBundle(lib.Entry(i))) bundleSite.Start(lib,lib.Entry(i));
            var p=Process.Start(info);
            p.Exited+=(s,e)=> {
                int code=p.ExitCode;
                p.Dispose();
                if(code!=0) Dispatcher.BeginInvoke(new Action(()=>MessageBox.Show(this,"播放器异常退出（"+code+"）。请检查入口文件和配套资源，或切换播放器。","启动器")));
            };
            p.EnableRaisingEvents=true;
        });
    }
    void Guard(Action fn) {
        try {fn();} catch(Exception ex) {MessageBox.Show(this,ex.Message,"造梦西游 · 提示");}
    }
    // Render the real layout offscreen for the release preview.
    public void Preview(string file) {
        sheet.Measure(new Size(980,630));sheet.Arrange(new Rect(0,0,980,630));sheet.UpdateLayout();
        var image=new RenderTargetBitmap(980,630,96,96,PixelFormats.Pbgra32);
        image.Render(sheet);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var stream=File.Create(file)) png.Save(stream);
    }
    [STAThread] static int Main(string[] args) {
        try {
            var lib=new Library(AppDomain.CurrentDomain.BaseDirectory);
            if(args.Length==1 && args[0]=="--setup") {
                for(int i=0;i<=3;i++) lib.InitData(i);
                lib.Native=false;
                lib.Prepare(0);
                return 0;
            }
            var window=new Launcher(lib);
            if(args.Length==2 && args[0]=="--preview") window.Preview(args[1]);
            else new Application().Run(window);
            return 0;
        } catch(Exception ex) {
            if(args.Length>0) Console.Error.WriteLine(ex);
            else MessageBox.Show("启动失败，请解压到可写目录后重试。\n"+ex.Message,"造梦西游");
            return 1;
        }
    }
}


