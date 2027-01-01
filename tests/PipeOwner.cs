using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Web.Script.Serialization;
using WindowShelf;

class Fixture {
    static int Main(string[] args){
        try{return Run(args);}catch(Exception ex){Console.Error.WriteLine(ex.Message);return 1;}
    }
    static int Run(string[] args){
        string peer=args[0], root=Path.GetDirectoryName(peer), file=Path.Combine(root,"settings.json");
        if(File.Exists(file))return 2;
        string guide=SettingsService.HelpFile(root);
        if(!File.ReadAllText(guide).Contains("ExpandedWidth"))throw new Exception("missing embedded guide");
        File.AppendAllText(guide,"fixture");
        if(!File.ReadAllText(SettingsService.HelpFile(root)).EndsWith("fixture"))throw new Exception("guide overwritten");
        File.WriteAllText(file,"{\"UseTabbedStart\":true,\"Language\":\"zh-CN\",\"Unknown\":99,\"Colors\":{\"Unmanaged\":\"ok\"}}");
        using(var image=new Bitmap(48,38))image.Save(Path.Combine(root,"avatar.png"),System.Drawing.Imaging.ImageFormat.Png);
        L.Select("zh-CN",root);
        var pref=new Preferences();
        int reload=0,regroup=0;bool assigned=false;
        var service=new SettingsService(root,pref,()=>{
            reload++;L.Select(AppSettings.Load(root,false).Language,root);
        },()=>{regroup++;assigned|=pref.Rules.Overrides.ContainsKey("window:fake");},id=>id=="window:fake",
            ()=>new[]{new MonitorItem{Id="primary",Primary=true},new MonitorItem{Id="secondary"}},
            ()=>new[]{"EXCEL.exe","id:Demo"});
        var ended=new ManualResetEvent(false);
        Exception error=null;
        var link=new SettingsLink(service,run=>run(),e=>{error=e;ended.Set();});
        service.OpenLanguages=()=>{
            var old=File.ReadAllText(file);
            var next=old.Replace("\"Layout\":2","\"Layout\":3");
            File.WriteAllText(file,next);
            link.PushChange(old,next);
        };
        link.Start(peer);
        link.Show("",new WindowItem{Id="window:fake"},false);
        if(!ended.WaitOne(40000)){link.Close();throw new Exception("IPC timeout");}
        if(error!=null)throw error;
        if(File.Exists(Path.Combine(root,"peer.json.error")))throw new Exception(File.ReadAllText(Path.Combine(root,"peer.json.error")));
        var final=File.ReadAllText(file);
        if(!File.Exists(Path.Combine(root,"peer.json"))||!assigned||pref.Rules.Overrides.Count!=0||reload!=10||regroup!=11||
            !final.Contains("\"Unknown\":99")||!final.Contains("\"Unmanaged\":\"ok\""))throw new Exception("persistence, override or refresh mismatch "+reload+" "+regroup);
        string tasksPath=Path.Combine(root,"local-tasks.json");
        string before=File.ReadAllText(tasksPath);
        var journal=new[]{new SettingsService.Change{Name="local-tasks.json",Before=before,After=ProfileVersion.Of("[]")}};
        File.WriteAllText(Path.Combine(root,"profile-import.pending"),service.Json.Serialize(journal));
        File.WriteAllText(tasksPath,"[]");
        SettingsService.Recover(root);
        SettingsService.Recover(root);
        var book=new TaskBook(root);
        var restarted=service.Json.Deserialize<Preferences>(File.ReadAllText(Path.Combine(root,"preferences.json")));
        if(book.Items.Count!=2||book.Items[0].Text!="一"||!book.Items[0].Done||book.Items[1].Done||
            restarted.Rules.Find("group:test").Apps.Count!=2||restarted.GroupAliases["work"]!="Alias"||
            restarted.CustomDefaultOpen!=false||!restarted.CustomExceptions.Contains("group:test"))
            throw new Exception("restart after interruption");
        Console.WriteLine("PASS interrupted restore recovery and cold reload");
        var external=final+" ";
        File.WriteAllText(file,external);
        var intact=pref.Rules;
        service.PersistGroups=next=>{throw new IOException("simulated lock");};
        var blocked=service.Receive(new Request{Action="never",Flag=true,Groups=11});
        if(blocked.Kind!="error"||pref.Rules!=intact||pref.Rules.NeverAll||regroup!=11)
            throw new Exception("failed independent write modified live groups");
        if(service.Receive(new Request{Action="apply",Revision=10,Data=new AppSettings()}).Kind!="error"||
            File.ReadAllText(file)!=external)throw new Exception("conflict overwrote file");
        if(service.Receive(new Request{Action="reload"}).Kind!="init"||reload!=11)throw new Exception("external reload");
        File.WriteAllText(file,"{");
        if(service.Receive(new Request{Action="reload"}).Kind!="error"||reload!=11)throw new Exception("invalid reload");
        File.WriteAllText(file,external);
        Console.WriteLine("PASS real pipe / embedded guide, external reload, damaged JSON rejection, conflict and unknown fields");
        return 0;
    }
}
