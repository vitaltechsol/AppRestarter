using System.Net;
using System.Net.Sockets;

namespace AppRestarter
{
    /// <summary>
    /// TCP listener on the app port. Reads one payload per connection (until the client closes or
    /// half-closes) and hands it to a <see cref="RemoteCommandHandler"/>. A bad connection never stops the listener.
    /// </summary>
    public sealed class RemoteCommandServer : IDisposable
    {
        private readonly RemoteCommandHandler _handler;
        private readonly Action<string> _log;
        private readonly Func<int> _receiveTimeoutMs;
        private TcpListener? _listener;
        private volatile bool _running;

        public int Port { get; private set; }

        public RemoteCommandServer(RemoteCommandHandler handler, Action<string>? log = null, Func<int>? receiveTimeoutMs = null)
        {
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            _log = log ?? (_ => { });
            _receiveTimeoutMs = receiveTimeoutMs ?? (() => 8000);
        }

        /// <summary>Starts listening. Pass 0 to pick a free port (see <see cref="Port"/>). Throws if the port is taken.</summary>
        public void Start(int port, IPAddress? address = null)
        {
            Stop();

            var listener = new TcpListener(address ?? IPAddress.Any, port);
            listener.Start();
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _running = true;

            new Thread(() => Loop(listener)) { IsBackground = true, Name = "RemoteCommandServer" }.Start();
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch { }
            _listener = null;
        }

        public void Dispose() => Stop();

        private void Loop(TcpListener listener)
        {
            while (_running)
            {
                try
                {
                    using var client = listener.AcceptTcpClient();
                    ServeClient(client);
                }
                catch (SocketException)
                {
                    if (_running) _log("Socket error while accepting a connection.");
                    if (!_running) return;
                }
                catch (ObjectDisposedException) { return; }
                catch (InvalidOperationException) { return; } // listener stopped
                catch (Exception ex)
                {
                    if (_running) _log("Server error: " + ex.Message);
                }
            }
        }

        private void ServeClient(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = _receiveTimeoutMs();
                using var stream = client.GetStream();

                using var ms = new MemoryStream();
                var buffer = new byte[8192];
                try
                {
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        ms.Write(buffer, 0, read);
                }
                catch (IOException ioEx)
                {
                    _log("IO reading client stream: " + ioEx.Message);
                }

                _handler.Handle(ms.ToArray(), stream);
            }
            catch (Exception ex)
            {
                _log("Unexpected server processing error: " + ex.Message);
            }
        }
    }
}
