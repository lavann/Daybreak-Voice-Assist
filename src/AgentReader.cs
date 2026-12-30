using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daybreak.Voice;

internal sealed record AgentChoice(Guid Id,string Title,string File)
{
    public override string ToString()=>$"{Title} · {Id.ToString("N")[^6..]}";
}

// Reads only on explicit local discovery and individual requests. Never
// dispatch a command based on data from a transcript.
internal sealed class AgentReader(string home,string preferences)
{
    internal static AgentReader Local()=>new(Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Harten","Daybreak","state.json"));

    private static bool Safe(string path)
    {
        if(!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || new DriveInfo(path).DriveType!=DriveType.Fixed)return false;
        for(string? current=Path.GetFullPath(path);current!=null;current=Path.GetDirectoryName(current))
            if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    internal bool Private()
    {
        try
        {
            if(!File.Exists(preferences))return false;
            if(!Safe(preferences)||new FileInfo(preferences).Length>4*1024*1024)return true;
            using var file=Open(preferences);
            using var doc=JsonDocument.Parse(file);
            return doc.RootElement.EnumerateObject().Any(p=>p.Name.Equals("PulsePrivate",StringComparison.OrdinalIgnoreCase)
                && p.Value.ValueKind!=JsonValueKind.False);
        }
        catch(Exception e) when(e is not OutOfMemoryException){return true;}
    }

    private static FileStream Open(string path)=>new(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
    private static JsonElement Get(JsonElement element,string key)=>element.ValueKind==JsonValueKind.Object &&
        element.TryGetProperty(key,out var v)?v:default;
    private static string Field(JsonElement element,string key)=>Get(element,key) is {ValueKind:JsonValueKind.String} value ?
        value.GetString()??"" : "";
    private static string OneLine(string text)=>string.Join(' ',text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
    internal AgentChoice[] Choices()
    {
        if(Private())return [];
        string root=Path.Combine(home,"sessions"),index=Path.Combine(home,"session_index.jsonl");
        if(!Safe(root)||!Safe(index))return [];
        var names=new Dictionary<Guid,string>();
        using(var reader=new StreamReader(Open(index)))
        {
            while(reader.ReadLine() is {} line)
            {
                try
                {
                    using var doc=JsonDocument.Parse(line);
                    var r=doc.RootElement;
                    if(!Guid.TryParseExact(Field(r,"id"),"D",out var id) || id==Guid.Empty)continue;
                    string name=OneLine(Field(r,"thread_name"));
                    if(name.Length>0)names[id]=name[..Math.Min(name.Length,120)];
                }
                catch(JsonException){ }
            }
        }
        var options=new EnumerationOptions{RecurseSubdirectories=true,MaxRecursionDepth=5,
            IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System};
        var choices=new Dictionary<Guid,AgentChoice>();
        foreach(var file in Directory.EnumerateFiles(root,"rollout-*.jsonl",options))
        {
            string key=Path.GetFileNameWithoutExtension(file);
            if(key.Length<44 || !Guid.TryParseExact(key[^36..],"D",out var id)|| !names.TryGetValue(id,out var name))continue;
            if(!choices.TryGetValue(id,out var old)||File.GetLastWriteTimeUtc(file)>File.GetLastWriteTimeUtc(old.File))
                choices[id]=new(id,name,file);
        }
        return choices.Values.OrderBy(c=>c.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    private static bool Header(Stream file,Guid id)
    {
        using var line=new MemoryStream();
        Span<byte> buffer=stackalloc byte[4096];
        while(line.Length<1024*1024)
        {
            int read=file.Read(buffer);
            if(read==0)return false;
            int at=buffer[..read].IndexOf((byte)'\n');
            line.Write(buffer[..(at<0?read:at)]);
            if(at<0)continue;
            var data=line.GetBuffer().AsMemory(0,(int)line.Length);
            if(data.Span.StartsWith(new byte[]{239,187,191})) data=data[3..];
            using var doc=JsonDocument.Parse(data);
            var root=doc.RootElement;
            var meta=Get(root,"payload");
            return Field(root,"type")=="session_meta" && Guid.TryParseExact(Field(meta,"id"),"D",out var key) &&
                id==key && Field(meta,"thread_source")!="guardian_review" &&
                Field(Get(Get(meta,"source"),"subagent"),"other")!="guardian";
        }
        return false;
    }

    private static readonly Regex Sensitive=new(
        @"https?://|[a-z]:\\|[/\\](users|home|mnt|tmp)/|[\w.+-]+@[\w.-]+|[a-z0-9_/+=-]{28,}|\b(api.?key|token|password|bearer|secret|credentials?)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);

    internal Reply Read(AgentChoice choice,bool excerpt)
    {
        const string missing="The conversation is unavailable or its identity changed.";
        try
        {
            if(Private()||!Safe(choice.File))return Reply.Fail(missing);
            using var file=Open(choice.File);
            if(!Header(file,choice.Id))return Reply.Fail(missing);
            long end=file.Length;
            var bytes=new byte[(int)Math.Min(end,384*1024)];
            file.Position=end-bytes.Length;
            file.ReadExactly(bytes);
            int start=end>bytes.Length?Array.IndexOf(bytes,(byte)'\n')+1:0;
            if(end>bytes.Length && start==0)return Reply.Done("No complete public update in the latest records.");
            string state="No recent turn marker",latest="",when="";
            int next;
            while(start<bytes.Length && (next=Array.IndexOf(bytes,(byte)'\n',start))>=0)
            {
                var row=bytes.AsMemory(start,next-start);
                start=next+1;
                if(row.Span.IndexOf("\"event_msg\""u8)<0)continue;
                try
                {
                    using var doc=JsonDocument.Parse(row);
                    var r=doc.RootElement;
                    if(Field(r,"type")!="event_msg")continue;
                    var p=Get(r,"payload");
                    var kind=Field(p,"type");
                    if(kind is "turn_started" or "task_started"){state="Turn started";latest="";when="";continue;}
                    if(kind is "turn_complete" or "task_complete"){state="Turn completed";continue;}
                    if(kind is "turn_aborted" or "task_failed" or "turn_failed"){state="Turn stopped";continue;}
                    var item=Get(p,"item");
                    string text="";
                    if(kind=="item_completed" && Field(item,"type")=="AgentMessage" &&
                       Field(item,"phase") is "commentary" or "final_answer" &&
                       Get(item,"content") is {ValueKind:JsonValueKind.Array} parts)
                        text=string.Join(" ",parts.EnumerateArray().Where(c=>Field(c,"type") is "text" or "Text" or "output_text").Select(c=>Field(c,"text")));
                    else if(kind=="agent_message" && Field(p,"phase") is "commentary" or "final_answer" or "")
                        text=Field(p,"message");
                    if(string.IsNullOrWhiteSpace(text))continue;
                    latest=text;
                    when=DateTimeOffset.TryParse(Field(r,"timestamp"),out var date)?$" · {date.UtcDateTime:dd MMM HH:mm} UTC":"";
                }
                catch(JsonException){ }
            }
            if(Private())return Reply.Fail(missing);
            string status=state+when;
            if(!excerpt)return Reply.Done(status);
            if(latest.Length==0)return Reply.Done(status+". No visible reply in the latest records.");
            if(Sensitive.IsMatch(latest))return Reply.Done(status+". Preview withheld. Check the conversation in Codex.");
            var summary=OneLine(latest);
            return Reply.Done(status+". Latest visible update: "+summary[..Math.Min(240,summary.Length)]+(summary.Length>240?"…":""));
        }
        catch(Exception ex) when(ex is not OutOfMemoryException){return Reply.Fail(missing);}
    }
}
