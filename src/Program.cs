using System.Text;

namespace Daybreak.Voice;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if(args.Length==0 || args[0]!="--mcp")return 2;
        var allowed=new List<string>();
        for(int i=1;i<args.Length;i+=2)
        {
            if(args[i]!="--allow-app" || i+1>=args.Length || !Commands.Plain(args[i+1],100) ||
                args[i+1].IndexOfAny(['/', '\\',':'])>=0 || allowed.Count>=32)return 2;
            allowed.Add(args[i+1]);
        }
        try
        {
            var server=new McpServer(new Commands(new WindowsDesktop(),()=>Environment.TickCount64,allowed),()=>Environment.TickCount64);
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
