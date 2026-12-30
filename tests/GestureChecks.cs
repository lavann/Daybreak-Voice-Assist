using System.Text.Json;
using Daybreak.Voice;

internal static partial class Program
{
    private static void CheckGestures()
    {
        var pc=new Fake();
        long t=400;
        int id=0;
        McpServer New(bool input)=>McpServer.ChatGpt(()=>new Commands(pc,()=>t),()=>t,true,"Desk",true,input);
        var server=New(false);
        JsonElement Rpc(string method,object parameters)=>JsonSerializer.Deserialize<JsonElement>(
            server.Receive(JsonSerializer.Serialize(new{jsonrpc="2.0",id=++id,method,@params=parameters}))!);
        JsonElement Call(string name,object? data=null,string chat="A")=>Rpc("tools/call",
            new{name="daybreak_"+name,arguments=data??new{},_meta=new Dictionary<string,string>{{"openai/session",chat}}});
        JsonElement Meta(JsonElement r)=>r.GetProperty("result").GetProperty("_meta").GetProperty("daybreakReview");
        string Ticket(JsonElement r)=>Meta(r).GetProperty("ticket").GetString()!;
        JsonElement Decide(string token,string choice="allow",string chat="A")=>Call("review",new{ticket=token,choice},chat);
        bool Bad(JsonElement r)=>r.TryGetProperty("error",out _) ||
            (r.GetProperty("result").TryGetProperty("isError",out var v) && v.GetBoolean());
        JsonElement Data(JsonElement r)=>JsonSerializer.Deserialize<JsonElement>(
            r.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!);
        void Init(){
            Rpc("initialize",new{protocolVersion="2025-11-25"});
            Decide(Ticket(Call("check_approval")));
        }
        Init();
        Check(Bad(Call("pointer",new{snapshot="0011223344556677",action="click",x=5,y=2})),"no implicit input");
        server=New(true);
        Init();
        var listing=Rpc("tools/list",new{}).GetProperty("result").GetProperty("tools");
        Check(listing.GetArrayLength()==19 && Data(Call("status")).GetProperty("inputEnabled").GetBoolean(),"input catalogue");
        string Image(){
            var window=Data(Decide(Ticket(Call("active_window")))).GetProperty("window").GetString();
            var snap=Data(Decide(Ticket(Call("screenshot",new{window}))));
            return snap.GetProperty("snapshot").GetString()!;
        }
        string snapshot=Image();
        object Click()=>new{snapshot,action="click",x=639,y=310};
        Check(!Bad(Call("result")),"receipt is independent");
        Decide(Ticket(Call("check_approval",chat:"B")),chat:"B");
        Check(Bad(Call("pointer",Click(),"B")),"no other chat");
        foreach(var bad in new object[]{
            new{snapshot,action="click",x=-1,y=0},new{snapshot,action="click",x=0,y=720},
            new{snapshot,action="click",x=0.25,y=2},new{snapshot,action="click",x="4",y=0},
            new{snapshot,action="click",x=0,y=0,approve=true},new{snapshot,action="hold",x=0,y=0}})
            Check(Bad(Call("pointer",bad)),"reject invalid coordinates or action");
        Check(Bad(Call("key",new{snapshot,action="Alt+F4"})) && Bad(Call("key",new{snapshot,action="Win+R"})),"not an arbitrary key stream");
        Check(Bad(Call("write",new{snapshot,text="password"})) && Bad(Call("write",new{snapshot,text="one\ntwo"})),"no secrets or multiline");
        var proposal=Call("pointer",Click());
        var point=Meta(proposal).GetProperty("preview");
        Check(point.GetProperty("x").GetInt32()==639 && point.GetProperty("y").GetInt32()==310 && pc.Actions==0,"select is not execute");
        string pending=Ticket(proposal);
        Check(Bad(Decide(pending,chat:"B")) && Bad(Call("review",new{ticket=pending,choice="allow",x=10})),"immutable review");
        Check(!Bad(Decide(pending,"deny")) && Bad(Call("pointer",Click())) && pc.Actions==0,"decline consumes snapshot");
        foreach(string action in Commands.PointerActions)
        {
            snapshot=Image();
            var ticket=Ticket(Call("pointer",new{snapshot,action,x=1279,y=719}));
            Check(!Bad(Decide(ticket)) && pc.LastInput==new Gesture(action,new Pixel(1279,719)),"mouse "+action);
            Check(Bad(Decide(ticket)) && Bad(Call("pointer",Click())),"single use");
        }
        snapshot=Image();
        Check(Bad(Call("drag",new{snapshot,x=1,y=2,toX=1,toY=2})),"drag endpoints");
        Check(!Bad(Decide(Ticket(Call("drag",new{snapshot,x=10,y=20,toX=50,toY=60})))) &&
            pc.LastInput==new Gesture("drag",new Pixel(10,20),new Pixel(50,60)),"drag approved");
        foreach(string action in Commands.Keys)
        {
            snapshot=Image();
            Check(!Bad(Decide(Ticket(Call("key",new{snapshot,action})))) && pc.LastInput==new Gesture(action),"key "+action);
        }
        snapshot=Image();
        Check(!Bad(Decide(Ticket(Call("write",new{snapshot,text="Hello studio"})))) &&
            pc.LastInput==new Gesture("write",Text:"Hello studio"),"exact text");
        int count=pc.Actions;
        snapshot=Image();pending=Ticket(Call("pointer",Click()));pc.Screen=pc.Screen with{Pixels="changed"};
        Check(Bad(Decide(pending)),"same title changed image");
        snapshot=Image();pending=Ticket(Call("pointer",Click()));pc.Screen=pc.Screen with{Area=pc.Screen.Area with{Left=100}};
        Check(Bad(Decide(pending)),"geometry changed");
        snapshot=Image();pending=Ticket(Call("key",new{snapshot,action="Enter"}));pc.Screen=pc.Screen with{FocusId=null};
        Check(Bad(Decide(pending)),"focus changed");
        snapshot=Image();
        Check(Bad(Call("key",new{snapshot,action="Enter"})),"unavailable keyboard");
        pending=Ticket(Call("pointer",Click()));t+=60_000;
        Check(Bad(Decide(pending)),"snapshot expired before approval");
        snapshot=Image();var old=Click();snapshot=Image();
        Check(Bad(Call("pointer",old)),"new snapshot replaces previous");
        pending=Ticket(Call("pointer",Click()));pc.Unlocked=false;
        Check(Bad(Decide(pending)) && pc.Actions==count,"locked before decision");
        var surface=new Surface(new(-1920,-100,1920,1080,144,13),1280,720,"pixels","field");
        Check(surface.Map(new(0,0))==new Pixel(-1920,-100) &&
            surface.Map(new(1279,719))==new Pixel(-1,979),"mapping on secondary display");
        Check(WindowInput.Normalise(-1921,-1920,3840)==-1 && WindowInput.Normalise(1920,-1920,3840)==-1,"no desktop clamping");
        Check(Enumerable.Range(-1920,3840).All(x=>WindowInput.Normalise(x,-1920,3840)*3840/65536==x+1920),"virtual desktop pixel round trip");
    }
}
