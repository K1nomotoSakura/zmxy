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
    readonly Image hero=new Image{Width=980,Height=354,Stretch=Stretch.Fill};
    readonly DrawingImage[] scenery=new DrawingImage[4];
    TextBlock edition;
    Button coop;
    void Chapter(int i) {
        int x=32+(i-1)*312;
        var art=new Canvas{Width=288,Height=84};
        var picture=new ImageBrush(scenery[i]=Scenery.Draw(i)){
            ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(532,0,436,354),Stretch=Stretch.Fill};
        Put(art,new Border{Width=86,Height=66,Background=picture,CornerRadius=new CornerRadius(4)},5,9);
        LabelAt(art,titles[i],23,"183D3E",108,13,true);
        state[i]=LabelAt(art,"",13,"6E7471",109,48);
        frames[i]=Put(sheet,new Border{Width=294,Height=92,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1.5)},x,452);
        var btn=Btn(sheet,art,x+3,456,288,84,"00FFFFFF","FFFFFF");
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
        if(!File.Exists(Path.Combine(lib.Root,"data","selected.txt")) && File.Exists(lib.Entry(3)))lib.Selected=3;
        Title="造梦西游 · 本地启动器";
        FontFamily=new FontFamily("Microsoft YaHei UI");
        Width=Math.Min(996,SystemParameters.WorkArea.Width*.97);
        Height=Math.Min(669,SystemParameters.WorkArea.Height*.95);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        MinWidth=600; MinHeight=410;
        Background=B("F8F5ED");sheet.Background=Background;
        Content=new Viewbox{Child=sheet};
        Put(sheet,new Border{Width=36,Height=36,CornerRadius=new CornerRadius(6),Background=B("B43F2B")},34,18);
        LabelAt(sheet,"梦",26,"FFF5DB",39,21,true);
        LabelAt(sheet,"造梦西游",30,"183A39",83,18,true);
        LabelAt(sheet,"v1.8.0  实验版",13,"697974",221,28);
        player=Btn(sheet,"",675,15,162,41,"ECEBE3","1B4748");
        player.Click+=(s,e)=>PickPlayer();
        var test=Btn(sheet,"测试播放",850,15,102,41,"00FFFFFF","1B4748");
        test.Click+=(s,e)=>Run(0);
        Put(sheet,hero,0,72);
        edition=LabelAt(sheet,"",16,"F8D38D",52,126);
        current=LabelAt(sheet,"",57,"FFF4D9",47,158,true);
        detail=LabelAt(sheet,"",15,"CCDCD5",52,244);
        detail.Width=418;detail.TextTrimming=TextTrimming.CharacterEllipsis;
        start=Btn(sheet,"",52,305,171,54,"BD452E","FFF9E9");
        start.FontWeight=FontWeights.SemiBold;start.FontSize=18;
        coop=Btn(sheet,"房主世界 · 双人联机",237,305,190,54,"F8F0DA","173F3F");
        coop.FontWeight=FontWeights.SemiBold;coop.FontSize=16;
        coop.Click+=(s,e)=>Guard(()=>Process.Start(new ProcessStartInfo(Path.Combine(lib.Root,"Coop.exe")){WorkingDirectory=lib.Root,UseShellExecute=false}));
        for(int i=1;i<=3;i++) Chapter(i);
        Put(sheet,new Border{Width=912,Height=1,Background=B("D8D8CD")},34,565);
        var dropFile=Path.Combine(lib.Root,"data","boss-drop.txt");
        var drops=Put(sheet,new CheckBox{
            Content="三代 Boss 掉宝率 100%",Foreground=B("27524C"),FontSize=14,
            VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,
            IsChecked=!File.Exists(dropFile) || File.ReadAllText(dropFile).Trim()!="0",
            ToolTip="下次启动生效。仅对有标准掉落且概率大于零的 Boss 生效，每次按原奖池抽取。联机双方需保持一致。"
        },36,587);
        drops.Click+=(s,e)=>Guard(()=>{
            try {File.WriteAllText(dropFile,drops.IsChecked==true?"1":"0");}
            catch {drops.IsChecked=drops.IsChecked!=true;throw;}
        });
        var official=Btn(sheet,"4399 官网 ↗",832,576,120,41,"00FFFFFF","576861");
        official.ToolTip="在默认浏览器中打开当前篇章的官网，需要联网";
        official.Click+=(s,e)=>Guard(()=>Process.Start(new ProcessStartInfo(Library.OfficialPage(lib.Selected)){UseShellExecute=true}));
        Closed+=(s,e)=>{site.Dispose();bundleSite.Dispose();};
        change=Btn(sheet,"资源目录",710,576,103,41,"00FFFFFF","27524C");
        Put(sheet,new Border{Width=1,Height=16,Background=B("D8D8CD")},822,589);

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
        player.Content=lib.Native?"Adobe Flash Player   ▾":"Ruffle 0.8.0   ▾";
        for(int i=1;i<=3;i++) {
            bool selected=i==lib.Selected;
            frames[i].BorderBrush=B(selected?"2B6860":"E1E0D5");
            frames[i].Background=B(selected?"E0ECE5":"FBF9F4");
            string path=lib.Entry(i);
            bool ready=File.Exists(path);
            bool web=!ready && lib.HasLocalSite(i);
            state[i].Text=ready?(i==3 && Library.IsBundle(path)?"本地 Flash 包":"已指定入口"):web?"已识别本地网页包":path==null?"未导入本体":"入口已失效";
            if(!selected) continue;
            current.Text=titles[i];
            hero.Source=scenery[i];
            edition.Text="造 梦 西 游  "+i+"   ─────";
            coop.Visibility=i==3?Visibility.Visible:Visibility.Hidden;
            detail.Text=ready?"入口已就绪  ·  "+Path.GetFileName(path):web?"使用本地服务，请在保存进度后再关闭启动器。":path!=null?"找不到上次选择的文件，请重新指定入口。":"将 SWF 拖至下方篇章，或选择入口文件。";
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
                detail.Text="游戏期间，请保持启动器打开。";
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


