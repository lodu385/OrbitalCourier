using System;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OrbitalCourier
{
    public interface IVestOutput : IDisposable
    {
        bool Connected { get; }
        bool Pulse(VestPulse pulse = VestPulse.Impact);
        void Stop();
    }

    public sealed class BhapticsClient : IVestOutput
    {
        private readonly object gate = new();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly CancellationTokenSource lifetime = new();
        private readonly Uri endpoint;
        private bool online, front, back, pending, stop, disposed;
        private VestPulse pendingPulse;
        private double requestedAt;
        private long sent;
        private string error;
        public Task Completion { get; }
        public bool Connected { get { lock (gate) return Ready; } }
        public long Sent { get { lock (gate) return sent; } }
        public string LastError { get { lock (gate) return error; } }
        private bool Ready => !disposed && online && (front || back);

        public BhapticsClient(string address = BhapticsProtocol.Endpoint)
        {
            endpoint = new Uri(address);
            if (endpoint.Scheme != "ws" || !endpoint.IsLoopback)
                throw new ArgumentException("Vest connection must use a local WebSocket");
            Completion = Task.Run(Run);
        }

        public bool Pulse(VestPulse pulse = VestPulse.Impact)
        {
            lock (gate)
            {
                if (!Ready) return false; // Не сохраняем эффекты для отправки после подключения
                if (pulse == VestPulse.HullWarning && !front) return false;
                if (pulse != VestPulse.Impact && pulse != VestPulse.HullWarning && !back) return false;
                pendingPulse = pulse;
                pending = true; requestedAt = clock.Elapsed.TotalSeconds;
                return true;
            }
        }

        public void Stop()
        {
            lock (gate) { pending = false; stop = online; }
        }

        private async Task Run()
        {
            try
            {
                while (!lifetime.IsCancellationRequested)
                {
                    using var socket = new ClientWebSocket();
                    socket.Options.Proxy = null;
                    using var connection = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    try
                    {
                        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(connection.Token))
                        {
                            timeout.CancelAfter(1500);
                            await socket.ConnectAsync(endpoint, timeout.Token).ConfigureAwait(false);
                        }
                        lock (gate) { online = true; front = back = pending = false; stop = true; error = null; }
                        var receive = Receive(socket, connection.Token);
                        var send = Send(socket, connection.Token);
                        await Task.WhenAny(receive, send).ConfigureAwait(false);
                        connection.Cancel();
                        try { await Task.WhenAll(receive, send).ConfigureAwait(false); }
                        catch (OperationCanceledException) { }
                    }
                    catch (Exception e)
                    {
                        lock (gate) error = e.GetType().Name + ": " + e.Message;
                    }
                    finally
                    {
                        lock (gate) { online = front = back = pending = stop = false; }
                        // Импульс завершится максимум через 180 мс, даже если связь оборвётся
                        // до того, как bHaptics Player получит команду остановки
                        if (socket.State == WebSocketState.Open)
                        {
                            using var timeout = new CancellationTokenSource(150);
                            try { await SendText(socket, BhapticsProtocol.Stop(), timeout.Token).ConfigureAwait(false); }
                            catch (Exception) { }
                        }
                        socket.Abort();
                    }
                    if (!lifetime.IsCancellationRequested)
                        await Task.Delay(2000, lifetime.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            finally { lifetime.Dispose(); }
        }

        private async Task Receive(ClientWebSocket socket, CancellationToken token)
        {
            var buffer = new byte[8192];
            while (!token.IsCancellationRequested)
            {
                using var message = new MemoryStream();
                // Player может присылать состояние только при изменениях
                WebSocketReceiveResult result;
                do
                {
                    result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    if (result.MessageType != WebSocketMessageType.Text || message.Length + result.Count > 65536)
                        throw new InvalidDataException("Unexpected bHaptics Player message");
                    message.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);
                var devices = BhapticsProtocol.Devices(Encoding.UTF8.GetString(message.ToArray()));
                lock (gate)
                {
                    front = devices.front; back = devices.back;
                    if (!front && !back) pending = false;
                }
            }
        }

        private async Task Send(ClientWebSocket socket, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                string message = null;
                bool pulse = false;
                lock (gate)
                {
                    if (stop) { message = BhapticsProtocol.Stop(); stop = false; }
                    else if (pending)
                    {
                        if (Ready && clock.Elapsed.TotalSeconds - requestedAt < .15)
                        {
                            message = BhapticsProtocol.Pulse(front, back, pendingPulse);
                            pulse = true;
                        }
                        pending = false;
                    }
                }
                if (message != null)
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(250);
                    await SendText(socket, message, timeout.Token).ConfigureAwait(false);
                    if (pulse) lock (gate) sent++;
                }
                await Task.Delay(15, token).ConfigureAwait(false);
            }
        }

        private static Task SendText(ClientWebSocket socket, string text, CancellationToken token) =>
            socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, token);

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true; pending = false;
                lifetime.Cancel();
            }
        }
    }
}
