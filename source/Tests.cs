using System;
using System.IO;

static class Tests {
    static void Assert(bool value,string name) {
        if(!value) throw new Exception(name);
        Console.WriteLine("PASS  "+name);
    }
    static void Main(string[] args) {
        string original=Path.GetFullPath(args[0]);
        var root=Path.Combine(Path.GetFullPath(args[1]),"临时测试 "+Guid.NewGuid().ToString());
        var lib=new Library(root);
        Directory.CreateDirectory(Path.GetDirectoryName(lib.Ruffle));
        File.Copy(Path.Combine(original,@"runtime\ruffle\ruffle.exe"),lib.Ruffle);
        File.Copy(Path.Combine(original,@"runtime\check.swf"),lib.Demo);
        var demo=lib.Demo;
        var info=lib.Prepare(0);
        Assert(info.FileName==lib.Ruffle && info.Arguments.Contains("check.swf"),"bundled player");
        string service=Path.Combine(root,@"runtime\local3");
        Directory.CreateDirectory(service);
        foreach(var item in Directory.GetFiles(Path.Combine(original,@"runtime\local3"),"*.py"))
            File.Copy(item,Path.Combine(service,Path.GetFileName(item)));
        string web=Path.Combine(lib.Folder(3),@"deploy\www\www.4399.com");
        Directory.CreateDirectory(web);
        File.WriteAllText(Path.Combine(web,"offline.html"),"LOCAL_TEST");
        Assert(!lib.HasLocalSite(3),"incomplete site skipped");
        using(var local=new LocalSite())
        using(var client=new System.Net.WebClient()) {
            local.Start(lib);
            client.Proxy=null;
            Assert(client.DownloadString(LocalSite.Url)=="LOCAL_TEST","save manager without game files");
        }
        File.Copy(demo,Path.Combine(web,"offline.swf"));
        Assert(lib.HasLocalSite(3) && !lib.HasLocalSite(1) && !lib.HasLocalSite(2),"chapter 3 detection");
        using(var local=new LocalSite())
        using(var client=new System.Net.WebClient()) {
            client.Proxy=null;
            local.Start(lib);
            local.Start(lib);
            Assert(client.DownloadString(LocalSite.Url)=="LOCAL_TEST","offline page and repeat launch");
            Assert(client.DownloadData(LocalSite.Url+"offline.swf").Length==new FileInfo(demo).Length,"local movie served");
            client.Headers["Origin"]=LocalSite.Url.TrimEnd('/');
            client.UploadString(LocalSite.Url+"api/storage","{ \"version\":1,\"storage\":{\"test\":\"ok\"} }");
            Assert(File.Exists(Path.Combine(lib.Folder(3),@"deploy\local-saves\current.json")),"disk save via local service");
        }
        for(int i=1;i<=3;i++) {
            Assert(Library.OfficialPage(i)=="https://www.4399.com/flash/zmhj.htm?g="+i,"official page "+i);
            Assert(lib.Entry(i)==null,"empty chapter "+i);
            string main=Path.Combine(lib.Folder(i),"入口 demo.swf");
            File.Copy(demo,main);
            Assert(lib.Entry(i)==main,"auto detection "+i);
            File.Copy(demo,Path.Combine(lib.Folder(i),"extra.swf"));
            Assert(lib.Entry(i)==null,"ambiguous entry "+i);
            lib.Import(i,main);
            var copy=new Library(root);
            Assert(copy.Entry(i)==main && !File.ReadAllText(Path.Combine(root,"data","entry"+i+".txt")).Contains(root),"portable entry "+i);
            var start=copy.Prepare(i);
            Assert(start.Arguments.Contains("game"+i+@"\saves") && start.WorkingDirectory==lib.Folder(i) && start.Arguments.EndsWith("\""+main+"\""),"independent saves and quoted path "+i);
            copy.Native=true;
            File.WriteAllText(copy.Adobe,"placeholder for argument checks only");
            Assert(copy.Prepare(i).Arguments=="\""+main+"\"","native argument "+i);
        }
        string pack=Path.Combine(root,"本地 包","run");
        Directory.CreateDirectory(pack);
        File.Copy(demo,Path.Combine(pack,"launcher.swf"));
        try {lib.Import(3,pack);throw new Exception("incomplete package");}
        catch(FileNotFoundException){Assert(true,"missing gamefile rejected");}
        File.Copy(demo,Path.Combine(pack,"gamefile.swf"));
        lib.Import(3,Path.GetDirectoryName(pack));
        Assert(lib.Entry(3)==Path.Combine(pack,"launcher.swf"),"parent folder import");
        lib.Import(3,pack);
        var movie=lib.Prepare(3);
        Assert(movie.Arguments.Contains(LocalSite.MovieUrl),"local player URL");
        using(var server=new LocalSite())
        using(var client=new System.Net.WebClient()) {
            client.Proxy=null;
            server.Start(lib,lib.Entry(3));
            Assert(client.DownloadData(LocalSite.MovieUrl).Length==new FileInfo(demo).Length,"bundle movie");
            Assert(client.DownloadString("http://127.0.0.1:8765/time").Contains("time"),"local time");
            if(args.Length>2 && args[2]=="--smoke") {
                movie.EnvironmentVariables["RUST_LOG"]="info,avm_trace=info";
                movie.WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden;
                movie.RedirectStandardOutput=true;
                using(var proc=System.Diagnostics.Process.Start(movie)) {
                    var log=proc.StandardOutput.ReadToEndAsync();
                    System.Threading.Thread.Sleep(5500);
                    if(!proc.HasExited && (!proc.CloseMainWindow() || !proc.WaitForExit(2000))) proc.Kill();
                    Assert(log.Result.Contains("OFFLINE_CHECK_1"),"SWF first frame trace");
                }
            }
        }
        string bad=Path.Combine(root,"invalid.swf");
        File.WriteAllText(bad,"not a valid SWF");
        try {lib.Import(1,bad);throw new Exception("missing rejection");}
        catch(InvalidDataException) {Assert(lib.Entry(1)!=bad,"invalid header keeps previous game");}
        File.Move(lib.Entry(2),Path.Combine(root,"moved.swf"));
        try {lib.Prepare(2);throw new Exception("bad fallback");}
        catch(FileNotFoundException) {Assert(true,"missing entry does not launch another file");}
        File.WriteAllText(Path.Combine(root,@"data\check\config\preferences.toml"),"custom");
        lib.InitData(0);
        Assert(File.ReadAllText(Path.Combine(root,@"data\check\config\preferences.toml"))=="custom","preserve preferences");
        File.WriteAllText(lib.Ruffle,"incorrect hash");
        try {lib.Prepare(0);throw new Exception("missing validation");}
        catch(InvalidDataException) {Assert(true,"reject damaged runtime");}
    }
}
