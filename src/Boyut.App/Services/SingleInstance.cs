using System.IO.Hashing;
using System.IO.Pipes;
using System.Text;
using Boyut.Platform.Windows;

namespace Boyut.App.Services;

/// <summary>
/// Single-instance guard for the UI process: when a second instance is started (from a toast notification,
/// Explorer context menu or Start Menu), its arguments are forwarded over a per-user named pipe to the
/// existing window so it comes to the foreground instead of opening duplicate windows.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>Passed by a Boyut that restarts itself and is about to exit: wait for it instead of forwarding to it.</summary>
    public const string RestartedArgument = "--restarted";

    private readonly Mutex? mutex;
    private readonly CancellationTokenSource cts = new();
    private readonly string pipeName;

    private SingleInstance(Mutex? mutex, string pipeName)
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
    /// instance was already running and received the forwarded arguments. When that instance cannot be reached
    /// (it runs as administrator, or hangs), this process opens its own window rather than vanish without a word.
    /// </summary>
    public static SingleInstance? TryAcquireOrForward(string[] args)
    {
        string key = InstanceKey();
        Mutex? mutex = null;
        bool owned = false;
        try
        {
            mutex = new Mutex(initiallyOwned: true, name: @"Local\" + key, out owned);
            if (!owned) owned = mutex.WaitOne(args.Contains(RestartedArgument) ? TimeSpan.FromSeconds(15) : TimeSpan.Zero);
        }
        catch (AbandonedMutexException) { owned = true; } // the previous instance crashed or was killed
        catch (UnauthorizedAccessException) { }           // it belongs to an instance running as administrator

        if (owned)
        {
            var instance = new SingleInstance(mutex, key);
            instance.StartListening();
            return instance;
        }

        mutex?.Dispose();
        return Forward(key, args) ? null : new SingleInstance(null, key);
    }

    private static bool Forward(string pipeName, string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.None);
            client.Connect(timeout: 1500);
            WindowsShell.AllowForegroundHandoff();
            using var writer = new BinaryWriter(client, Encoding.UTF8, leaveOpen: false);
            writer.Write(args.Length);
            foreach (string arg in args) writer.Write(arg ?? "");
            writer.Flush();
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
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
            catch (Exception ex) when (ex is IOException or EndOfStreamException or UnauthorizedAccessException)
            {
                Thread.Sleep(250); // the pipe name may be taken for good: do not spin
            }
        }
    }

    public void Dispose()
    {
        cts.Cancel(); // not disposed: the listener thread may still ask for its token
        if (mutex is null) return;
        try { mutex.ReleaseMutex(); } catch (ApplicationException) { }
        mutex.Dispose();
    }
}
