using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace WindowShelf;

internal static class ConfigJson {
    internal const int Limit=1024*1024;
    internal static readonly JsonSerializerOptions Format=new(Client.Json){
        WriteIndented=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    internal static string Export(AppSettings current)=>JsonSerializer.Serialize(current,Format);
    static readonly string[] GroupFields={"Rules","GroupOrder","Collapsed","CustomDefaultOpen","CustomExceptions","GroupAliases"};
    static string Read(string folder,string name){
        var path=Path.Combine(folder,name);
        try{return File.ReadAllText(path,new UTF8Encoding(false,true));}
        catch(FileNotFoundException){return null;}
    }
    static JsonNode Parse(string text){
        using var doc=JsonDocument.Parse(text);
        Unique(doc.RootElement,"$");
        return JsonNode.Parse(text)??throw new JsonException("$");
    }
    static JsonObject Require(JsonNode node,params string[] names){
        if(node is not JsonObject obj||obj.Count!=names.Length||!names.All(obj.ContainsKey))
            throw new JsonException(string.Join(", ",names));
        return obj;
    }
    static string Name(JsonNode node){
        string value=node?.GetValue<string>();
        if(string.IsNullOrWhiteSpace(value))throw new JsonException("GroupData / LocalTasks");
        return value;
    }
    static bool Permanent(string key)=>!key.StartsWith("solo:",StringComparison.Ordinal);
    static void Validate(string key,JsonNode value){
        if(key=="LocalTasks"){
            foreach(var item in value.AsArray()){
                var task=Require(item,"Text","Done");
                Name(task["Text"]);
                if(task["Done"]?.GetValue<bool>()==null)throw new JsonException("Done");
            }
            return;
        }
        var group=Require(value,GroupFields);
        var rules=Require(group["Rules"],"Custom","Never","NeverAll");
        if(rules["NeverAll"]?.GetValue<bool>()==null)throw new JsonException("NeverAll");
        foreach(var app in rules["Never"].AsArray())Name(app);
        foreach(var item in rules["Custom"].AsArray()){
            var member=Require(item,"Key","Name","Avatar","Apps");
            Name(member["Key"]);Name(member["Name"]);
            if(member["Avatar"]?.GetValue<string>()==null)throw new JsonException("Avatar");
            foreach(var app in member["Apps"].AsArray())Name(app);
        }
        _=group["CustomDefaultOpen"]?.GetValue<bool>();
        foreach(var field in new[]{"GroupOrder","Collapsed","CustomExceptions"})
            foreach(var entry in group[field].AsArray())
                if(!Permanent(Name(entry)))throw new JsonException(field);
        foreach(var pair in group["GroupAliases"].AsObject()){
            if(!Permanent(pair.Key))throw new JsonException("GroupAliases");
            Name(pair.Value);
        }
    }
    internal static JsonObject Extras(string folder,Request draft=null){
        var result=new JsonObject();
        var prefs=draft?.GroupData??Read(folder,"preferences.json");
        if(prefs!=null){
            var source=Parse(prefs).AsObject();
            var group=new JsonObject();
            foreach(var field in GroupFields){
                if(!source.ContainsKey(field))throw new JsonException(field);
                group[field]=source[field]?.DeepClone();
            }
            foreach(var field in new[]{"GroupOrder","Collapsed","CustomExceptions"}){
                var list=group[field].AsArray();
                for(int i=list.Count-1;i>=0;i--)if(!Permanent(Name(list[i])))list.RemoveAt(i);
            }
            var aliases=group["GroupAliases"].AsObject();
            foreach(var key in aliases.Select(v=>v.Key).Where(k=>!Permanent(k)).ToArray())aliases.Remove(key);
            result["GroupData"]=group;
        }
        var tasks=draft?.TaskData??Read(folder,"local-tasks.json");
        if(tasks!=null)result["LocalTasks"]=Parse(tasks);
        foreach(var pair in result)Validate(pair.Key,pair.Value);
        return result;
    }
    internal static AppSettings StageFile(AppSettings current,string text,string folder,out string[] changed,out Request profile){
        if(Encoding.UTF8.GetByteCount(text)>Limit)throw new JsonException("1 MiB");
        var obj=Parse(text).AsObject();
        var names=new List<string>();
        profile=null;
        foreach(var key in new[]{"GroupData","LocalTasks"}){
            if(!obj.TryGetPropertyValue(key,out var node))continue;
            if(node==null)throw new JsonException(key);
            Validate(key,node);
            profile??=new Request();
            if(key=="GroupData"){
                profile.GroupData=node.ToJsonString(Client.Json);
                profile.ExpectedGroups=ProfileVersion.Of(Read(folder,"preferences.json"));
            }else{
                profile.TaskData=node.ToJsonString(Client.Json);
                profile.ExpectedTasks=ProfileVersion.Of(Read(folder,"local-tasks.json"));
            }
            names.Add(key);obj.Remove(key);
        }
        var next=Stage(current,obj.ToJsonString(Format),out var settings,true);
        changed=settings.Concat(names).ToArray();
        return next;
    }
    internal static async Task<string> ExportCopyAsync(string folder,AppSettings saved,AppSettings draft,bool includeDraft,
                                                       string profileFolder=null,Request pending=null){
        var text=Export(includeDraft?draft:saved);
        if(profileFolder!=null){
            var obj=JsonNode.Parse(text).AsObject();
            foreach(var pair in Extras(profileFolder,includeDraft?pending:null))obj[pair.Key]=pair.Value.DeepClone();
            text=obj.ToJsonString(Format);
        }
        if(Encoding.UTF8.GetByteCount(text)>Limit)throw new JsonException("1 MiB");
        string kind=includeDraft?"draft":"settings";
        var stem=Path.Combine(folder,$"Side.Taskbar-{kind}-{DateTime.Now:yyyyMMdd-HHmmss}");
        string temp=stem+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            await File.WriteAllTextAsync(temp,text,new UTF8Encoding(false));
            for(int n=0;;n++){
                var dest=stem+(n==0?"":"-"+n)+".json";
                try{File.Move(temp,dest);return dest;}
                catch(IOException) when(n<999&&File.Exists(dest)){ }
            }
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string Snapshot(AppSettings current)=>JsonSerializer.Serialize(current,Client.Json);
    // The shelf can pin a screen or change group display while settings are open.
    // Check all overlaps before touching the draft, including the return mode for unpinning.
    internal static bool MergeSide(AppSettings before,AppSettings draft,AppSettings latest){
        bool group=before.GroupMode!=latest.GroupMode;
        if(group&&draft.GroupMode!=before.GroupMode&&draft.GroupMode!=latest.GroupMode)return false;
        static bool Same(DisplayOptions a,DisplayOptions b)=>a.Layout==b.Layout&&a.BeforePin==b.BeforePin;
        var changes=latest.ScreenOptions.Where(p=>!Same(before.ForScreen(p.Key),p.Value)).ToArray();
        foreach(var p in changes){
            var local=draft.ForScreen(p.Key);
            if(!Same(local,before.ForScreen(p.Key))&&!Same(local,p.Value))return false;
        }
        if(group)draft.GroupMode=latest.GroupMode;
        foreach(var p in changes){
            var local=draft.ForScreen(p.Key);
            local.Layout=p.Value.Layout;local.BeforePin=p.Value.BeforePin;
        }
        return true;
    }
    static void Unique(JsonElement element,string path){
        if(element.ValueKind==JsonValueKind.Array){
            int i=0;
            foreach(var item in element.EnumerateArray())Unique(item,path+"["+(i++)+"]");
        }else if(element.ValueKind==JsonValueKind.Object){
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in element.EnumerateObject()){
                if(string.IsNullOrWhiteSpace(p.Name)||!keys.Add(p.Name))throw new JsonException(path+"."+p.Name);
                Unique(p.Value,path+"."+p.Name);
            }
        }
    }
    static void Merge(JsonObject target,JsonObject patch){
        foreach(var pair in patch){
            if(pair.Value is JsonObject child && target[pair.Key] is JsonObject dest)Merge(dest,child);
            else target[pair.Key]=pair.Value?.DeepClone();
        }
    }
    static string[] Diff(JsonObject a,JsonObject b)=>a.Where(p=>!JsonNode.DeepEquals(p.Value,b[p.Key])).Select(p=>p.Key).ToArray();
    internal static AppSettings Stage(AppSettings current,string text,out string[] changed,bool importFile=false){
        if(Encoding.UTF8.GetByteCount(text)>Limit)throw new JsonException("1 MiB");
        using var doc=JsonDocument.Parse(text);
        Unique(doc.RootElement,"$");
        if(JsonNode.Parse(text) is not JsonObject patch)throw new JsonException("$");
        // Only a complete Window Shelf launcher block identifies a legacy file.
        // Preserve this installation's launcher and button bindings on import.
        if(importFile && patch.ContainsKey("UseDeckZ") && patch.ContainsKey("DeckZHome") &&
           patch.ContainsKey("DeckZWinX") && patch.ContainsKey("DeckZPath")){
            if(patch.ContainsKey("UseTabbedStart") || patch.ContainsKey("TabbedStartHome") ||
               patch.ContainsKey("TabbedStartWinX") || patch.ContainsKey("TabbedStartPath"))
                throw new JsonException("DeckZ / Tabbed Start");
            patch.Remove("UseDeckZ");patch.Remove("DeckZHome");
            patch.Remove("DeckZWinX");patch.Remove("DeckZPath");
        }
        var original=JsonNode.Parse(Export(current)).AsObject();
        var merged=original.DeepClone().AsObject();
        Merge(merged,patch);
        var data=merged.Deserialize<AppSettings>(Format);
        if(data.TabbedStartPath==null)throw new JsonException("TabbedStartPath");
        if(data.Displays==null||data.Displays.Values.Any(x=>x is not ("off" or "all" or "local")))
            throw new JsonException("Displays");
        if(data.ScreenOptions==null||data.ScreenOptions.Values.Any(x=>x==null||x.BeforePin is <0 or >4))
            throw new JsonException("ScreenOptions");
        var before=JsonNode.Parse(Export(data)).AsObject();
        data.Normalize();
        var after=JsonNode.Parse(Export(data)).AsObject();
        var invalid=Diff(before,after).Where(k=>k!="Reading"&&k!="AllMembers"&&k!="RowHeight").ToList();
        if(before["RowHeight"].GetValue<int>() is <28 or >96)invalid.Add("RowHeight");
        if(invalid.Count!=0)throw new JsonException(string.Join(", ",invalid));
        foreach(var palette in data.Themes.Items.Select(t=>t.Colors).Append(data.Colors))
            foreach(var name in PageLayout.ColorNames)
                if(!ShelfPalette.TryInput((string)typeof(ShelfPalette).GetField(name).GetValue(palette),out _))
                    throw new JsonException("Colors."+name);
        changed=Diff(original,after);
        return data;
    }
}
