using System.IO.Hashing;
using System.IO.Pipes;
using System.Text;

namespace Boyut.App.Services;

/// <summary>
/// Single-instance guard for the UI process: when a second instance is started (from a toast notification,
/// Explorer context menu or Start Menu), its arguments are forwarded over a per-user named pipe to the
/// existing window so it comes to the foreground instead of opening duplicate windows.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private readonly CancellationTokenSource cts = new();
    private readonly string pipeName;

    private SingleInstance(Mutex mutex, string pipeName)
    {
        this.mutex = mutex;
        this.pipeName = pipeName;
    }

    public event Action<string[]>? ArgumentsReceived;

    private static string InstanceKey()
    {
        string user = Environment.UserName + "@" + Environment.UserDomainName;
        uint hash = XxHash32.HashToUInt32(Encoding.UTF8.GetBytes(user.ToUpperInvariant()));
        return $"Boyut.SingleInstance.{hash:x8}";
    }

    /// <summary>
    /// Returns a live listener if this process is the primary UI instance; returns null if an existing
    /// instance was already running and received the forwarded arguments.
    /// </summary>
    public static SingleInstance? TryAcquireOrForward(string[] args)
    {
        string key = InstanceKey();
        var mutex = new Mutex(initiallyOwned: true, name: @"Local\" + key, out bool createdNew);
        if (createdNew)
        {
            var instance = new SingleInstance(mutex, key);
            instance.StartListening();
            return instance;
        }

        mutex.Dispose();
        Forward(key, args);
        return null;
    }

    private static void Forward(string pipeName, string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(timeout: 1500);
            using var writer = new BinaryWriter(client, Encoding.UTF8, leaveOpen: false);
            writer.Write(args.Length);
            foreach (string arg in args) writer.Write(arg ?? "");
            writer.Flush();
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { }
    }

    private void StartListening()
    {
        var thread = new Thread(ListenLoop) { IsBackground = true, Name = "Boyut single-instance" };
        thread.Start();
    }

    private void ListenLoop()
    {
        while (!cts.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                server.WaitForConnectionAsync(cts.Token).GetAwaiter().GetResult();
                using var reader = new BinaryReader(server, Encoding.UTF8, leaveOpen: false);
                int count = Math.Clamp(reader.ReadInt32(), 0, 64);
                var received = new string[count];
                for (int i = 0; i < count; i++) received[i] = reader.ReadString();
                ArgumentsReceived?.Invoke(received);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) when (ex is IOException or EndOfStreamException or UnauthorizedAccessException) { }
        }
    }

    public void Dispose()
    {
        cts.Cancel();
        cts.Dispose();
        try { mutex.ReleaseMutex(); } catch (ApplicationException) { }
        mutex.Dispose();
    }
}
