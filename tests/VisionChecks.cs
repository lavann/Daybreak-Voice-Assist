using System.Text.Json;
using Daybreak.Voice;

internal static partial class Program
{
    private static void CheckVision()
    {
        long now=500;
        var pc=new Fake();
        Commands Actions()=>new(pc,()=>now);
        McpServer New(bool control,bool vision)=>McpServer.ChatGpt(Actions,()=>now,control,"Studio",vision);
        var server=New(false,true);
        int id=12;
        JsonElement Send(object obj)=>JsonSerializer.Deserialize<JsonElement>(server.Receive(JsonSerializer.Serialize(obj))!);
        JsonElement Rpc(string method,object args)=>Send(new{jsonrpc="2.0",id=++id,method,@params=args});
        JsonElement Tool(string name,object? args=null,string session="study")=>
            Rpc("tools/call",new{name="daybreak_"+name,arguments=args??new{},_meta=new Dictionary<string,string>{{"openai/session",session}}});
        JsonElement Result(JsonElement rpc)=>rpc.GetProperty("result");
        bool Failed(JsonElement r)=>r.TryGetProperty("error",out _) || Result(r).GetProperty("isError").GetBoolean();
        JsonElement Parts(JsonElement r)=>Result(r).GetProperty("content");
        string Ticket(JsonElement r)=>Result(r).GetProperty("_meta").GetProperty("daybreakReview").GetProperty("ticket").GetString()!;
        JsonElement Review(string ticket,string choice="allow",string session="study")=>Tool("review",new{ticket,choice},session);
        bool HasImage(JsonElement r)=>Parts(r).EnumerateArray().Any(item=>item.GetProperty("type").GetString()=="image" &&
            item.GetProperty("mimeType").GetString()=="image/jpeg" && item.GetProperty("data").GetBytesFromBase64().Length==4);
        void Init(int expected){
            Rpc("initialize",new{protocolVersion="2025-11-25",capabilities=new{elicitation=new{form=new{}}}});
            Check(Result(Rpc("tools/list",new{})).GetProperty("tools").GetArrayLength()==expected,"visual opt-in catalogue");
        }
        Init(4);
        Check(Failed(Tool("active_window")) && Failed(Tool("screenshot",new{window="0011223344556677"})),"probe is always blind");
        server=New(true,false);
        Init(13);
        Review(Ticket(Tool("check_approval")));
        Check(Failed(Tool("active_window")) && Failed(Tool("screenshot",new{window="0011223344556677"})),"control alone cannot inspect");
        server=New(true,true);
        Init(15);
        Check(Failed(Tool("active_window")),"needs first check");
        Review(Ticket(Tool("check_approval")));
        string Share(){
            var ask=Tool("active_window");
            Check(!ask.GetRawText().Contains(pc.BrowserWindow.Caption),"title withheld before review");
            var active=Review(Ticket(ask));
            var data=JsonSerializer.Deserialize<JsonElement>(Parts(active)[0].GetProperty("text").GetString()!);
            Check(data.GetProperty("untrustedTitle").GetString()==pc.BrowserWindow.Caption,"active title");
            return data.GetProperty("window").GetString()!;
        }
        var window=Share();
        Check(pc.Captures==0 && Failed(Tool("screenshot",new{window,approve=true})),"no image or implicit approval");
        Review(Ticket(Tool("check_approval",session:"other")),session:"other");
        Check(Failed(Tool("screenshot",new{window},"other")),"isolated window IDs");
        string Ask(){
            var pending=Tool("screenshot",new{window});
            Check(!HasImage(pending) && pending.GetRawText().Contains("Example window"),"review only");
            return Ticket(pending);
        }
        var ticket=Ask();
        Review(ticket,"deny");
        Check(Failed(Review(ticket)) && pc.Captures==0,"denied image cannot be reused");
        ticket=Ask();
        pc.ForegroundAvailable=false;
        Check(Failed(Review(ticket)) && pc.Captures==0,"focus changed");
        pc.ForegroundAvailable=true;
        ticket=Ask();
        pc.ChangeDuringCapture=true;
        var changed=Review(ticket);
        Check(Failed(changed) && !HasImage(changed) && !HasImage(Tool("result")),"changed during capture");
        pc.ChangeDuringCapture=false;
        pc.ForegroundAvailable=true;
        ticket=Ask();
        Check(HasImage(Review(ticket)) && !HasImage(Tool("result",session:"other")),"card preview isolated");
        Check(HasImage(Tool("result")) && !HasImage(Tool("result")) && pc.Captures==2,"one image retrieval and no extra capture");
        Review(Ask());
        now+=60_000;
        Check(!HasImage(Tool("result")) && Failed(Tool("result")),"unread image expires");
        ticket=Ask();
        now+=90_000;
        Check(Failed(Review(ticket)) && pc.Captures==3,"approval timed out");
        window=Share();
        ticket=Ask();
        pc.Unlocked=false;
        Check(Failed(Review(ticket)) && pc.Captures==3,"no capture while locked");
        pc.Unlocked=true;
        server=new McpServer(Actions(),()=>now,true);
        Init(13);
        JsonElement Accept(JsonElement r)=>Send(new{jsonrpc="2.0",id=r.GetProperty("id").GetString(),result=new{action="accept",content=new{approve=true}}});
        string active=Parts(Accept(Tool("active_window")))[0].GetProperty("text").GetString()!;
        window=JsonSerializer.Deserialize<JsonElement>(active).GetProperty("window").GetString()!;
        Check(HasImage(Accept(Tool("screenshot",new{window}))) && pc.Captures==4,"approved local image");
    }
}
