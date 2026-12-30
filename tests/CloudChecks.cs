using Daybreak.Voice;
using System.Text.Json;

internal static partial class Program
{
    private static void CheckCloud()
    {
        long time=700;
        var pc=new Fake();
        McpServer Create(bool enabled)=>McpServer.ChatGpt(()=>new Commands(pc,()=>time),()=>time,enabled,"Study");
        var server=Create(false);
        JsonElement Rpc(string method,object data)
        {
            var packet=JsonSerializer.Serialize(new{jsonrpc="2.0",id=1,method,@params=data});
            return JsonSerializer.Deserialize<JsonElement>(server.Receive(packet)!);
        }
        JsonElement Call(string name,object? args=null,string? session="a")=>
            Rpc("tools/call",new{name="daybreak_"+name,arguments=args??new{},_meta=new Dictionary<string,string?>{{"openai/session",session}}});
        bool Failed(JsonElement r)=>r.TryGetProperty("error",out _) ||
            (r.GetProperty("result").TryGetProperty("isError",out var fail) && fail.GetBoolean());
        string Content(JsonElement r)=>r.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
        JsonElement Data(JsonElement r)=>JsonSerializer.Deserialize<JsonElement>(Content(r));
        string Ask(string name,object? args=null,string session="a",string match=""){
            var result=Call(name,args,session);
            var card=result.GetProperty("result").GetProperty("_meta").GetProperty("daybreakReview");
            var ticket=card.GetProperty("ticket").GetString()!;
            Check(card.GetProperty("host").GetString()=="Study" && card.GetProperty("review").GetString()!.Contains(match),"card text and host");
            Check(ticket.Length==32 && !Content(result).Contains(ticket),"keep ticket in widget metadata");
            return ticket;
        }
        JsonElement Decide(string ticket,string choice="allow",string session="a")=>Call("review",new{ticket,choice},session);
        void Init()=>Check(Rpc("initialize",new{protocolVersion="2025-11-25"}).GetProperty("result").GetProperty("capabilities").TryGetProperty("resources",out _),"supports cards");
        JsonElement[] List()=>Rpc("tools/list",new{}).GetProperty("result").GetProperty("tools").EnumerateArray().ToArray();

        var modern=new{_meta=new Dictionary<string,string>{{"io.modelcontextprotocol/protocolVersion","2026-07-28"}}};
        Check(Rpc("server/discover",modern).GetProperty("result").GetProperty("supportedVersions")[0].GetString()=="2026-07-28","discovery");
        Check(Rpc("tools/list",modern).GetProperty("result").GetProperty("resultType").GetString()=="complete","stateless catalogue");
        Init();
        var tools=List();
        Check(tools.Length==4 && !tools.Any(t=>t.GetProperty("name").GetString()=="daybreak_windows"),"probe only");
        JsonElement Ui(string tool)=>tools.Single(t=>t.GetProperty("name").GetString()==tool).GetProperty("_meta").GetProperty("ui");
        var visibility=Ui("daybreak_review").GetProperty("visibility");
        Check(visibility.GetArrayLength()==1 && visibility[0].GetString()=="app","widget-only decisions");
        string uri=Ui("daybreak_check_approval").GetProperty("resourceUri").GetString()!;
        var page=Rpc("resources/read",new{uri}).GetProperty("result").GetProperty("contents")[0];
        Check(page.GetProperty("mimeType").GetString()=="text/html;profile=mcp-app" && page.GetProperty("text").GetString()!.Contains("daybreak_review"),"embedded review");
        Check(!Data(Call("status",session:null)).GetProperty("sessionAvailable").GetBoolean() && Failed(Call("check_approval",session:null)),"missing chat identity");
        Check(Failed(Call("check_approval",session:" ")) && Failed(Call("result")),"no default conversation");
        var ticket=Ask("check_approval");
        Init();
        Check(!Failed(Decide(ticket)) && Failed(Call("windows")) && Failed(Call("open_browser")),"probe stays inert");
        server=Create(true);
        Init();
        Check(List().Length==13 && Failed(Call("open_browser")) && Failed(Call("windows")),"control needs a test");
        Check(Failed(Decide(ticket)),"no cross-process decisions");
        ticket=Ask("check_approval");
        Check(Failed(Call("check_approval")) && Content(Call("result")).Contains("Waiting"),"only one pending");
        Check(!Failed(Decide(ticket,"deny")) && Failed(Call("open_browser")),"denial");
        Check(Data(Call("status")).GetProperty("testDeclineSeen").GetBoolean(),"decline diagnostic");
        Check(!Data(Call("status",session:"b")).GetProperty("testDeclineSeen").GetBoolean(),"no inherited tablet check");
        Check(!Failed(Decide(Ask("check_approval"))) && pc.Actions==0,"test has no action");
        Check(Failed(Call("open_browser",new{approve=true})) && Failed(Call("review",new{choice="allow"})),"no implicit approval");
        ticket=Ask("search_web",new{query="chess"},match:"chess");
        Check(Data(Call("status")).GetProperty("waitingForTap").GetBoolean() && !Content(Call("status")).Contains("chess"),"private pending diagnostic");
        string other=Ask("check_approval",session:"b");
        Init();
        Check(Failed(Decide(ticket,session:"b")) && Failed(Decide(other)) && Failed(Decide(ticket,"ok")),"wrong chat or choice");
        Check(Failed(Call("review",new{ticket,choice="allow",query="different"})) && pc.Actions==0,"no editing the request");
        Check(!Failed(Decide(ticket)) && pc.Actions==1 && pc.Address!.Query=="?q=chess","dispatch exact request");
        Check(Failed(Decide(ticket)) && pc.Actions==1 && Content(Call("result",session:"b")).Contains("Waiting"),"no replay or receipt leak");
        Check(!Failed(Decide(other,session:"b")),"pending request survives another chat");
        ticket=Ask("windows");
        Check(pc.Disclosures==0,"pending titles not shared");
        var shared=Decide(ticket);
        var window=Data(shared).GetProperty("untrustedWindowLabels")[0].GetProperty("window").GetString();
        Check(Content(Call("result"))==Content(shared) && !Content(Call("result",session:"b")).Contains(window!),"private receipt");
        Check(Failed(Call("controls",new{window},"b")) && pc.Disclosures==1,"window scope");
        var controls=Decide(Ask("controls",new{window}));
        var control=Data(controls).GetProperty("untrustedControlLabels")[0].GetProperty("control").GetString();
        Check(Failed(Call("click",new{control},"b")),"control scope");
        ticket=Ask("open_browser");
        time+=90_000;
        server.Expire();
        Check(Failed(Decide(ticket)) && Content(Call("result")).Contains("expired") && pc.Actions==1,"expired card");
        ticket=Ask("open_browser");
        pc.Unlocked=false;
        Check(Failed(Decide(ticket)) && pc.Actions==1,"lock while pending");
        pc.Unlocked=true;
        Check(Failed(Decide(ticket)) && Failed(Call("open_browser")),"discard on observed lock");
        time+=180_000;
        server.Expire();
        Check(server.Remaining==null && Failed(Call("result",session:"b")),"idle state eviction");
    }
}
