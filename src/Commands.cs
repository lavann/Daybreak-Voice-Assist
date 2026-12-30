using System.Text.RegularExpressions;

namespace Daybreak.Voice;

internal sealed record Call(string Action, string Value = "", Guid Channel = default);
internal sealed record Reply(bool Ok, string Message)
{
    internal static Reply Fail(string message) => new(false, message);
    internal static Reply Done(string message) => new(true, message);
}

internal static class Language
{
    internal const int Limit = 320;
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.NonBacktracking);
    internal static string Normal(string text) => Spaces.Replace(text.Trim(), " ");
    internal static bool Allowed(string? value) => value is { Length: > 0 and <= Limit } &&
        !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
    internal static string AppName(string label) => Normal(label).ToLowerInvariant() switch
    {
        "mine craft" or "minecraft" or "minecraft launcher" or "mine craft launcher" => "Minecraft",
        "the calculator" => "Calculator",
        _ => Normal(label)
    };

    internal static Call? Parse(string? speech, bool requireWakeWord = false)
    {
        if (!Allowed(speech)) return null;
        string text = Normal(speech!);
        if (text.StartsWith("Daybreak ", StringComparison.OrdinalIgnoreCase)) text = text[9..].TrimStart();
        else if (requireWakeWord) return null;
        if(!text.StartsWith("type ",StringComparison.OrdinalIgnoreCase)) text=text.TrimEnd('.', '!', ' ');
        string lower = text.ToLowerInvariant();
        if (lower is "stop listening" or "stop" or "pause" or "pause control") return new("pause");
        if (lower is "status" or "are you online") return new("status");
        if (lower is "help" or "what can i say" or "what can i say?") return new("help");
        if (lower is "forget that" or "clear context") return new("forget");
        if (lower is "do that again" or "repeat that" or "again") return new("repeat");
        if (lower is "open it" or "launch it") return new("open-last");
        if (lower is "search for that" or "search for it") return new("search-last");
        if (Interaction.Parse(text) is { } control) return control;
        if (WindowActions.Parse(lower) is { } layout) return layout;
        if (Agents.Parse(text) is { } agent) return agent;
        if (lower.StartsWith("add ",StringComparison.Ordinal)) return new("refine", text[4..]);
        if (lower is "scroll up" or "scroll down" or "go back" or "go forward")
            return new("browser", lower[(lower.LastIndexOf(' ') + 1)..]);
        foreach (string prefix in new[] {"search the web for ", "search for ", "look up ", "search "})
            if (lower.StartsWith(prefix, StringComparison.Ordinal) && text.Length > prefix.Length)
                return new("search", text[prefix.Length..]);
        foreach (string prefix in new[] {"open ", "start ", "launch "})
        {
            if (!lower.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string name = text[prefix.Length..];
            if (name.ToLowerInvariant() is "browser" or "the browser" or "my browser" or "default browser"
                or "the default browser" or "my default browser" or "web browser" or "the web browser")
                return new("web");
            return new("app", AppName(name));
        }
        return null;
    }

    internal static Uri Web(string query) => new(query.Length == 0 ? "https://www.google.com/" :
        "https://www.google.com/search?q=" + Uri.EscapeDataString(query));

    internal static bool Confident(Call command, float confidence, bool handsFree) =>
        confidence >= (command.Action == "pause" ? .55f :
            handsFree ? .72f : command.Action == "web" ? .60f : .68f);
}

internal sealed record AppChoice(string Name, byte[] ShellId)
{
    public override string ToString() => Name;
}

internal interface IDesktop
{
    bool Unlocked { get; }
    bool Start(AppChoice app);
    bool Web(Uri address);
    Reply Navigate(string action);
}

