using Daybreak.Voice;
using System.Text.Json;

internal static partial class Program
{
    private static int _checks;
    private static void Check(bool ok,string why)
    {
        if(!ok)throw new Exception(why);
        _checks++;
    }
    private sealed class Fake : IDesktop
    {
        public bool Unlocked {get;set;}=true;
        public int Actions;
        public int Disclosures;
        public Uri? Address;
        public SharedWindow BrowserWindow=new(12,21,314,"chrome","Example window");
        public AppChoice[] Apps=[new("Minecraft Launcher",[7]),new("Calculator",[8]),new("Other",[9])];
        public Target[] Labels=[new("a","Press sample",false),new("b","Sample field",true)];
        public AppChoice[] Catalogue()=>Apps;
        public bool Start(AppChoice app){Actions++;return true;}
        public bool Web(Uri address){Address=address;Actions++;return true;}
        public SharedWindow Browser()=>BrowserWindow;
        public SharedWindow? Foreground()=>ForegroundAvailable ? BrowserWindow : null;
        public bool ForegroundAvailable=true;
        public int Captures;
        public bool ChangeDuringCapture;
        public Surface Screen=new(new(-2000,60,1600,900,144,12),1280,720,"Example","field");
        public Gesture? LastInput;
        public Reply Input(SharedWindow w,Surface image,Gesture action,long deadline)
        {
            if(image!=Screen)return Reply.Fail("Changed");
            LastInput=action;
            Actions++;
            return Reply.Done("Sent");
        }
        public Reply Capture(SharedWindow w,long deadline,bool bindInput)
        {
            Captures++;
            if(ChangeDuringCapture)ForegroundAvailable=false;
            return new(true,"Simulated image",[255,216,255,217],bindInput?Screen:null);
        }
        public Reply Navigate(SharedWindow w,string action){Actions++;return Reply.Done("Sent");}
        public SharedWindow[] Windows(){Disclosures++;return [BrowserWindow];}
        public bool Same(SharedWindow w)=>w==BrowserWindow;
        public Target[] Scan(SharedWindow w){Disclosures++;return Labels;}
        public Reply Move(SharedWindow w,string action){Actions++;return Reply.Done("Requested");}
        public Reply Apply(Proposal p)
        {
            if(!Labels.Contains(p.Target))return Reply.Fail("Changed");
            Actions++;return Reply.Done(p.Text);
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if(DesktopFixture.Run(args))return 0;
        long clock=500;
        var pc=new Fake();
        McpServer New()=>new(new Commands(pc,()=>clock),()=>clock);
        var server=New();
        int n=0;
        string? Send(object packet)=>server.Receive(JsonSerializer.Serialize(packet));
        JsonElement Decode(string? json)
        {
            using var d=JsonDocument.Parse(json!);
            return d.RootElement.Clone();
        }
        JsonElement Rpc(string method,object data)=>Decode(Send(new {id=++n,jsonrpc="2.0",method,@params=data}));
        JsonElement Call(string name,object? data=null)=>Rpc("tools/call",new{name="daybreak_"+name,arguments=data??new{}});
        string Ask(string name,object? data=null,string? token=null)
        {
            var r=Call(name,data);
            Check(r.GetProperty("method").GetString()=="elicitation/create","expected a client request for "+name);
            if(token!=null)Check(r.GetProperty("params").GetProperty("message").GetString()!.Contains(token),"exact preview");
            return r.GetProperty("id").GetString()!;
        }
        JsonElement Accept(string key)=>Decode(Send(new{jsonrpc="2.0",id=key,result=new{action="accept",content=new{approve=true}}}));
        bool Failed(JsonElement r)=>r.GetProperty("result").GetProperty("isError").GetBoolean();
        string Text(JsonElement r)=>r.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
        JsonElement Data(JsonElement r)=>Decode(Text(r));
        void Init(object cap,string rev="2025-11-25")
        {
            var r=Rpc("initialize",new{protocolVersion=rev,capabilities=cap});
            Check(r.GetProperty("result").GetProperty("protocolVersion").GetString()==rev,"version");
            Check(Send(new{jsonrpc="2.0",method="notifications/initialized"})==null,"no reply to notification");
        }

        Check(Rpc("tools/list",new{}).TryGetProperty("error",out _),"initialize first");
        Init(new{});
        Check(!Data(Call("status")).GetProperty("formSupport").GetBoolean(),"unsupported client status");
        Check(Failed(Call("open_browser")) && pc.Actions==0,"client lacks forms");
        server=New();Init(new{elicitation=new{url=new{}}});
        Check(Failed(Call("windows")) && pc.Disclosures==0,"URL-only elicitation not sufficient");
        server=New();Init(new{elicitation=new{form=new{}}});
        Check(Rpc("tools/list",new{}).GetProperty("result").GetProperty("tools").GetArrayLength()==11,"tool catalogue");
        Check(Data(Call("status")).GetProperty("formSupport").GetBoolean(),"forms supported");
        Check(Call("open_browser",new{approve=true}).TryGetProperty("error",out _),"no approval argument");
        Check(Call("approve").TryGetProperty("error",out _),"no approval tool");
        var key=Ask("open_browser");
        Check(pc.Actions==0 && Failed(Call("windows")),"no execution or queued requests");
        Check(Send(new{jsonrpc="2.0",id="wrong",result=new{action="accept",content=new{approve=true}}})==null,"wrong request");
        Check(!Failed(Accept(key)) && pc.Actions==1 && pc.Address!.Host=="www.google.com","one dispatch");
        Check(Send(new{jsonrpc="2.0",id=key,result=new{action="accept",content=new{approve=true}}})==null && pc.Actions==1,"no replay");
        foreach(object reply in new object[]{new{action="decline"},new{action="cancel"},new{action="accept"},
            new{action="accept",content=new{approve=false}},new{action="accept",content=new{approve="true"}},
            new{action="accept",content=new{approve=true,query="replace"}}})
        {
            var pending=Ask("search_web",new{query="Minecraft"},"Minecraft");
            Check(Failed(Decode(Send(new{jsonrpc="2.0",id=pending,result=reply}))) && pc.Actions==1,"no implicit approval");
        }
        key=Ask("open_browser");clock+=McpServer.ReviewMs;
        Check(Failed(Accept(key)) && pc.Actions==1,"expiry");
        key=Ask("check_approval");clock+=McpServer.ReviewMs;
        Check(Failed(Decode(server.Expire())) && server.Remaining==null,"idle timeout");
        key=Ask("open_browser");
        Send(new{jsonrpc="2.0",method="notifications/cancelled",@params=new{requestId=n}});
        Check(server.Remaining==null && pc.Actions==1,"cancel");
        key=Ask("open_browser");pc.Unlocked=false;
        Check(Failed(Accept(key)) && pc.Actions==1,"lock while waiting");
        pc.Unlocked=true;
        Check(!Failed(Accept(Ask("check_approval"))) && pc.Actions==1,"safe pairing check");
        Check(Failed(Call("open_app",new{name="Other"})) && Failed(Call("open_app",new{name="Notepad"})),"unlisted and missing app");
        Check(!Failed(Accept(Ask("open_app",new{name="Minecraft"},"Minecraft Launcher"))),"launcher alias");
        key=Ask("open_app",new{name="Calculator"});
        pc.Apps=[new("Calculator",[99])];
        Check(Failed(Accept(key)) && pc.Actions==2,"changed app identity");
        Check(Failed(Call("search_web",new{query="token test"})),"no obvious secret in prompt");
        var phrase="chess &x=1 #";
        Check(!Failed(Accept(Ask("search_web",new{query=phrase}))) && pc.Address!.Query=="?q="+Uri.EscapeDataString(phrase),"encoded search");
        key=Ask("browser_control",new{action="down"},"Example window");
        pc.BrowserWindow=pc.BrowserWindow with{Caption="Changed"};
        Check(Failed(Accept(key)) && pc.Actions==3,"different browser window");
        key=Ask("windows");Check(pc.Disclosures==0,"window information not disclosed first");
        string window=Data(Accept(key)).GetProperty("untrustedWindowLabels")[0].GetProperty("window").GetString()!;
        Check(!Failed(Accept(Ask("window",new{window,action="left"}))),"window operation");
        var controls=Data(Accept(Ask("controls",new{window}))).GetProperty("untrustedControlLabels");
        string button=controls[0].GetProperty("control").GetString()!,field=controls[1].GetProperty("control").GetString()!;
        Check(Failed(Call("type",new{control=button,text="hello"})) && Failed(Call("click",new{control=field})),"target types");
        Check(!Failed(Accept(Ask("type",new{control=field,text="Quiet studio"},"Quiet studio"))),"fill");
        Check(Failed(Call("click",new{control=button})),"refresh after action");
        var current=Data(Accept(Ask("controls",new{window}))).GetProperty("untrustedControlLabels");
        key=Ask("click",new{control=current[0].GetProperty("control").GetString()},"Press sample");
        pc.Labels=[];
        Check(Failed(Accept(key)) && pc.Actions==5,"changed target");
        clock+=180000;
        Check(Failed(Call("controls",new{window})) && pc.Disclosures==3,"window reference expiry");
        server=New();Init(new{elicitation=new{}},"2025-06-18");
        Check(!Failed(Accept(Ask("check_approval"))),"legacy form");
        CheckCloud();
        CheckVision();
        CheckGestures();
        Console.WriteLine($"PASS {_checks} protocol, action and approval checks");
        return 0;
    }
}
