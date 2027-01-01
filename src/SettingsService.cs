using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace WindowShelf {
// This is the only side of the connection that can write the shelf's data.
internal sealed class SettingsService {
    readonly string folder,file;
    readonly Preferences pref;
    readonly Action applied,regroup;
    readonly Func<string,bool> alive;
    readonly Func<MonitorItem[]> monitors;
    readonly Func<string[]> running;
    internal Action OpenLanguages;
    internal Action<Preferences> PersistGroups;
    internal readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=16777216};
    int revision,groups;
    string original;
    public SettingsService(string dir,Preferences pref,Action applied,Action regroup,Func<string,bool> alive,Func<MonitorItem[]> monitors,Func<string[]> running){
        folder=dir;file=Path.Combine(dir,"settings.json");this.pref=pref;
        this.applied=applied;this.regroup=regroup;this.alive=alive;this.monitors=monitors;this.running=running;
        original=Read();
    }
    internal static string GuidePath(string dir){
        string path=Path.Combine(dir,"settinghelp.md");
        try{
            if(File.Exists(path)&&File.ReadAllText(path).Contains("Group membership, window history and local tasks live outside this file."))
                path=Path.Combine(dir,"settinghelp-profile.md");
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return path;
    }
    internal static string HelpFile(string dir){
        string path=GuidePath(dir);
        if(!File.Exists(path)){
            using(var resource=typeof(SettingsService).Assembly.GetManifestResourceStream("WindowShelf.settinghelp.md"))
            using(var target=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
                resource.CopyTo(target);
        }
        return path;
    }
    string Read(){return File.Exists(file)?File.ReadAllText(file):null;}
    AppSettings ReadData() {
        var data=original==null?new AppSettings():Json.Deserialize<AppSettings>(original);
        if(data==null)throw new InvalidDataException();
        data.Normalize();
        return data;
    }
    Packet State(string kind) {
        var data=ReadData();
        return new Packet{SettingsFolder=folder,GuidePath=GuidePath(folder),Kind=kind,Data=data,Pinned=pref.Pinned,Revision=revision,
            Labels=L.Export(),Languages=L.Available(folder).ToDictionary(x=>x.Id,x=>x.Name),Monitors=monitors()};
    }
    internal Packet Changed(string before,string after){
        if(original!=before)return new Packet{Kind="conflict",Error=L.T("settingsConflict")};
        original=after;revision++;
        return State("changed");
    }
    internal Packet Groups(string kind) {
        return WithGroups(new Packet{Kind=kind});
    }
    Packet WithGroups(Packet result) {
        result.Groups=groups;result.NeverAll=pref.Rules.NeverAll;
        result.Running=running();result.Excluded=pref.Rules.Never.ToArray();
        result.Custom=pref.Rules.Custom.Select(g=>new GroupItem{Key=g.Key,Name=g.Name,
            Avatar=g.Avatar,Apps=String.Join("\n",g.Apps)}).ToArray();
        return result;
    }
    internal Packet UpdatedGroups(){groups++;return Groups("groups");}
    internal Packet Initial(){return WithGroups(State("init"));}
    static void Merge(Dictionary<string,object> original,Dictionary<string,object> changes) {
        foreach(var pair in changes){
            object prev;
            if(original.TryGetValue(pair.Key,out prev)&&prev is Dictionary<string,object>&&pair.Value is Dictionary<string,object>)
                Merge((Dictionary<string,object>)prev,(Dictionary<string,object>)pair.Value);
            else original[pair.Key]=pair.Value;
        }
    }
    internal Action TasksImported;
    internal bool RestoringGroups;
    static void CopyGroups(Preferences from,Preferences to){
        to.Rules=from.Rules;to.GroupOrder=from.GroupOrder;to.Collapsed=from.Collapsed;
        to.CustomDefaultOpen=from.CustomDefaultOpen;to.CustomExceptions=from.CustomExceptions;
        to.GroupAliases=from.GroupAliases;
    }
    static string Current(string path){
        try{return File.ReadAllText(path,new System.Text.UTF8Encoding(false,true));}
        catch(FileNotFoundException){return null;}
    }
    // The journal is local only. Restore a file only if it still has our imported content.
    internal sealed class Change {
        public string Name,Before,After;
        [ScriptIgnore] public string Value;
    }
    const string Journal="profile-import.pending";
    internal static void Recover(string folder){
        if(!Directory.Exists(folder))return;
        string path=Path.Combine(folder,Journal),text=Current(path);
        if(text==null)return;
        var changes=new JavaScriptSerializer{MaxJsonLength=16777216}.Deserialize<List<Change>>(text);
        bool conflict=false;
        foreach(var entry in changes.AsEnumerable().Reverse()){
            if(entry.Name!="preferences.json"&&entry.Name!="local-tasks.json"&&entry.Name!="settings.json")
                throw new InvalidDataException(Journal);
            var target=Path.Combine(folder,entry.Name);
            string current=Current(target);
            if(current==entry.Before)continue;
            if(ProfileVersion.Of(current)!=entry.After){conflict=true;continue;}
            if(entry.Before==null)File.Delete(target);
            else LocalFile.Save(target,current,entry.Before);
        }
        if(conflict)throw new IOException(L.T("settingsConflict"));
        File.Delete(path);
    }
    void Import(Request request,string settings){
        var changes=new List<Change>();
        Action<string,string,string> add=(name,before,value)=>{
            if(before!=value)changes.Add(new Change{Name=name,Before=before,After=ProfileVersion.Of(value),Value=value});
        };
        Preferences candidate=null;
        if(request.GroupData!=null){
            string old=Current(Path.Combine(folder,"preferences.json"));
            if(ProfileVersion.Of(old)!=request.ExpectedGroups||request.Groups!=groups)throw new IOException(L.T("settingsConflict"));
            var incoming=Json.Deserialize<Preferences>(request.GroupData);
            var rules=incoming.Rules;
            if(rules.Never.Any(a=>!GroupRules.ValidApp(a)))throw new InvalidDataException(L.T("badApp"));
            var keys=new HashSet<string>();
            foreach(var group in rules.Custom){
                if(!group.Key.StartsWith("group:",StringComparison.Ordinal)||group.Key.Length<=6||!keys.Add(group.Key))
                    throw new InvalidDataException(L.T("badGroup"));
                string issue=rules.Problem(group);
                if(issue!=null)throw new InvalidDataException(L.T(issue));
                if(!String.IsNullOrEmpty(group.Avatar))using(var image=UserGroup.Decode(group.Avatar))
                    if(image==null)throw new InvalidDataException(L.T("badAvatar"));
            }
            candidate=Json.Deserialize<Preferences>(Json.Serialize(pref));
            CopyGroups(incoming,candidate);
            string value=new JavaScriptSerializer().Serialize(candidate);
            if(old!=null){
                var previous=Json.Deserialize<Preferences>(old);
                if(previous==null||previous.Rules==null)throw new InvalidDataException("preferences.json");
                var fields=Json.Deserialize<Dictionary<string,object>>(old);
                var updated=Json.Deserialize<Dictionary<string,object>>(value);
                foreach(var key in new[]{"Rules","GroupOrder","Collapsed","CustomDefaultOpen","CustomExceptions","GroupAliases"})
                    fields[key]=updated[key];
                value=new JavaScriptSerializer().Serialize(fields);
            }
            add("preferences.json",old,value);
        }
        if(request.TaskData!=null){
            string old=Current(Path.Combine(folder,"local-tasks.json"));
            if(ProfileVersion.Of(old)!=request.ExpectedTasks)throw new IOException(L.T("settingsConflict"));
            var tasks=Json.Deserialize<List<LocalTask>>(request.TaskData);
            if(tasks==null||tasks.Any(x=>x==null||String.IsNullOrWhiteSpace(x.Text))||new TaskBook(folder).Failed)
                throw new InvalidDataException(L.T("localError"));
            add("local-tasks.json",old,new JavaScriptSerializer().Serialize(tasks));
        }
        add("settings.json",original,settings);
        if(changes.Count>0){
            string path=Path.Combine(folder,Journal);
            LocalFile.Save(path,null,Json.Serialize(changes));
            try{
                foreach(var entry in changes)LocalFile.Save(Path.Combine(folder,entry.Name),entry.Before,entry.Value);
                File.Delete(path);
            }catch{Recover(folder);throw;}
        }
        if(candidate!=null){CopyGroups(candidate,pref);groups++;}
    }
    void Save(Request request){
        if(request.Revision!=revision||Read()!=original)throw new IOException(L.T("settingsConflict"));
        var data=request.Data;data.Normalize();
        var before=ReadData();
        bool profile=request.GroupData!=null||request.TaskData!=null;
        bool same=Json.Serialize(before)==Json.Serialize(data);
        if(same&&!profile)return;
        foreach(bool right in new[]{false,true})
            if(data.DeckEnabled(right)&&(!before.DeckEnabled(right)||before.TabbedStartPath!=data.TabbedStartPath)&&
                DesktopEntry.Request(data,right,true)==null)throw new InvalidDataException(L.T("wrongDeck"));
        foreach(var colors in data.Themes.Items.Select(v=>v.Colors).Concat(new[]{data.Colors}))
            foreach(var field in PageLayout.ColorNames){
                var info=typeof(ShelfPalette).GetField(field);int rgb;
                if(!ShelfPalette.TryInput((string)info.GetValue(colors),out rgb))throw new InvalidDataException(L.T("badColor"));
                info.SetValue(colors,"#"+rgb.ToString("X6"));
            }
        var saved=original==null?new Dictionary<string,object>():Json.Deserialize<Dictionary<string,object>>(original);
        Merge(saved,Json.Deserialize<Dictionary<string,object>>(Json.Serialize(data)));
        string value=same?original:Json.Serialize(saved);
        if(profile)Import(request,value);
        else if(original==value)return;
        else LocalFile.Save(file,original,value);
        original=value;revision++;
        try{
            RestoringGroups=request.GroupData!=null;
            if(request.TaskData!=null&&TasksImported!=null)TasksImported();
            applied();
            if(RestoringGroups)regroup();
        }catch(Exception e){throw new IOException(L.T("savedRefreshError")+" "+e.Message,e);}
        finally{RestoringGroups=false;}
    }
    internal Packet Receive(Request r) {
        try {
            switch(r.Action) {
            case "help":case "folder":
                var help=HelpFile(folder);
                var path=r.Action=="folder"?folder:help;
                try{DesktopShell.OpenDocument(path);}
                catch(System.ComponentModel.Win32Exception){
                    if(r.Action!="help"||!ShelfPolicy.Standard())throw;
                    System.Diagnostics.Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+help+"\"");
                }
                return new Packet{Kind="done"};
            case "reload":
                string previous=original;
                try{
                    // The file may already have changed before this editor opened.
                    original=Read();State("validate");
                    applied();original=Read();
                    var reloaded=Initial();reloaded.Revision=++revision;return reloaded;
                }catch{original=previous;throw;}
            case "apply": Save(r);return WithGroups(State("applied"));
            case "languages": if(OpenLanguages!=null)OpenLanguages();return new Packet{Kind="done"};
            case "list": return Groups("groups");
            case "avatar":
                try {return new Packet{Kind="avatar",Value=UserGroup.Encode(r.Path)};}
                catch {throw new InvalidDataException(L.T("badAvatar"));}
            case "deck":
                if(DesktopEntry.Request(new AppSettings{TabbedStartPath=r.Path,TabbedStartHome=true},false,true)==null)
                    throw new InvalidDataException(L.T("wrongDeck"));
                return new Packet{Kind="done"};
            }
            if(r.Groups!=groups)throw new IOException(L.T("editConflict"));
            // Stage independent group edits, including deletion side effects, until the file commits.
            var candidate=Json.Deserialize<Preferences>(Json.Serialize(pref));
            var rules=candidate.Rules;
            rules.Overrides=new Dictionary<string,string>(pref.Rules.Overrides);
            switch(r.Action) {
            case "put":
                var item=r.Item;
                var group=new UserGroup{Name=item.Name.Trim(),Apps=GroupRules.Parse(item.Apps),Avatar=item.Avatar??""};
                if(!String.IsNullOrEmpty(item.Key)){
                    if(rules.Find(item.Key)==null)throw new InvalidDataException(L.T("editConflict"));
                    group.Key=item.Key;
                }
                if(group.Avatar!="")using(var image=UserGroup.Decode(group.Avatar))if(image==null)throw new InvalidDataException(L.T("badAvatar"));
                string issue=rules.Problem(group);
                if(issue!=null)throw new InvalidDataException(L.T(issue));
                rules.Put(group);
                if(!String.IsNullOrEmpty(r.Assign)&&alive(r.Assign))rules.Overrides[r.Assign]=group.Key;
                break;
            case "remove":
                if(rules.Find(r.Key)==null)throw new InvalidDataException(L.T("editConflict"));
                rules.Delete(r.Key,candidate);break;
            case "never":
                if(rules.NeverAll==r.Flag)return Groups("groupSaved");
                rules.NeverAll=r.Flag;break;
            case "exclude":
                string app=r.Value.Trim();
                if(!GroupRules.ValidApp(app))throw new InvalidDataException(L.T("badApp"));
                if(rules.Never.Contains(app,StringComparer.OrdinalIgnoreCase)==r.Flag)return Groups("groupSaved");
                rules.ToggleNever(app);
                break;
            default:throw new ArgumentException();
            }
            if(PersistGroups!=null)PersistGroups(candidate);
            pref.Rules=rules;
            if(r.Action=="remove"){
                pref.GroupAliases=candidate.GroupAliases;pref.WindowOrder=candidate.WindowOrder;
                pref.GroupOrder=candidate.GroupOrder;pref.CustomExceptions=candidate.CustomExceptions;
                pref.Collapsed=candidate.Collapsed;
            }
            groups++;regroup();
            return Groups("groupSaved");
        } catch(Exception ex){return new Packet{Kind="error",Error=ex.Message};}
    }
}
}
