using System.Net.Sockets;
using System.Text.Json;

namespace PcControl;

// Talks to Aya (the notch app) over local TCP, one JSON object per line.
// Host -> Aya: run start, step, approval request, done, remembered, forgotten, guiding, guided.
// Aya -> host: stop, approve, deny.
public class NotchLink
{
    private const int NotchPort = 10170;
    private const int RetryDelayMilliseconds = 5000;
    private const int ConnectTimeoutMilliseconds = 100;

    private readonly object writeLock = new();
    private TcpClient? client;
    private StreamWriter? writer;
    private DateTime lastConnectAttempt = DateTime.MinValue;
    private CancellationTokenSource stopSource = new();
    private volatile string? approvalAnswer;
    private readonly ManualResetEventSlim approvalArrived = new(false);

    public bool IsConnected => client?.Connected == true;

    // Cancelled the moment Aya sends stop, so waits and the script engine end at once.
    public CancellationToken StopToken => stopSource.Token;

    // An old stop must not cancel what the user asks for next.
    public void ForgetOldStop()
    {
        if (stopSource.IsCancellationRequested) stopSource = new CancellationTokenSource();
    }

    public void StartRun()
    {
        ForgetOldStop();
        Send(new { type = "start" });
    }

    public void FinishRun(bool succeeded, string text)
    {
        Send(new { type = "done", ok = succeeded, text });
    }

    public void Step(string text)
    {
        ThrowIfStopped();
        Send(new { type = "step", text });
    }

    // A small message that needs no run, such as a remembered fact.
    public void Note(string type, string text) => Send(new { type, text });

    // Aya draws the box, so it stays after this program ends. False when she is not running.
    public bool Guide(int[] box, string tip, int seconds)
    {
        Send(new { type = "guiding", box, text = tip, seconds });
        return IsConnected;
    }

    public bool Confirm(string message, int timeoutSeconds)
    {
        if (!IsConnected && !TryConnect()) return false;
        approvalAnswer = null;
        approvalArrived.Reset();
        Send(new { type = "approval", text = message });
        try
        {
            approvalArrived.Wait(TimeSpan.FromSeconds(timeoutSeconds), StopToken);
        }
        catch (OperationCanceledException)
        {
        }
        ThrowIfStopped();
        return approvalAnswer == "approve";
    }

    public void Wait(int milliseconds)
    {
        StopToken.WaitHandle.WaitOne(milliseconds);
        ThrowIfStopped();
    }

    private void ThrowIfStopped()
    {
        if (StopToken.IsCancellationRequested) throw new OperationCanceledException("Stopped from Aya.");
    }

    private void Send(object message)
    {
        if (!IsConnected && !TryConnect()) return;
        try
        {
            lock (writeLock) writer!.WriteLine(JsonSerializer.Serialize(message));
        }
        catch (IOException)
        {
            client?.Close();
        }
    }

    private bool TryConnect()
    {
        if ((DateTime.UtcNow - lastConnectAttempt).TotalMilliseconds < RetryDelayMilliseconds) return false;
        lastConnectAttempt = DateTime.UtcNow;
        try
        {
            client = new TcpClient { NoDelay = true };
            var connecting = client.ConnectAsync("127.0.0.1", NotchPort);
            if (!connecting.Wait(ConnectTimeoutMilliseconds) || !client.Connected)
            {
                client.Dispose();
                return false;
            }
            writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
            new Thread(ReadMessages) { IsBackground = true }.Start(new StreamReader(client.GetStream()));
            return true;
        }
        catch (Exception error) when (error is SocketException or AggregateException)
        {
            return false;
        }
    }

    private void ReadMessages(object? readerObject)
    {
        var reader = (StreamReader)readerObject!;
        try
        {
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line == "stop")
                {
                    stopSource.Cancel();
                }
                else if (line == "approve" || line == "deny")
                {
                    approvalAnswer = line;
                    approvalArrived.Set();
                }
            }
        }
        catch (IOException)
        {
        }
    }
}
