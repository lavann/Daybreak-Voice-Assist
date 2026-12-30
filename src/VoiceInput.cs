using System.Globalization;
using System.Speech.Recognition;

namespace Daybreak.Voice;

internal static class VoiceInput
{
    internal static RecognizerInfo? English() => SpeechRecognitionEngine.InstalledRecognizers()
        .Where(r=>r.Culture.TwoLetterISOLanguageName=="en")
        .OrderByDescending(r=>r.Culture.Name==CultureInfo.CurrentUICulture.Name).FirstOrDefault();

    internal static SpeechRecognitionEngine Create(IEnumerable<string> apps,bool wake)
    {
        var info=English()??throw new InvalidOperationException("English speech recognition unavailable.");
        var engine=new SpeechRecognitionEngine(info);
        try
        {
            var names=new List<string> { "browser", "the browser", "my browser", "default browser", "the default browser", "Minecraft", "Minecraft Launcher" };
            names.AddRange(apps.Where(s=>s.Length<=70 && s.All(c=>char.IsLetterOrDigit(c)||" -".Contains(c))));
            var commands=new List<string> { "scroll up", "scroll down", "go back", "go forward", "stop listening",
                "pause control", "status", "search for Minecraft", "search for Minecraft recipes" };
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
            var search=Phrase();
            search.Append("search for");
            search.AppendDictation();
            try { engine.LoadGrammar(new Grammar(search){Name="Web search"}); }
            catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException)
            { /* Some Windows speech packs only support the fixed commands. */ }
            engine.EndSilenceTimeout=TimeSpan.FromMilliseconds(600);
            engine.InitialSilenceTimeout=TimeSpan.FromSeconds(8);
            return engine;
        }
        catch {engine.Dispose();throw;}
    }
}
