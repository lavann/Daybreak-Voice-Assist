using System.Windows;

namespace Daybreak.Voice;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--mcp"])
        {
            try { McpServer.Run().GetAwaiter().GetResult(); return 0; }
            catch (Exception e) when(e is not OutOfMemoryException) { return 1; }
        }
        if (args.Length!=0) return 2;
        using var mutex=new Mutex(true,@"Local\"+Bridge.Name,out bool first);
        if (!first)
        {
            MessageBox.Show("Voice Assist is already running. Open it from the taskbar.","Daybreak Voice Assist");
            return 0;
        }
        try
        {
            var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
            return app.Run(new MainWindow());
        }
        finally { mutex.ReleaseMutex(); }
    }
}
