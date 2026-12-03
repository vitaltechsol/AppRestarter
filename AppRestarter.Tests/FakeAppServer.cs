using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;

namespace AppRestarter.Tests;

/// <summary>
/// Loopback stand-in for a remote AppRestarter PC. Records every payload it receives and
/// optionally writes a reply (used for the STATUSBATCH protocol).
/// </summary>
public sealed class FakeAppServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Func<byte[], byte[]?>? _reply;
    private readonly List<byte[]> _requests = new();
    private readonly object _lock = new();

    public int Port { get; }

    public FakeAppServer(Func<byte[], byte[]?>? reply = null)
    {
        _reply = reply;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoop);
    }

    public IReadOnlyList<byte[]> Requests { get { lock (_lock) return _requests.ToList(); } }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch { return; }

            _ = Task.Run(async () =>
            {
                using (client)
                {
                    try
                    {
                        var stream = client.GetStream();
                        using var ms = new MemoryStream();
                        await stream.CopyToAsync(ms, _cts.Token); // until the client closes / half-closes
                        var data = ms.ToArray();
                        lock (_lock) _requests.Add(data);

                        var reply = _reply?.Invoke(data);
                        if (reply != null)
                        {
                            await stream.WriteAsync(reply, _cts.Token);
                            await stream.FlushAsync(_cts.Token);
                        }
                    }
                    catch { }
                }
            });
        }
    }

    public bool WaitForRequests(int count, int timeoutMs = 5000)
        => TestProcessHost.WaitUntil(() => Requests.Count >= count, timeoutMs);

    public static T Deserialize<T>(byte[] data)
    {
        var serializer = new DataContractSerializer(typeof(T));
        using var ms = new MemoryStream(data);
        return (T)serializer.ReadObject(ms)!;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
    }
}
