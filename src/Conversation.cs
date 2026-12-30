namespace Daybreak.Voice;

internal sealed partial class Controls
{
    private sealed record Context(Call Last, string? Subject, long Until);
    private readonly Dictionary<(bool,Guid),Context> _history = new();
    internal bool LocalContext => _history.TryGetValue((false,Guid.Empty),out var value) && value.Until>now();

    internal void Prune()
    {
        long at=now();
        if (_expiry!=0 && _expiry<=at) Pause();
        foreach(var feature in Features) feature.Tick();
        foreach (var key in _history.Keys.Where(k=>_history[k].Until<=at).ToArray())
            _history.Remove(key);
    }

    private void Remember(Call call,bool remote,Guid channel)
    {
        var key=(remote,channel);
        if (_history.Count>=32 && !_history.ContainsKey(key))
            _history.Remove(_history.MinBy(p=>p.Value.Until).Key);
        string? subject=call.Action switch
        {
            "search" or "app"=>call.Value.Trim(),
            "browser"=>_history.GetValueOrDefault(key)?.Subject,
            _=>null
        };
        _history[key]=new(call,subject,now()+300000);
    }

    private Call? Resolve(Call next,bool remote,Guid channel)
    {
        if (!_history.TryGetValue((remote,channel),out var context)) return null;
        if (next.Action=="repeat") return context.Last;
        return context.Subject is not { } topic ? null : next.Action switch
        {
            "open-last"=>new("app",Language.AppName(topic)),
            "search-last"=>new("search",topic),
            "refine" when next.Value.Length>0 =>new("search",topic+" "+next.Value),
            _=>null
        };
    }
}
