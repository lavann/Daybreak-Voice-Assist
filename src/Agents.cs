using System.Text.RegularExpressions;

namespace Daybreak.Voice;

internal sealed record Handoff(string Alias,AgentChoice Agent,string Message,long Expires);

internal sealed class Agents(AgentReader reader,Func<long> now,Func<Guid,bool> open) : IFeature
{
    private readonly Dictionary<string,(AgentChoice Choice,bool Text)> _shared=new(StringComparer.OrdinalIgnoreCase);
    private long _nextCheck;
    internal event Action? Changed;
    internal IEnumerable<string> Names=>_shared.Keys;
    internal Handoff? Draft{get;private set;}
    internal bool Private=>reader.Private();
    internal AgentChoice[] Discover()=>reader.Choices();

    internal static string Suggest(string name)
    {
        var match=Regex.Match(name,@"\bHart\s+(\d{1,3})\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return match.Success?"Hart "+match.Groups[1].Value:"";
    }

    internal bool Add(string alias,AgentChoice agent,bool allowExcerpt)
    {
        alias=Language.Normal(alias);
        if(alias.Length is <2 or >36 || !alias.All(c=>char.IsAsciiLetterOrDigit(c)||c==' ') ||
            alias.Equals("status",StringComparison.OrdinalIgnoreCase) || _shared.ContainsKey(alias) ||
            _shared.Values.Any(x=>x.Choice.Id==agent.Id) || _shared.Count>=32 || Private || !reader.Read(agent,false).Ok)
            return false;
        _shared.Add(alias,(agent,allowExcerpt));Changed?.Invoke();return true;
    }

    internal static Call? Parse(string text)
    {
        string lower=text.ToLowerInvariant();
        if(lower is "list agents" or "list harts" or "agent status")return new("agents");
        foreach(var (prefix,action) in new[]{("read ","read-agent"),("status of ","agent-status"),
            ("open agent ","open-agent"),("ask ","ask-agent")})
            if(lower.StartsWith(prefix,StringComparison.Ordinal))return new(action,text[prefix.Length..]);
        if(lower.StartsWith("open hart ",StringComparison.Ordinal))return new("open-agent",text[5..]);
        return null;
    }
    public Reply? Try(Call call,bool remote,Guid channel)
    {
        if(call.Action is not ("agents" or "read-agent" or "agent-status" or "open-agent" or "ask-agent"))return null;
        if(Private){Clear();return Reply.Fail("Agent sharing unavailable. Check Private display.");}
        if(_shared.Count==0)return Reply.Fail("No agents shared. Choose Agents on this PC.");
        if(call.Action=="agents")return Reply.Done("Shared agents: "+string.Join(", ",Names));
        bool ask=call.Action=="ask-agent";
        var name=Names.OrderByDescending(n=>n.Length).FirstOrDefault(n=>ask?
            call.Value.StartsWith(n+" ",StringComparison.OrdinalIgnoreCase):n.Equals(call.Value,StringComparison.OrdinalIgnoreCase));
        if(name==null)return Reply.Fail("Name a shared agent exactly. Try list agents.");
        var (agent,allowed)=_shared[name];
        var state=reader.Read(agent,allowed && call.Action=="read-agent");
        if(!state.Ok)return state;
        if(ask)
        {
            if(Draft!=null)return Reply.Fail("A draft is already awaiting review.");
            string message=call.Value[(name.Length+1)..].Trim();
            if(!Language.Allowed(message))return Reply.Fail("Use one line for a draft.");
            Draft=new(name,agent,message,now()+120000);
            Changed?.Invoke();
            return Reply.Done($"Draft for {name} ready for review under Agents on the PC for two minutes. Nothing sent.");
        }
        if(call.Action=="open-agent")return open(agent.Id)?Reply.Done("Requested the conversation for "+name+"."):
            Reply.Fail("Could not open the conversation in Codex.");
        return Reply.Done(name+". "+state.Message+(!allowed && call.Action=="read-agent"?" Only status is shared.":""));
    }

    internal void Discard(){Draft=null;Changed?.Invoke();}
    internal bool Review(out string message)
    {
        message="";
        Tick();
        if(Draft is not {} d || !_shared.TryGetValue(d.Alias,out var shared) || shared.Choice!=d.Agent ||
            !reader.Read(d.Agent,false).Ok || !open(d.Agent.Id))return false;
        message=d.Message;Discard();return true;
    }
    public void Clear()
    {
        _shared.Clear();Draft=null;Changed?.Invoke();
    }
    public void Tick()
    {
        if(_shared.Count>0 && now()>=_nextCheck)
        {
            _nextCheck=now()+2000;
            if(Private){Clear();return;}
        }
        if(Draft!=null && now()>=Draft.Expires)Discard();
    }
}
