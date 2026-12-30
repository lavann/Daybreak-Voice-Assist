using System.Text;

namespace Daybreak.Voice;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if(args.Length==0 || args[0] is not ("--mcp" or "--chatgpt" or "--chatgpt-probe"))return 2;
        var allowed=new List<string>();
        string label="Windows PC";
        bool vision=args.Length>1 && args[1]=="--vision";
        if(vision && args[0]=="--chatgpt-probe")return 2;
        bool inputEnabled=vision && args.Length>2 && args[2]=="--input";
        for(int i=inputEnabled?3:vision?2:1;i<args.Length;i+=2)
        {
            if(args[0]!="--mcp" && args[i]=="--label" && i+1<args.Length &&
                args[i+1].Length is >0 and <=36 && args[i+1].All(c=>char.IsAsciiLetterOrDigit(c)||c==' '||c=='-'))
            {label=args[i+1];continue;}
            if(args[0]!="--mcp" || args[i]!="--allow-app" || i+1>=args.Length || !Commands.Plain(args[i+1],100) ||
                args[i+1].IndexOfAny(['/', '\\',':'])>=0 || allowed.Count>=32)return 2;
            allowed.Add(args[i+1]);
        }
        try
        {
            static long Clock()=>Environment.TickCount64;
            Commands Factory()=>new(new WindowsDesktop(),Clock,allowed);
            if(args[0]!="--mcp")
            {
                // Do not pass the tunnel credential to a launched desktop app.
                foreach(string variable in new[]{"CONTROL_PLANE_API_KEY","OPENAI_API_KEY","OPENAI_ADMIN_KEY"})
                    Environment.SetEnvironmentVariable(variable,null);
            }
            var server=args[0]=="--mcp" ? new McpServer(Factory(),Clock,vision,inputEnabled) :
                McpServer.ChatGpt(Factory,Clock,args[0]=="--chatgpt",label,vision,inputEnabled);
            using var input=new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false,true));
            using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true,NewLine="\n"};
            var line=new StringBuilder();
            var buffer=new char[4096];
            while(true)
            {
                var read=input.ReadAsync(buffer,0,buffer.Length);
                if(server.Remaining is int ms)
                {
                    using var cancel=new CancellationTokenSource();
                    if(await Task.WhenAny(read,Task.Delay(ms,cancel.Token))!=read && server.Expire() is string error)
                        await output.WriteLineAsync(error);
                    cancel.Cancel();
                }
                int size=await read;
                if(size==0)return 0;
                for(int i=0;i<size;i++)
                {
                    if(buffer[i]!='\n')
                    {
                        if(line.Length>=65536)return 2;
                        line.Append(buffer[i]);continue;
                    }
                    if(server.Expire() is string timedOut)await output.WriteLineAsync(timedOut);
                    if(line.Length>0 && server.Receive(line.ToString()) is string reply)
                        await output.WriteLineAsync(reply);
                    line.Clear();
                }
            }
        }
        catch(Exception ex) when(ex is not OutOfMemoryException){return 1;}
    }
}
