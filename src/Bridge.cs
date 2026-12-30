using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace Daybreak.Voice;

// Host-local only. The Codex plugin starts a short stdio adapter; the
// visible application keeps sole ownership of the session and app list.
internal static class Bridge
{
    internal static readonly string Name = $"Daybreak.Voice.v1.{WindowsIdentity.GetCurrent().User?.Value}.{Process.GetCurrentProcess().SessionId}";
    private static readonly PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private static readonly Lazy<byte[]> Digest = new(()=>Hash(Environment.ProcessPath!));
    private static byte[] Hash(string path)
    {
        using var file=File.OpenRead(path);
        return SHA256.HashData(file);
    }

    private static bool SameBuild(PipeStream pipe,bool host)
    {
        int id;
        bool ok=host?GetNamedPipeClientProcessId(pipe.SafePipeHandle,out id)
                    :GetNamedPipeServerProcessId(pipe.SafePipeHandle,out id);
        if(!ok || id<=0) return false;
        using var current=Process.GetCurrentProcess();
        using var peer=Process.GetProcessById(id);
        if(peer.SessionId!=current.SessionId || peer.MainModule?.FileName is not string path ||
            !Path.GetFileName(path).Equals("Daybreak.VoiceAssist.exe",StringComparison.OrdinalIgnoreCase)) return false;
        return path.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase) ||
            CryptographicOperations.FixedTimeEquals(Digest.Value,Hash(path));
    }

    internal static async Task Host(Func<Call,CancellationToken,Task<Reply>> invoke,CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            using var pipe=new NamedPipeServerStream(Name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,Options);
            await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(4000);
            try
            {
                if(!SameBuild(pipe,true)) continue;
                var call=await Receive<Call>(pipe,timeout.Token).ConfigureAwait(false);
                if(call?.Action==null || call.Value==null) continue;
                var reply=await invoke(call,timeout.Token).ConfigureAwait(false);
                await Send(pipe,reply,timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when(ex is not OutOfMemoryException) { /* One expired or malformed request. */ }
        }
    }

    internal static async Task<Reply> Request(Call call)
    {
        using var timeout=new CancellationTokenSource(5000);
        try
        {
            using var pipe=new NamedPipeClientStream(".",Name,PipeDirection.InOut,Options,TokenImpersonationLevel.Identification);
            await pipe.ConnectAsync(1100,timeout.Token).ConfigureAwait(false);
            if(!SameBuild(pipe,false)) return Reply.Fail("Voice Assist and the plugin must be the same build.");
            await Send(pipe,call,timeout.Token).ConfigureAwait(false);
            return await Receive<Reply>(pipe,timeout.Token).ConfigureAwait(false) ?? Reply.Fail("No reply.");
        }
        catch(TimeoutException){return Reply.Fail("Open Daybreak Voice Assist on the Windows PC first.");}
        catch(Exception e) when(e is not OutOfMemoryException)
        {return Reply.Fail("Voice Assist unavailable or timed out. Check the PC before retrying.");}
    }

    private static async Task Send<T>(Stream stream,T value,CancellationToken cancel)
    {
        byte[] data=JsonSerializer.SerializeToUtf8Bytes(value);
        if (data.Length>32768) throw new InvalidDataException();
        await stream.WriteAsync(BitConverter.GetBytes(data.Length),cancel);
        await stream.WriteAsync(data,cancel);
    }
    private static async Task<T?> Receive<T>(Stream stream,CancellationToken cancel)
    {
        byte[] count=new byte[4];
        await stream.ReadExactlyAsync(count,cancel);
        int length=BitConverter.ToInt32(count);
        if(length is <1 or >32768) throw new InvalidDataException();
        byte[] data=new byte[length];
        await stream.ReadExactlyAsync(data,cancel);
        return JsonSerializer.Deserialize<T>(data);
    }

    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe,out int pid);
    [DllImport("kernel32.dll")] private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out int pid);
}
