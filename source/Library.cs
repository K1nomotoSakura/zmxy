using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Security.Cryptography;

sealed class Library {
    public readonly string Root;
    public readonly string Ruffle;
    public string Python {
        get {
            string exe=Path.Combine(Root,@"runtime\python\python.exe");
            if(!File.Exists(exe)) throw new FileNotFoundException("缺少随包 Python，请完整解压 runtime 目录后运行一键配置。");
            return exe;
        }
    }
    public readonly string Adobe;
    public readonly string Demo;
    public bool Native;
    public int Selected=1;
    public const string Hash="9F92A16C183B947778E51A95AD2CFB0D4CC35C27D0B51D0DDACD5F6F21546EBA";

    public Library(string root) {
        Root=Path.GetFullPath(root).TrimEnd('\\')+"\\";
        Ruffle=Path.Combine(Root,@"runtime\ruffle\ruffle.exe");
        Adobe=Path.Combine(Root,@"runtime\flashplayer_sa.exe");
        Demo=Path.Combine(Root,@"runtime\check.swf");
        Directory.CreateDirectory(Path.Combine(Root,"data"));
        for (int i=1;i<=3;i++) Directory.CreateDirectory(Folder(i));
        Native=Read("player")=="Adobe" && File.Exists(Adobe);
        int index;
        if(int.TryParse(Read("selected"),out index) && index>=1 && index<=3) Selected=index;
    }
    public string Folder(int i) { return Path.Combine(Root,"games",i.ToString()); }
    public static string OfficialPage(int i) {
        if(i<1 || i>3) throw new ArgumentOutOfRangeException("i");
        return "https://www.4399.com/flash/zmhj.htm?g="+i;
    }
    public bool HasLocalPage(int i) {
        if(i!=3) return false;
        var web=Path.Combine(Folder(3),@"deploy\www\www.4399.com");
        return File.Exists(Path.Combine(web,"offline.html"));
    }
    public bool HasLocalSite(int i) {
        return HasLocalPage(i) && File.Exists(Path.Combine(Folder(3),@"deploy\www\www.4399.com\offline.swf"));
    }
    string Setting(string name) {return Path.Combine(Root,"data",name+".txt");}
    string Read(string name) {
        string file=Setting(name);
        return File.Exists(file)?File.ReadAllText(file).Trim():"";
    }
    public void Write(string name,string value) {
        File.WriteAllText(Setting(name),value,Encoding.UTF8);
    }
    public static void CheckMovie(string path) {
        if(!String.Equals(Path.GetExtension(path),".swf",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择离线包的 SWF 入口文件。");
        using(var f=new BinaryReader(File.OpenRead(path))) {
            if(f.BaseStream.Length>=12) {
                string header=Encoding.ASCII.GetString(f.ReadBytes(3));
                int version=f.ReadByte();
                uint length=f.ReadUInt32();
                if(version>0 && length>=12 && ((header=="FWS" && length<=f.BaseStream.Length)||header=="CWS"||header=="ZWS")) return;
            }
        }
        throw new InvalidDataException("SWF 文件头不正确或文件不完整，请检查是否选中了正确的入口。");
    }
    public static bool IsBundle(string movie) {
        return movie!=null && String.Equals(Path.GetFileName(movie),"launcher.swf",StringComparison.OrdinalIgnoreCase)
            && (String.Equals(new DirectoryInfo(Path.GetDirectoryName(movie)).Name,"run",StringComparison.OrdinalIgnoreCase)
                || File.Exists(Path.Combine(Path.GetDirectoryName(movie),"gamefile.swf")));
    }
    public void Import(int i,string path) {
        path=Path.GetFullPath(path);
        if(i==3 && Directory.Exists(path)) {
            string nested=Path.Combine(path,"run","launcher.swf");
            path=File.Exists(nested)?nested:Path.Combine(path,"launcher.swf");
            if(!IsBundle(path)) throw new InvalidDataException("未找到包含 launcher.swf 和 gamefile.swf 的运行目录。");
        }
        if(i==3 && IsBundle(path)) CheckMovie(Path.Combine(Path.GetDirectoryName(path),"gamefile.swf"));
        CheckMovie(path);
        Write("entry"+i,path.StartsWith(Root,StringComparison.OrdinalIgnoreCase)?path.Substring(Root.Length):path);
    }
    public string Entry(int i) {
        string saved=Read("entry"+i);
        if(saved!="") return Path.GetFullPath(Path.Combine(Root,saved));
        string bundle=Path.Combine(Folder(i),"run","launcher.swf");
        if(i==3 && File.Exists(bundle)) return bundle;
        string main=Path.Combine(Folder(i),"main.swf");
        if(File.Exists(main)) return main;
        string[] files=Directory.GetFiles(Folder(i),"*.swf",SearchOption.TopDirectoryOnly);
        return files.Length==1?files[0]:null;
    }
    static string Q(string path) {return "\""+path+"\"";}
    public string InitData(int i) {
        string data=Path.Combine(Root,"data",i==0?"check":"game"+i);
        Directory.CreateDirectory(Path.Combine(data,"saves"));
        Directory.CreateDirectory(Path.Combine(data,"config"));
        string prefs=Path.Combine(data,"config","preferences.toml");
        if(!File.Exists(prefs)) File.WriteAllText(prefs,"enable_openh264 = false\n",new UTF8Encoding(false));
        return data;
    }
    public ProcessStartInfo Prepare(int i) {
        string swf=i==0?Demo:Entry(i);
        if(String.IsNullOrEmpty(swf)||!File.Exists(swf)) throw new FileNotFoundException("请先选择完整离线包里的入口 SWF。");
        CheckMovie(swf);
        string exe=Native?Adobe:Ruffle;
        if(!File.Exists(exe)) throw new FileNotFoundException("未找到播放器，请运行「一键配置」或检查 runtime 文件夹。");
        bool bundle=i==3 && IsBundle(swf);
        if(bundle) CheckMovie(Path.Combine(Path.GetDirectoryName(swf),"gamefile.swf"));
        string args=Q(bundle?LocalSite.MovieUrl:swf);
        if(!Native) {
            using(var stream=File.OpenRead(exe))
            using(var sha=SHA256.Create()) {
                if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=Hash)
                    throw new InvalidDataException("Ruffle 文件与发行版校验值不符，请运行「一键配置」检查。");
            }
            string data=InitData(i);
            string saves=Path.Combine(data,"saves");
            args="--storage disk --save-directory "+Q(saves)+" --config "+Q(Path.Combine(data,"config"))+
                 " --cache-directory "+Q(Path.Combine(data,"cache"))+
                 " --tcp-connections deny --open-url-mode deny "+args;
        }
        var info=new ProcessStartInfo(exe,args) {UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(swf)};
        if(bundle && !Native) {
            // Keep the loopback server reachable without using the user's system proxy.
            info.EnvironmentVariables["NO_PROXY"]="127.0.0.1,localhost";
            foreach(string key in new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY"})
                info.EnvironmentVariables[key]="http://127.0.0.1:1";
        }
        return info;
    }
}

// Only execute the bundled MIT server, never a script from the game folder.
sealed class LocalSite : IDisposable {
    public const string Url="http://127.0.0.1:8783/";
    public const string MovieUrl="http://127.0.0.1:8765/launcher.swf?q=best";
    string active;
    Process host;
    public void Start(Library lib,string movie=null) {
        if(movie==null && !lib.HasLocalPage(3)) throw new FileNotFoundException("缺少三代的本地网页包。");
        if(host!=null && !host.HasExited && active==movie) return;
        Dispose();
        active=movie;
        var py=lib.Python;
        string dir=Path.Combine(lib.Root,@"runtime\local3");
        string args="-I -B host.py";
        if(movie!=null) args+=" \""+Path.GetDirectoryName(movie)+"\"";
        host=Process.Start(new ProcessStartInfo(py,args) {
            WorkingDirectory=dir, CreateNoWindow=true, UseShellExecute=false,
            RedirectStandardInput=true, RedirectStandardOutput=true
        });
        try {
            var line=host.StandardOutput.ReadLineAsync();
            if(!line.Wait(6000) || line.Result!="READY" || host.HasExited)
                throw new IOException("本地服务启动失败，请检查 "+(movie==null?"8783":"8765")+" 端口及 Python 环境。");
        } catch { Dispose(); throw; }
    }
    public void Dispose() {
        if(host==null) return;
        try {
            if(!host.HasExited) {
                host.StandardInput.Close();
                host.WaitForExit(1500);
            }
        } finally { host.Dispose(); host=null; }
    }
}