// Authority lives in the visible desktop window. Neither a model nor a
// transcript can enrol applications, start listening or grant itself access.
internal sealed partial class Controls(IDesktop desktop, Func<long> now)
{
    private long _expiry;
    internal List<IFeature> Features { get; } = [];
    private readonly Dictionary<string, AppChoice> _apps = new(StringComparer.OrdinalIgnoreCase);
    internal IEnumerable<string> Names => _apps.Keys.OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
    internal bool Active => _expiry > now();
    internal int Minutes => (int)Math.Ceiling(Math.Max(0,_expiry-now()) / 60000d);
    internal void Enable(int minutes)
    {
        if (minutes is not (15 or 60 or 240) || !desktop.Unlocked) return;
        if (_expiry!=0) Pause();
        _history.Clear();
        _expiry = now() + 60000L * minutes;
    }
    internal void Pause()
    {
        _expiry=0;
        _history.Clear();
        foreach (var feature in Features) feature.Clear();
    }
    internal void Share(AppChoice app) => _apps[Language.AppName(app.Name)] = app;
    internal void Remove(string name) => _apps.Remove(name);
    internal void Defaults(IReadOnlyList<AppChoice> available)
    {
        foreach (string name in new[] { "Calculator", "Notepad", "Paint", "Minecraft Launcher", "Minecraft" })
        {
            if (name == "Minecraft" && _apps.ContainsKey(name)) continue;
            var matches = available.Where(a => a.Name.Equals(name,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (matches.Length == 1) Share(matches[0]);
        }
    }

    internal Reply Run(Call call, bool fromCodex)
    {
        Prune();
        if (!desktop.Unlocked) { Pause(); return Reply.Fail("This Windows session is unavailable. Resume locally."); }
        var channel=fromCodex ? call.Channel : Guid.Empty;
        if (call.Action=="say")
        {
            if (Language.Parse(call.Value) is not { } parsed)
                return Reply.Fail("I didn't recognise that command. Try open browser or search for a topic.");
            call=parsed;
        }
        if (call.Action == "status" && call.Value == "")
            return Reply.Done(Active ? $"Voice Assist is online. Codex control has {Minutes} minutes left. Apps: {string.Join(", ",Names)}." :
                "Voice Assist is online. Codex control is paused. Enable it on the Windows PC.");
        if (fromCodex && !Active) return Reply.Fail("Codex control is paused. Enable it on the PC.");
        if (call.Action=="help")
            return Reply.Done("Say open browser, search for a topic, add a word, or repeat that. Share a window for snap left and show controls. Share agents to ask for status.");
        if (call.Action == "pause" && call.Value == "") { Pause(); return Reply.Done("Daybreak control paused."); }
        if (call.Action=="forget") { _history.Remove((fromCodex,channel)); return Reply.Done("Conversation context cleared."); }
        if (call.Action is "repeat" or "open-last" or "search-last" or "refine")
        {
            if (Resolve(call,fromCodex,channel) is not { } resolved)
                return Reply.Fail("Please name the app or search topic. Context lasts five minutes.");
            call=resolved;
        }
        foreach(var feature in Features)
            if (feature.Try(call,fromCodex,channel) is { } result) return result;
        var reply=Execute(call);
        if (reply.Ok && call.Action is "app" or "web" or "search" or "browser")
            Remember(call,fromCodex,channel);
        return reply;
    }

    private Reply Execute(Call call)
    {
        if (call.Action == "web" && call.Value == "")
            return desktop.Web(Language.Web("")) ? Reply.Done("Sent the home page to your default browser.") : Reply.Fail("Windows could not open the browser.");
        if (!Language.Allowed(call.Value)) return Reply.Fail("Use a short, single-line command.");
        switch (call.Action)
        {
            case "app":
                var name=Language.AppName(call.Value);
                if (!_apps.TryGetValue(name,out var target))
                    return Reply.Fail(name=="Minecraft" ?
                        "Minecraft is unavailable. Check for Minecraft Launcher in the app list on this PC." :
                        "That app is not enabled. Choose it in Voice Assist on the PC.");
                return desktop.Start(target) ? Reply.Done($"Windows accepted the launch request for {target.Name}.") :
                    Reply.Fail("Windows could not start that app. Check the Start menu.");
            case "search":
                return desktop.Web(Language.Web(call.Value.Trim())) ? Reply.Done("Sent the search to your default browser.") :
                    Reply.Fail("Windows could not open the search.");
            case "browser" when call.Value is "up" or "down" or "back" or "forward":
                return desktop.Navigate(call.Value);
            default:
                return Reply.Fail("Unsupported action. Use the paired Codex task for visual interaction.");
        }
    }
}
