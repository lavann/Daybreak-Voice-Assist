using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Daybreak.Voice;

internal sealed record AppChoice(string Name, byte[] ShellId);
internal sealed record SharedWindow(nint Handle,int Process,long Started,string App,string Caption);
internal sealed record Target(string Id,string Label,bool Entry);
internal sealed record Proposal(SharedWindow Window,Target Target,string Text,long Until);
internal sealed record Reply(bool Ok,string Message,byte[]? Jpeg=null,Surface? Surface=null)
{
    internal static Reply Fail(string message)=>new(false,message);
    internal static Reply Done(string message)=>new(true,message);
    internal static Reply Data(object value)=>Done(JsonSerializer.Serialize(value));
}
internal sealed record Plan(string Review,Func<long,Reply> Apply,long Until=long.MaxValue,object? Preview=null);

internal interface IDesktop
{
    bool Unlocked { get; }
    AppChoice[] Catalogue();
    bool Start(AppChoice app);
    bool Web(Uri address);
    SharedWindow? Browser();
    SharedWindow? Foreground();
    Reply Capture(SharedWindow target,long deadline,bool bindInput);
    Reply Input(SharedWindow window,Surface image,Gesture action,long deadline);
    Reply Navigate(SharedWindow browser,string action);
    SharedWindow[] Windows();
    bool Same(SharedWindow window);
    Target[] Scan(SharedWindow window);
    Reply Move(SharedWindow window,string action);
    Reply Apply(Proposal proposal);
}

internal sealed partial class Commands(IDesktop desktop, Func<long> now, IEnumerable<string>? extraApps=null)
{
    internal static readonly string[] Defaults=["Calculator","Notepad","Paint","Minecraft Launcher","Minecraft",
        "Minecraft for Windows","Microsoft Edge","Firefox","Google Chrome","Word","Excel","PowerPoint","Spotify","Photos"];
    private readonly HashSet<string> _allowed=new(Defaults.Concat(extraApps??[]),StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,SharedWindow> _windows=[];
    private readonly Dictionary<string,(SharedWindow Window,Target Target)> _controls=[];
    private long _expires;
    internal bool Available=>desktop.Unlocked;
    internal static bool Plain(string? value,int limit=320) => !string.IsNullOrWhiteSpace(value) &&
        value.Length<=limit && !value.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c) is
            UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

