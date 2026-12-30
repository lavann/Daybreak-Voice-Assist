namespace Daybreak.Voice;

internal sealed class WindowActions(Interaction view, Func<SharedWindow,string,Reply> move,
    Func<SharedWindow,bool> same) : IFeature
{
    private readonly List<SharedWindow> _shared=[];
    internal event Action<SharedWindow>? Selected;
    internal IReadOnlyList<SharedWindow> Shared=>_shared;

    internal static Call? Parse(string lower)
    {
        string text=lower.Replace("maximize","maximise").Replace("minimize","minimise");
        if(text is "list windows" or "show windows")return new("windows");
        if(text.StartsWith("switch to ",StringComparison.Ordinal))return new("switch",text[10..]);
        string action=text switch
        {
            "minimise" or "minimise it" or "minimise window"=>"minimise",
            "maximise" or "maximise it" or "maximise window"=>"maximise",
            "restore" or "restore it" or "restore window"=>"restore",
            "focus window" or "bring it forward"=>"focus",
            "snap left" or "snap it left"=>"left",
            "snap right" or "snap it right"=>"right",
            "next monitor" or "next display"=>"next",
            _=>""
        };
        return action.Length>0 ? new("window",action) : null;
    }
    internal void Remember(SharedWindow window)
    {
        _shared.RemoveAll(w=>w.Handle==window.Handle && w!=window);
        if(_shared.Contains(window))return;
        if(_shared.Count==8)_shared.RemoveAt(0);
        _shared.Add(window);
    }

    public void Clear(){_shared.Clear();view.Clear();}
    public void Tick(){}

    public Reply? Try(Call command,bool remote,Guid channel)
    {
        if(command.Action is not ("windows" or "window" or "switch"))return null;
        if(_shared.Count==0)return Reply.Fail("Share the exact windows on the PC first.");
        if(command.Action=="windows")
            return Reply.Done(string.Join(", ",_shared.Select((w,i)=>$"{i+1} {w.App}"+(w==view.Window?" selected":""))));
        if(view.Pending!=null)return Reply.Fail("Review or cancel the current action first.");
        SharedWindow? target=view.Window;
        string action=command.Value;
        if(command.Action=="switch")
        {
            string name=command.Value;
            if(name.StartsWith("window ",StringComparison.OrdinalIgnoreCase))name=name[7..];
            int index=Interaction.Index(name);
            if(index>=0)target=_shared.ElementAtOrDefault(index);
            else
            {
                var found=_shared.Where(w=>w.App.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
                target=found.Length==1?found[0]:null;
            }
            action="focus";
        }
        if(target==null || !_shared.Contains(target))return Reply.Fail("Choose a shared window by number. Say list windows.");
        if(!same(target))
        {
            if(target==view.Window)view.Clear();
            return Reply.Fail("The window changed or closed. Share it again.");
        }
        if(action is not ("focus" or "minimise" or "maximise" or "restore" or "left" or "right" or "next"))
            return Reply.Fail("Unknown layout. No change.");
        var result=move(target,action);
        if(result.Ok && (command.Action=="switch" || target!=view.Window)) Selected?.Invoke(target);
        return result;
    }
}
