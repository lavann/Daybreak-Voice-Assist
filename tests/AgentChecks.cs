using System.IO;
using System.Text.Json;
using Daybreak.Voice;

internal static class AgentChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory("VoiceFixture-");
        string index=Path.Combine(dir.FullName,"session_index.jsonl");
        string settings=Path.Combine(dir.FullName,"state.json");
        var sessions=dir.CreateSubdirectory("sessions");
        var id=Guid.NewGuid();
        string file=Path.Combine(sessions.FullName,"rollout-sample-"+id+".jsonl");
        string Line(object item)=>JsonSerializer.Serialize(item)+"\n";
        string Meta(Guid guid,string source="local")=>Line(new{type="session_meta",payload=new{id=guid,thread_source=source}});
        string Message(string text)=>Line(new{type="event_msg",timestamp="2026-12-29T12:34:00Z",
            payload=new {type="item_completed",item=new {type="AgentMessage",phase="final_answer",
                content=new[]{new {type="Text",text}}}}});
        try
        {
            File.WriteAllText(index,Line(new{id,thread_name="Hart 21 | Example studio"}));
            File.WriteAllText(file,Meta(id)+Message("Finished the studio sample.")+
                Line(new{type="event_msg",payload=new{type="item_completed",item=new{type="Reasoning",content=new[]{new{type="Text",text="Hidden data"}}}}})+
                Line(new {type="event_msg",payload=new {type="task_complete"}}));
            var reader=new AgentReader(dir.FullName,settings);
            var thread=reader.Choices().Single();
            long time=0;
            Guid activated=Guid.Empty;
            var agents=new Agents(reader,()=>time,key=>{activated=key;return true;});
            Reply Say(string text)=>agents.Try(Language.Parse(text)!,true,Guid.Empty)!;
            check(!Say("read Hart 21").Ok && !Say("list agents").Ok,"private until shared");
            check(Agents.Suggest(thread.Title)=="Hart 21" && agents.Add("Hart 21",thread,false),"explicit alias");
            check(!agents.Add("Hart 2",thread,true) && !Say("read Hart 2").Ok,"no ambiguous matches");
            check(!Say("read Hart 21").Message.Contains("studio") && Say("status of Hart 21").Message.Contains("completed"),"status by default");
            agents.Clear();
            check(agents.Add("Hart 21",thread,true) && Say("read Hart 21").Message.Contains("Finished the studio") &&
                !Say("read Hart 21").Message.Contains("Hidden data"),"explicit visible text only");
            check(Say("ask Hart 21 when will it be ready?").Ok && activated==Guid.Empty && agents.Draft?.Message=="when will it be ready?","prepare only");
            check(agents.Review(out var msg) && activated==id && msg=="when will it be ready?" && !agents.Review(out _),"single use handoff");
            Say("ask Hart 21 another question");time+=120001;agents.Tick();
            check(!agents.Review(out _),"draft expiry");
            File.AppendAllText(file,Message("Use this password for the example."));
            check(Say("read Hart 21").Message.Contains("withheld"),"sensitive preview withheld");
            File.WriteAllText(file,Meta(Guid.NewGuid())+Message("Incorrect thread"));
            check(!Say("open Hart 21").Ok && !Say("read Hart 21").Ok,"thread identity rechecked");
            File.WriteAllText(file,Meta(id,"guardian_review")+Message("Automatic review"));
            check(!Say("read Hart 21").Ok,"guardian excluded");
            File.WriteAllText(settings,"{\"PulsePrivate\":true}");
            check(!Say("list agents").Ok && !agents.Names.Any() && reader.Choices().Length==0,"private display clears shares");
            File.WriteAllText(settings,"{");
            check(reader.Private(),"fail closed on damaged settings");
        }
        finally
        {
            File.Delete(file);File.Delete(index);File.Delete(settings);sessions.Delete();dir.Delete();
        }
    }
}