    // Untrusted window captions, app names, labels and text are displayed as
    // quoted data. Escape markup so a title cannot turn into a link or button.
    private static readonly JsonSerializerOptions Display=new()
        {Encoder=System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)};
    private static string Quote(string text)=>JsonSerializer.Serialize(text,Display).Replace("*","\\u002a")
        .Replace("[","\\u005b").Replace("]","\\u005d").Replace("_","\\u005f");
    private static string Describe(SharedWindow w)=>$"{Quote(w.App)} window {Quote(w.Caption)}";
    private static readonly Regex Sensitive=new(@"(?:\b(?:bearer|password|passcode|secret|token|api.?key|private key)\b|(?:\d[ -]?){13,}|[a-z0-9_/-]{36,})",
        RegexOptions.NonBacktracking|RegexOptions.CultureInvariant|RegexOptions.IgnoreCase);
    private static string Key()=>Guid.NewGuid().ToString("N")[..16];
    private static string Field(JsonElement args,string key) => args.ValueKind==JsonValueKind.Object &&
        args.TryGetProperty(key,out var value) && value.ValueKind==JsonValueKind.String ? value.GetString()??"" : "";
    private static void Require(bool ok,string why)
    {
        if(!ok)throw new ArgumentException(why);
    }

    internal void Clear()
    {
        _shot=null;
        _windows.Clear();
        _controls.Clear();
        _expires=0;
    }

    internal Plan Prepare(string name,JsonElement args,bool input=false)
    {
        if(now()>=_expires)Clear();
        if(!Available){ Clear();throw new ArgumentException("The active Windows desktop must be unlocked."); }
        if(input && IsGesture(name))return PrepareGesture(name,args);
        _shot=null;
        switch(name)
        {
            case "daybreak_check_approval":
                return new("Test approval only. Nothing on the PC will change.",_=>Reply.Done("Approval received. No PC action was taken."));
            case "daybreak_active_window":
                var current=desktop.Foreground()??throw new ArgumentException("No eligible foreground window.");
                return new("Share the current app name, window title and a temporary ID? The title can contain private information. No image.",until=>
                {
                    if(now()>=until || !Available || desktop.Foreground()!=current)return Reply.Fail("The active window changed.");
                    Clear();
                    string id=Key();
                    _windows[id]=current;
                    _expires=now()+180000;
                    return Reply.Data(new{window=id,untrustedApp=current.App,untrustedTitle=current.Caption,expiresInSeconds=180});
                });
            case "daybreak_screenshot":
                var target=_windows.GetValueOrDefault(Field(args,"window"))??throw new ArgumentException("First share the active window or list windows.");
                Require(Valid(target) && desktop.Foreground()==target,"That window must still be in front. Check the active window again.");
                return new($"Send ONE current image of {Describe(target)} to this chat?\nEverything the app draws inside that window may be visible, including personal data. Decline if sensitive. No other windows or ongoing feed.",until=>
                {
                    long deadline=Math.Min(until,_expires);
                    if(now()>=deadline || !Valid(target) || desktop.Foreground()!=target)return Reply.Fail("Window changed or expired.");
                    var image=desktop.Capture(target,deadline,input);
                    if(now()>=deadline || !Valid(target) || desktop.Foreground()!=target)
                        return Reply.Fail("Window changed during capture. Image discarded.");
                    return input ? BindImage(image,target) : image;
                });
            case "daybreak_open_browser":
                return new("Open the Google home page in the default Windows browser?",_=>Web(""));
            case "daybreak_search_web":
                string phrase=Field(args,"query");
                Require(Plain(phrase) && !Sensitive.IsMatch(phrase),"Use a short non-sensitive search phrase.");
                return new($"Send this exact search to Google in the default browser?\n{Quote(phrase)}",_=>Web(phrase));
            case "daybreak_open_app":
                return Launch(Field(args,"name"));
            case "daybreak_browser_control":
                var browser=desktop.Browser()??throw new ArgumentException("No supported browser is in front.");
                var navigation=Field(args,"action");
                Require(navigation is "up" or "down" or "back" or "forward","Invalid navigation.");
                return new($"Navigate {navigation} in {Describe(browser)}?",_=>
                    desktop.Browser()==browser ? desktop.Navigate(browser,navigation) : Reply.Fail("Foreground browser changed."));
            case "daybreak_windows":
                return new("Share up to 40 eligible window titles and app names with this conversation? Titles may contain private information.",_=>ListWindows());
            case "daybreak_window":
            case "daybreak_controls":
                string windowId=Field(args,"window");
                var selected=_windows.GetValueOrDefault(windowId)??throw new ArgumentException("List windows again to select a current window.");
                if(name=="daybreak_controls")
                    return new($"Share up to 24 accessible button and field labels in {Describe(selected)}? Labels may be private.",_=>
                        Valid(selected) ? ListControls(selected) : Reply.Fail("Window changed or expired."));
                string layout=Field(args,"action");
                Require(layout is "focus" or "minimise" or "maximise" or "restore" or "left" or "right" or "next","Invalid layout.");
                string verb=layout switch {"left"=>"Snap left","right"=>"Snap right","next"=>"Move to next display",_=>layout};
                return new($"{verb} · {Describe(selected)}?",_=>Valid(selected)?desktop.Move(selected,layout):Reply.Fail("Window changed or expired."));
            case "daybreak_click":
            case "daybreak_type":
                Require(_controls.TryGetValue(Field(args,"control"),out var pair),"List controls again to select a current control.");
                bool typing=name=="daybreak_type";
                Require(pair.Target.Entry==typing,"This control does not support that action.");
                string text=typing?Field(args,"text"):"";
                Require(!typing || Plain(text) && !Sensitive.IsMatch(text),"Use short plain text. Do not enter secrets.");
                string prompt=typing?$"Set empty field {Quote(pair.Target.Label)} to {Quote(text)} without submitting":
                    $"Invoke {Quote(pair.Target.Label)}";
                return new($"{prompt} in {Describe(pair.Window)}?",deadline=>
                {
                    _controls.Clear();
                    return Valid(pair.Window) ? desktop.Apply(new(pair.Window,pair.Target,text,Math.Min(deadline,_expires))) :
                        Reply.Fail("Window changed or expired.");
                });
            default:throw new ArgumentException("Unknown tool.");
        }
    }

    private bool Valid(SharedWindow w) => now()<_expires && desktop.Same(w);
    private Reply Web(string text)
    {
        var address=new Uri(text.Length==0?"https://www.google.com/":"https://www.google.com/search?q="+Uri.EscapeDataString(text));
        return desktop.Web(address)?Reply.Done("Request dispatched to the default browser. Page contents are unverified."):
            Reply.Fail("Windows could not open the browser.");
    }

    private Plan Launch(string name)
    {
        Require(Plain(name,100) && _allowed.Contains(name),"That app is not on the host allowlist.");
        var apps=desktop.Catalogue();
        string label=name.Equals("Minecraft",StringComparison.OrdinalIgnoreCase) &&
            apps.Any(a=>a.Name.Equals("Minecraft Launcher",StringComparison.OrdinalIgnoreCase))?"Minecraft Launcher":name;
        var choices=apps.Where(a=>a.Name.Equals(label,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        Require(choices.Length==1,"No unique installed Start app matched that name.");
        var choice=choices[0];
        return new($"Launch installed Start app {Quote(choice.Name)} without arguments?",_=>
        {
            var fresh=desktop.Catalogue().Where(a=>a.Name.Equals(label,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if(fresh.Length!=1 || !fresh[0].ShellId.SequenceEqual(choice.ShellId) || !Available)
                return Reply.Fail("The application changed. Request it again.");
            return desktop.Start(fresh[0]) ? Reply.Done("Windows accepted the launch request. Check the app before continuing."):
                Reply.Fail("Windows could not launch that app.");
        });
    }

    private Reply ListWindows()
    {
        Clear();
        List<object> rows=[];
        foreach(var w in desktop.Windows().Where(w=>Plain(w.App,100)&&Plain(w.Caption,240)).Take(40))
        {
            var id=Key();
            _windows[id]=w;
            rows.Add(new{window=id,app=w.App,caption=w.Caption});
        }
        _expires=now()+180000;
        return Reply.Data(new{untrustedWindowLabels=rows,expiresInSeconds=180});
    }

    private Reply ListControls(SharedWindow w)
    {
        _controls.Clear();
        List<object> rows=[];
        var targets=desktop.Scan(w);
        if(!Valid(w))return Reply.Fail("Window changed while reading it.");
        foreach(var t in targets.Where(t=>Plain(t.Label,96))
            .GroupBy(t=>(t.Entry,t.Label)).Where(group=>group.Count()==1).Select(group=>group.Single()).Take(24))
        {
            string id=Key();
            _controls[id]=(w,t);
            rows.Add(new{control=id,label=t.Label,operation=t.Entry?"type":"click"});
        }
        return Reply.Data(new{untrustedControlLabels=rows});
    }
}
