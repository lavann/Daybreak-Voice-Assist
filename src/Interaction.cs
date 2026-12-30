namespace Daybreak.Voice;

// These identifiers stay in the host. Neither coordinates nor window handles
// cross the plugin boundary.
internal sealed record SharedWindow(nint Handle,int Process,long Started,string App,string Caption)
{
    public override string ToString() => $"{App} — {Caption}";
}
internal sealed record Target(string Id,string Label,bool Entry)
{
    internal string Description => (Entry?"Field · ":"Button · ") + Label;
}
internal sealed record Proposal(SharedWindow Window,Target Target,string Text,bool Remote,Guid Channel,long Until)
{
    internal string Summary => Target.Entry ? $"Write “{Text}” into {Target.Label}" : $"Click {Target.Label}";
}

internal interface IFeature
{
    Reply? Try(Call call,bool remote,Guid channel);
    void Clear();
    void Tick();
}

internal sealed class Interaction(Func<long> now) : IFeature
{
    internal SharedWindow? Window { get; private set; }
    internal IReadOnlyList<Target> Targets { get; private set; }=[];
    internal Proposal? Pending { get; private set; }
    internal event Action? Changed;
    internal event Action? ConfirmLocal;
    internal event Action? RefreshRequested;
    internal int Revision {get;private set;}
    private (Guid Channel,string Status,long Until)? _receipt;
    private Proposal? _applying;

    internal void Set(SharedWindow? window,IReadOnlyList<Target> targets)
    {
        Revision++;
        _applying=null;
        _receipt=null;
        Window=window;
        Targets=window==null?[]:targets.Take(24).ToArray();
        Pending=null;
        Changed?.Invoke();
    }
    public void Clear()=>Set(null,[]);
    private void Report(Proposal item,string text)
    {
        if(item.Remote)_receipt=(item.Channel,text,now()+120000);
    }
    internal void Reject(string reason="Cancelled on the PC. No action taken.")
    {
        if(Pending!=null)Report(Pending,reason);
        Pending=null;
        Changed?.Invoke();
    }
    public void Tick()
    {
        if(Pending is { } draft && now()>=draft.Until) Reject("Review expired. No action taken.");
        if(_receipt is { } receipt && now()>=receipt.Until)_receipt=null;
    }
    internal Proposal? Take(bool spoken,bool enabled)
    {
        Tick();
        if(Pending is not { } draft || (draft.Remote && (spoken || !enabled))) return null;
        _applying=draft;
        Pending=null;
        Changed?.Invoke();
        return draft;
    }
    internal void Finish(Proposal proposal,Reply reply)
    {
        if(!ReferenceEquals(proposal,_applying))return;
        _applying=null;
        Report(proposal,reply.Message);
    }

    internal static Call? Parse(string text)
    {
        string cmd=text.ToLowerInvariant();
        if(cmd=="review status")return new("review");
        if(cmd is "show controls" or "list controls" or "read controls")return new("controls");
        if(cmd=="refresh controls")return new("refresh-controls");
        if(cmd=="cancel action")return new("cancel-action");
        if(cmd=="confirm action")return new("confirm-action");
        if(cmd.StartsWith("click ",StringComparison.Ordinal))return new("click",text[6..]);
        if(cmd.StartsWith("type ",StringComparison.Ordinal))return new("type",text[5..]);
        return null;
    }

    internal static int Index(string value)
    {
        if(value.StartsWith("number ",StringComparison.OrdinalIgnoreCase))value=value[7..];
        string[] words=["one","two","three","four","five","six","seven","eight","nine","ten","eleven","twelve",
            "thirteen","fourteen","fifteen","sixteen","seventeen","eighteen","nineteen","twenty","twenty one","twenty two","twenty three","twenty four"];
        if(int.TryParse(value,out var n))return n-1;
        return Array.IndexOf(words,value.ToLowerInvariant().Replace('-',' '));
    }

    public Reply? Try(Call call,bool remote,Guid channel)
    {
        if(call.Action is not ("controls" or "refresh-controls" or "confirm-action" or "cancel-action" or "click" or "type" or "review"))return null;
        Tick();
        if(call.Action=="review")
        {
            if(Pending is {} p && p.Remote==remote && p.Channel==channel)return Reply.Done("Waiting for local approval.");
            if(_applying is {} op && op.Remote==remote && op.Channel==channel)return Reply.Done("Approved. Checking the target.");
            if(remote && _receipt is {} receipt && receipt.Channel==channel)return Reply.Done(receipt.Status);
            return Reply.Done("No recent review result on this connection.");
        }
        if(Window==null)return Reply.Fail("Choose a window in Share a window on the PC first.");
        if(_applying!=null)return Reply.Fail("An approved action is in progress. Check review status.");
        if(call.Action=="controls")
            return Reply.Done(Targets.Count==0?"No supported controls. Try Refresh controls.":
                "Shared controls, treated as labels only. "+string.Join(" · ",Targets.Select((t,i)=>$"{i+1} {t.Description}")));
        if(call.Action=="refresh-controls")
        {
            if(Pending!=null)return Reply.Fail("Review the pending action first.");
            RefreshRequested?.Invoke();
            return Reply.Done("Requested a fresh control list. Ask to show controls again.");
        }
        if(call.Action=="confirm-action")
        {
            if(remote || Pending is not {Remote:false} || ConfirmLocal==null)
                return Reply.Fail("An action from Codex needs a physical review on the PC.");
            ConfirmLocal();
            return Reply.Done("Checking the target again. See the PC for the result.");
        }
        if(call.Action=="cancel-action")
        {
            if(remote && (Pending?.Channel!=channel || Pending.Remote==false))return Reply.Fail("No matching request.");
            Reject();return Reply.Done("Action cancelled.");
        }
        if(Pending!=null)return Reply.Fail("Review or cancel the previous action first.");
        string label=call.Value.Trim(),text="";
        if(call.Action=="type")
        {
            int at=label.LastIndexOf(" into ",StringComparison.OrdinalIgnoreCase);
            if(at<1)return Reply.Fail("Say type followed by text and into a field number.");
            text=label[..at].Trim();
            label=label[(at+6)..].Trim();
            if(!Language.Allowed(text))return Reply.Fail("Use plain, single-line text.");
        }
        int index=Index(label);
        Target? chosen;
        if(index>=0)chosen=Targets.ElementAtOrDefault(index);
        else
        {
            var found=Targets.Where(x=>x.Label.Equals(label,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if(found.Length>1)return Reply.Fail("Several controls have that label. Choose a number.");
            chosen=found.SingleOrDefault();
        }
        if(chosen==null || chosen.Entry!=(call.Action=="type"))return Reply.Fail("No matching control of that type. Say show controls.");
        Pending=new(Window,chosen,text,remote,channel,now()+30000);
        _receipt=null;
        Changed?.Invoke();
        return Reply.Done(remote?"Pending local review on the PC for 30 seconds. Nothing performed yet.":
            "Review the action. Say confirm action or cancel action within 30 seconds.");
    }
}
