using System.Globalization;
using System.Speech.Recognition;

namespace Daybreak.Voice;

internal static class VoiceInput
{
    internal static RecognizerInfo? English() => SpeechRecognitionEngine.InstalledRecognizers()
        .Where(r=>r.Culture.TwoLetterISOLanguageName=="en")
        .OrderByDescending(r=>r.Culture.Name==CultureInfo.CurrentUICulture.Name).FirstOrDefault();

    internal static SpeechRecognitionEngine Create(IEnumerable<string> apps,bool wake,bool hasContext=false,bool window=false,IEnumerable<string>? agents=null)
    {
        var info=English()??throw new InvalidOperationException("English speech recognition unavailable.");
        var engine=new SpeechRecognitionEngine(info);
        try
        {
            var names=new List<string> { "browser", "the browser", "my browser", "default browser", "the default browser", "Minecraft", "Minecraft Launcher" };
            names.AddRange(apps.Where(s=>s.Length<=70 && s.All(c=>char.IsLetterOrDigit(c)||" -".Contains(c))));
            var commands=new List<string> { "scroll up", "scroll down", "go back", "go forward", "stop listening",
                "pause control", "status", "search for Minecraft", "search for Minecraft recipes", "what can I say", "help" };
            foreach (string name in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                commands.Add("open "+name);
                commands.Add("launch "+name);
            }

            GrammarBuilder Phrase()
            {
                var builder=new GrammarBuilder { Culture=info.Culture };
                if (wake) builder.Append("Daybreak");
                return builder;
            }

            var fixedPhrases=Phrase();
            fixedPhrases.Append(new Choices(commands.ToArray()));
            engine.LoadGrammar(new Grammar(fixedPhrases){Name="Daybreak commands",Priority=10});
            if(window)
            {
                var local=Phrase();
                local.Append(new Choices("show controls","refresh controls","confirm action","cancel action"));
                engine.LoadGrammar(new Grammar(local){Name="Window controls"});
                var layout=Phrase();
                var words=new List<string>{"list windows","minimise window","maximise window","restore window",
                    "snap left","snap right","next monitor","focus window"};
                foreach (var number in new[]{"one","two","three","four","five","six","seven","eight"})
                    words.Add("switch to window "+number);
                layout.Append(new Choices(words.ToArray()));
                engine.LoadGrammar(new Grammar(layout){Name="Window layout"});
            }
            if (wake || hasContext)
            {
                var follow=Phrase();
                follow.Append(new Choices("repeat that","do that again","forget that","clear context","open it","search for that"));
                engine.LoadGrammar(new Grammar(follow){Name="Follow up"});
            }
            var prefixes=new List<string>{"search for"};
            if (agents!=null && agents.Any())
            {
                var chat=Phrase();
                var words=new List<string>{"list agents","list harts"};
                foreach(var alias in agents)
                    words.AddRange(["read "+alias,"status of "+alias,"open agent "+alias]);
                chat.Append(new Choices(words.ToArray()));
                engine.LoadGrammar(new Grammar(chat){Name="Agents"});
                prefixes.Add("ask");
            }
            if(wake || hasContext)prefixes.Add("add");
            if(window) prefixes.AddRange(["click","type"]);
            foreach (string prefix in prefixes)
            {
                var search=Phrase();
                search.Append(prefix);
                search.AppendDictation();
                try { engine.LoadGrammar(new Grammar(search){Name=prefix}); }
                catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException)
                { /* Some Windows speech packs only support the fixed commands. */ }
            }
            engine.EndSilenceTimeout=TimeSpan.FromMilliseconds(600);
            engine.InitialSilenceTimeout=TimeSpan.FromSeconds(8);
            return engine;
        }
        catch {engine.Dispose();throw;}
    }
}
