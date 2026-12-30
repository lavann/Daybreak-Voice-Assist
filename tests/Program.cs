using Daybreak.Voice;
using System.IO;
using System.Speech.Synthesis;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class Program
{
    private static int _checks;
    private static void Check(bool condition,string label)
    {
        if(!condition) throw new Exception(label);
        _checks++;
    }
    private sealed class Fake : IDesktop
    {
        public bool Unlocked {get;set;}=true;
        public Uri? LastUrl;
        public AppChoice? LastApp;
        public string? Navigation;
        public int Actions;
        public bool Web(Uri uri){Actions++;LastUrl=uri;return true;}
        public bool Start(AppChoice app){Actions++;LastApp=app;return true;}
        public Reply Navigate(string action){Actions++; Navigation=action;return Reply.Done("Sent");}
    }

    [STAThread]
    public static void Main(string[] args)
    {
        if (DesktopFixture.Run(args)) return;
        if (args is ["--render",string png]) {Render(png);return;}
        long time=0;
        var pc=new Fake();
        var gate=new Controls(pc,()=>time);
        var craft=new AppChoice("Minecraft Launcher",[2]);
        gate.Defaults([new("Calculator",[1]),craft,new("Private",[3])]);
        Check(Language.Parse("Open browser")==new Call("web"),"open");
        Check(Language.Parse("open my DEFAULT browser!")==new Call("web"),"default");
        Check(Language.Parse("search for Minecraft")==new Call("search","Minecraft"),"follow up");
        Check(Language.Parse("  Daybreak   open   mine craft ",true)==new Call("app","Minecraft"),"alias");
        Check(Language.Parse("open notepad",true)==null,"wake required");
        Check(Language.Parse("Daybreak pause control",true)==new Call("pause"),"pause phrase");
        Check(Language.Parse("go forward")==new Call("browser","forward"),"browser");
        Check(!Language.Confident(new("web"),.61f,true) && Language.Confident(new("web"),.61f,false),"wake threshold");
        Check(!Language.Confident(new("app","Calculator"),.4f,false),"reject low confidence");
        Check(Language.Parse("open browser\nbad")==null && Language.Parse(new string('x',321))==null,"limits");
        Check(Language.Parse("erase my files")==null && Language.Parse(null)==null,"unknown");
        Check(!gate.Run(new("web"),true).Ok && pc.Actions==0,"paused by default");
        Check(!gate.Run(new("app","Private"),false).Ok && pc.Actions==0,"unshared");
        gate.Enable(2);
        Check(!gate.Active,"duration");
        gate.Enable(15);
        Check(gate.Active && gate.Minutes==15,"explicit grant");
        Check(gate.Run(Language.Parse("open Minecraft")!,true).Ok && pc.LastApp==craft,"catalogue target");
        Check(gate.Run(new("web"),true).Ok && pc.LastUrl?.Host=="www.google.com","default browser");
        string query="chess &x=1# + å /? | text";
        Check(gate.Run(new("search",query),true).Ok && pc.LastUrl!.AbsoluteUri.EndsWith(Uri.EscapeDataString(query)) &&
            pc.LastUrl.Fragment.Length==0 && !pc.LastUrl.Query.Contains('&'),"search is data, not a URL or options");
        Check(gate.Run(new("browser","up"),true).Ok && pc.Navigation=="up","navigation");
        int count=pc.Actions;
        foreach(var name in new[]{"cmd.exe /c dir","C:\\app.exe","https://example.org","Minecraft --options",""})
            Check(!gate.Run(new("app",name),true).Ok && pc.Actions==count,"no executable or argument input");
        Check(!gate.Run(new("browser","submit"),true).Ok && pc.Actions==count,"no freeform keys");
        gate.Remove("Minecraft");
        Check(!gate.Run(new("app","Minecraft"),true).Ok && pc.Actions==count,"missing Minecraft");
        time=900000;
        Check(!gate.Run(new("web"),true).Ok && pc.Actions==count,"expiry");
        gate.Enable(60);pc.Unlocked=false;
        Check(!gate.Run(new("web"),true).Ok && !gate.Active && pc.Actions==count,"lock");
        pc.Unlocked=true;
        gate.Enable(15);
        Check(gate.Run(new("pause"),true).Ok && !gate.Active,"remote pause");
        gate.Enable(15);
        var server=new McpServer(c=>Task.FromResult(gate.Run(c,true)));
        string Rpc(string method,object p)=>server.ProcessLine(JsonSerializer.Serialize(new {jsonrpc="2.0",id=7,method,@params=p})).GetAwaiter().GetResult()!;
        Check(Rpc("tools/list",new{}).Contains("-32002"),"initialize required");
        Check(Rpc("initialize",new{protocolVersion="2025-06-18"}).Contains("2025-06-18"),"negotiation");
        Check(server.ProcessLine("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}").Result==null,"notification");
        using var listing=JsonDocument.Parse(Rpc("tools/list",new{}));
        Check(listing.RootElement.GetProperty("result").GetProperty("tools").GetArrayLength()==12,"advertised tools");
        Check(Rpc("resources/list",new{}).Contains("ui://daybreak/remote.html"),"panel discovery");
        using var panel=JsonDocument.Parse(Rpc("resources/read",new{uri="ui://daybreak/remote.html"}));
        var html=panel.RootElement.GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;
        Check(html.Contains("const embedded=true;") && html.Contains("ui/initialize") && html.Contains("connect-src 'none'"),"isolated touch panel");
        Check(Rpc("resources/read",new{uri="file:///nonexistent"}).Contains("Unknown resource"),"no other resource access");
        Check(Rpc("tools/call",new{name="daybreak_open_browser",arguments=new {url="bad"}}).Contains("-32602"),"strict schema");
        Check(Rpc("tools/call",new{name="daybreak_browser_control",arguments=new {action="enter"}}).Contains("-32602"),"no arbitrary key");
        Check(Rpc("tools/call",new{name="daybreak_open_app",arguments=new {name="Calculator",arguments="unexpected"}}).Contains("-32602"),"no command line");
        Check(Rpc("tools/call",new{name="daybreak_search_web",arguments=new{query="Minecraft"}}).Contains("\"isError\":false")&&
            pc.LastUrl!.Query=="?q=Minecraft","search tool");
        Check(Rpc("tools/call",new{name="daybreak_pause"}).Contains("\"isError\":false") &&
            Rpc("tools/call",new{name="daybreak_open_browser"}).Contains("\"isError\":true"),"pause stops actions");
        Check(Rpc("invalid",new{}).Contains("-32601") && server.ProcessLine("{").Result!.Contains("-32700"),"protocol errors");
        Check(new Controls(pc,()=>0).Names.Count()==0,"no sharing across launches");
        ConversationChecks();
        InteractionChecks();
        LayoutChecks();
        AgentChecks.Run(Check);
        if(args.Contains("--speech")) Speech();
        if(args.Contains("--catalogue"))
        {
            var choices=WindowsDesktop.Apps().GetAwaiter().GetResult();
            Console.WriteLine($"Windows catalogue: {choices.Length} unique entries, Minecraft present: {choices.Any(a=>Language.AppName(a.Name)=="Minecraft")}");
            Check(choices.Length>0,"AppsFolder");
        }
        Console.WriteLine($"PASS {_checks} checks");
    }
    private static void LayoutChecks()
    {
        var first=new SharedWindow(1,1,2,"Example","Demo");
        var second=new SharedWindow(2,1,2,"Example","Second");
        var interaction=new Interaction(()=>0);
        string? last=null;
        bool stale=false;
        var moves=new WindowActions(interaction,(w,a)=>{last=a;return Reply.Done("ok");},w=>!stale);
        moves.Selected+=w=>interaction.Set(w,[]);
        var gate=new Controls(new Fake(),()=>0);
        gate.Features.Add(moves);
        gate.Enable(15);
        bool Say(string text)=>gate.Run(new("say",text),true).Ok;
        Check(!Say("snap left"),"unshared");
        moves.Remember(first);moves.Remember(second);
        Check(!Say("switch to Example"),"duplicate titles");
        Check(Say("switch to window two") && interaction.Window==second,"window selection");
        Check(Say("snap left") && last=="left" && Say("maximize it") && last=="maximise","move selected");
        Check(!Say("close everything"),"no destructive window commands");
        var work=new Area(-1921,40,1921,1040);
        var left=WindowsTargets.Arrange(work,false);
        var right=WindowsTargets.Arrange(work,true);
        Check(left.X==-1921 && left.Width+right.Width==1921 && left.X+left.Width==right.X &&
              right.X+right.Width==0 && right.Y==40,"adjacent work area halves");
        stale=true;
        Check(!Say("snap right") && last=="maximise","changed target refused");
        gate.Pause();
        Check(moves.Shared.Count==0 && interaction.Window==null,"pause clears shares");
    }
    private static void InteractionChecks()
    {
        long now=0;
        var pc=new Fake();
        var gate=new Controls(pc,()=>now);
        var view=new Interaction(()=>now);
        gate.Features.Add(view);
        var ch=Guid.NewGuid();
        Reply Remote(string text)=>gate.Run(new("say",text,ch),true);
        var window=new SharedWindow(11,42,7,"Test","Example");
        Target[] rows=[new("1","Refresh",false),new("2","Name",true),new("3","Refresh",false)];
        gate.Enable(15);
        Check(!Remote("show controls").Ok,"no implicit screen access");
        view.Set(window,rows);
        Check(Remote("show controls").Message.Contains("Field · Name"),"visible targets");
        Check(!Remote("click Refresh").Ok && !Remote("click two").Ok,"ambiguity or wrong type");
        Check(Remote("click number one").Ok && !Remote("click three").Ok,"single pending action");
        Check(!Remote("confirm action").Ok && view.Take(true,true)==null,"Codex cannot approve itself");
        Check(Remote("review status").Message.Contains("Waiting") &&
            !gate.Run(new("review","",Guid.NewGuid()),true).Message.Contains("Waiting"),"separate review states");
        var approved=view.Take(false,true)!;
        Check(approved?.Target==rows[0] && view.Take(false,true)==null,"approval is single-use");
        Check(Remote("review status").Message.Contains("Approved") && !Remote("click three").Ok,"review in progress");
        view.Finish(approved!,Reply.Done("Invoked"));
        Check(Remote("review status").Message=="Invoked","receipt after successful action");
        Check(Remote("type hello into two").Ok && view.Pending?.Text=="hello","draft");
        now+=30000;
        Check(view.Take(false,true)==null,"reject expired draft");
        Check(Remote("review status").Message.Contains("expired"),"expired receipt");
        Check(!Remote("type x into three").Ok && !Remote("click 999").Ok,"invalid targets");
        Remote("click one");view.Set(window,rows);
        Check(view.Pending==null,"list change cancels draft");
        Remote("click three");gate.Pause();
        Check(view.Pending==null && view.Window==null && !Remote("show controls").Ok,"pause forgets shared window");
    }
    private static void ConversationChecks()
    {
        var pc=new Fake();
        long clock=0;
        var gate=new Controls(pc,()=>clock);
        gate.Defaults([new("Minecraft Launcher",[2])]);
        gate.Enable(15);
        var a=Guid.NewGuid();var b=Guid.NewGuid();
        Reply Say(string text,Guid id)=>gate.Run(new("say",text,id),true);
        Check(Say("search for Minecraft",a).Ok && Say("open it",a).Ok && pc.LastApp!=null,"context action");
        Check(!Say("repeat that",b).Ok && !gate.Run(new("repeat"),false).Ok,"isolate contexts");
        Check(Say("add recipes",a).Ok && pc.LastUrl!.Query=="?q=Minecraft%20recipes","refine");
        Check(!Say("open nonexistent",a).Ok && Say("repeat that",a).Ok && pc.LastUrl!.Query.EndsWith("recipes"),"failed request keeps context");
        Check(Say("forget that",a).Ok && !Say("repeat that",a).Ok,"forget");
        Say("open browser",a);clock=300000;
        Check(!Say("repeat that",a).Ok,"idle expiry");
        Say("search for Minecraft",a);gate.Pause();gate.Enable(15);
        Check(!Say("open it",a).Ok,"revoke context");
    }
    private static void Speech()
    {
        Console.WriteLine("Windows recogniser: "+VoiceInput.English()?.Culture.Name);
        foreach(string phrase in new[]{"open browser","search for Minecraft","open Minecraft","Daybreak scroll down","Daybreak repeat that","Daybreak open browser",
            "Daybreak snap left","Daybreak click two","Daybreak type hello into three","Daybreak list agents","Daybreak read Hart 21","Daybreak confirm action","Daybreak stop listening"})
        {
            using var wav=new MemoryStream();
            using(var synth=new SpeechSynthesizer())
            {
                var voice=synth.GetInstalledVoices().First(v=>v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName=="en");
                synth.SelectVoice(voice.VoiceInfo.Name);
                synth.SetOutputToWaveStream(wav);synth.Speak(phrase);synth.SetOutputToNull();
            }
            wav.Position=0;
            bool wake=phrase.StartsWith("Daybreak");
            using var engine=VoiceInput.Create(["Calculator","Notepad"],wake,wake,wake,wake?["Hart 21","Studio"]:[]);
            engine.SetInputToWaveStream(wav);
            var heard=engine.Recognize(TimeSpan.FromSeconds(6));
            Console.WriteLine($"Synthesised {phrase} -> {heard?.Text ?? "(no match)"} · {heard?.Confidence:F2} · {engine.Grammars.Count} grammars");
            Check(heard!=null && Language.Parse(heard.Text)==Language.Parse(phrase),"speech recognition: "+phrase);
            Check(Language.Confident(Language.Parse(heard!.Text)!,heard.Confidence,phrase.StartsWith("Daybreak")),"voice threshold: "+phrase);
        }
    }
    private static void Render(string path)
    {
        var app=new Application();
        var w=new MainWindow();
        var root=(FrameworkElement)w.Content;
        w.HostLabel.Text="Studio PC   ·   Windows host";
        w.Connection.Text="Local bridge ready · no device requests yet";
        w.Enable.IsEnabled=w.Mic.IsEnabled=w.Add.IsEnabled=true;
        w.Choices.ItemsSource=new[]{"Photos"};w.Choices.SelectedIndex=0;
        foreach(var title in new[]{"Calculator", "Minecraft", "Notepad", "Paint"})
            w.Allowed.Children.Add(new System.Windows.Controls.Button{Content=title+"  ×",Style=(Style)w.FindResource("Sample")});
        root.Measure(new Size(960,784));root.Arrange(new Rect(0,0,960,784));root.UpdateLayout();
        var frame=new RenderTargetBitmap(960,784,96,96,PixelFormats.Pbgra32);
        var drawing=new DrawingVisual();
        using(var g=drawing.RenderOpen())
        {
            g.DrawRectangle(w.Background,null,new Rect(0,0,960,784));
            g.DrawRectangle(new VisualBrush(root),null,new Rect(24,20,912,752));
        }
        frame.Render(drawing);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));
        using var output=File.Create(path);png.Save(output);
        app.Shutdown();
    }
}
