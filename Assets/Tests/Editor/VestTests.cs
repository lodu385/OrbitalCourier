using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace OrbitalCourier.Tests
{
    public class VestTests
    {
        private sealed class Output : IVestOutput
        {
            public bool Connected { get; set; }
            public int Pulses, Stops, Disposals;
            public readonly System.Collections.Generic.List<VestPulse> Frames = new();
            public bool Pulse(VestPulse pulse = VestPulse.Impact) { Pulses++; Frames.Add(pulse); return true; }
            public void Stop() => Stops++;
            public void Dispose() => Disposals++;
        }

        [Test]
        public void FeedbackRequiresActiveFlightAndConnectedVestAndDoesNotStack()
        {
            var output = new Output();
            using var feedback = new VestFeedback(output);
            Assert.IsFalse(feedback.Impact(0));
            feedback.SetActive(true);
            Assert.IsFalse(feedback.Impact(0));
            output.Connected = true;
            Assert.IsTrue(feedback.Impact(1));
            Assert.IsFalse(feedback.Impact(1.2));
            Assert.IsTrue(feedback.Impact(2));
            feedback.SetActive(false);
            Assert.AreEqual(1, output.Stops);
            Assert.IsFalse(feedback.Impact(3));
            Assert.AreEqual(2, output.Pulses);
        }

        [Test]
        public void LaunchRampsOnBackAndCriticalHullFollowsImpactWithThreeChestPulses()
        {
            var output = new Output { Connected = true };
            using var feedback = new VestFeedback(output);
            feedback.SetActive(true);
            feedback.StartEngine(0);
            feedback.Tick(.11);
            feedback.Tick(.22);
            Assert.IsTrue(feedback.Impact(3));
            feedback.WarnHull(3);
            feedback.Tick(3.25);
            Assert.AreEqual(4, output.Pulses);
            feedback.Tick(3.31);
            feedback.Tick(3.49);
            feedback.Tick(3.67);
            feedback.Tick(4);
            CollectionAssert.AreEqual(new[] { VestPulse.EngineLow, VestPulse.EngineMedium, VestPulse.EngineHigh,
                VestPulse.Impact, VestPulse.HullWarning, VestPulse.HullWarning, VestPulse.HullWarning }, output.Frames);
            var frames = output.Frames.SelectMany(pulse =>
                JsonUtility.FromJson<BhapticsProtocol.Request>(BhapticsProtocol.Pulse(true, true, pulse)).Submit).ToArray();
            CollectionAssert.AreEqual(new[] { 202, 202, 202, 201, 202, 201, 201, 201 }, frames.Select(s => s.Frame.Position));
            CollectionAssert.AreEqual(new[] { 6, 12, 18, 20, 20, 16, 16, 16 }, frames.Select(s => s.Frame.DotPoints[0].Intensity));
        }

        [Test]
        public void PausingOrLosingVestDiscardsRemainingSteps()
        {
            var output = new Output { Connected = true };
            using var feedback = new VestFeedback(output);
            feedback.SetActive(true);
            feedback.StartEngine(0);
            feedback.SetActive(false);
            feedback.Tick(1);
            feedback.SetActive(true);
            feedback.WarnHull(2);
            output.Connected = false;
            feedback.Tick(2.1);
            output.Connected = true;
            feedback.Tick(3);
            CollectionAssert.AreEqual(new[] { VestPulse.EngineLow }, output.Frames);
        }

        [Test]
        public void ManualTestRequiresPermissionAndDisposalStopsOnlyOnce()
        {
            var output = new Output { Connected = true };
            var feedback = new VestFeedback(output);
            Assert.IsFalse(feedback.Test(0, false));
            Assert.IsTrue(feedback.Test(0, true));
            feedback.SetActive(true);
            Assert.IsFalse(feedback.Test(2, true));
            feedback.Dispose(); feedback.Dispose();
            Assert.IsFalse(feedback.Impact(3));
            Assert.IsFalse(feedback.Test(3, true));
            Assert.AreEqual(1, output.Disposals);
            Assert.AreEqual(1, output.Stops);
        }

        [Test]
        public void ProtocolTargetsOnlyVestWithBoundedFiniteEffectsAndScopedStops()
        {
            var request = JsonUtility.FromJson<BhapticsProtocol.Request>(BhapticsProtocol.Pulse(true, true));
            Assert.IsEmpty(request.Register);
            CollectionAssert.AreEqual(new[] { 201, 202 }, request.Submit.Select(s => s.Frame.Position));
            foreach (var command in request.Submit)
            {
                Assert.AreEqual("frame", command.Type);
                Assert.That(command.Frame.DurationMillis, Is.InRange(100, 200));
                Assert.AreEqual(20, command.Frame.DotPoints.Length);
                CollectionAssert.AreEqual(Enumerable.Range(0, 20), command.Frame.DotPoints.Select(d => d.Index));
                Assert.That(command.Frame.DotPoints.All(d => d.Intensity > 0 && d.Intensity <= 20));
            }
            var stop = JsonUtility.FromJson<BhapticsProtocol.Request>(BhapticsProtocol.Stop());
            Assert.That(stop.Submit.All(s => s.Type == "turnOff"));
            CollectionAssert.AreEquivalent(request.Submit.Select(s => s.Key), stop.Submit.Select(s => s.Key));
            Assert.AreEqual(1, JsonUtility.FromJson<BhapticsProtocol.Request>(BhapticsProtocol.Pulse(false, true)).Submit.Length);
        }

        [Test]
        public void DeviceStatusCannotMistakeHeadOrHandsForAVest()
        {
            Assert.AreEqual((false, false), BhapticsProtocol.Devices("{\"ConnectedPositions\":[\"Head\",\"HandL\"]}"));
            Assert.AreEqual((true, false), BhapticsProtocol.Devices("{\"ConnectedPositions\":[\"VestFront\"]}"));
            Assert.AreEqual((true, true), BhapticsProtocol.Devices("{\"ConnectedPositions\":[\"Vest\"]}"));
            Assert.AreEqual((false, false), BhapticsProtocol.Devices("{}"));
        }

        [Test]
        public async Task LocalPlayerReceivesFinitePulseAndStopAndDisconnectDiscardsNewEffects()
        {
            using var server = new PlayerStub();
            using var client = new BhapticsClient(server.Address);
            var accepting = server.Accept();
            Assert.IsFalse(client.Pulse());
            using var socket = await accepting;
            await server.Reply(socket, "VestFront", true); // Клиент должен принимать и сообщения, разбитые на фрагменты
            await Until(() => client.Connected);
            // При первом подключении останавливаем только прежние эффекты этой игры
            StringAssert.Contains("turnOff", await server.Receive(socket));
            await Task.Delay(3300); // При отсутствии изменений Player может молчать между импульсами
            Assert.IsTrue(client.Pulse());
            var request = JsonUtility.FromJson<BhapticsProtocol.Request>(await server.Receive(socket));
            Assert.AreEqual(1, request.Submit.Length);
            Assert.AreEqual("frame", request.Submit[0].Type);
            Assert.AreEqual(201, request.Submit[0].Frame.Position);
            Assert.AreEqual(180, request.Submit[0].Frame.DurationMillis);
            client.Stop();
            StringAssert.Contains("turnOff", await server.Receive(socket));
            await server.Reply(socket, "");
            await Until(() => !client.Connected);
            Assert.IsFalse(client.Pulse());
            await server.Reply(socket, "VestFront");
            await Until(() => client.Connected);
            await Task.Delay(60);
            Assert.AreEqual(1, client.Sent); // После восстановления соединения пропущенный импульс не повторяется
            client.Dispose(); client.Dispose();
            await Until(() => client.Completion.IsCompleted);
            Assert.IsFalse(client.Connected);
            Assert.IsFalse(client.Pulse());
            await client.Completion;
        }

        [Test]
        public async Task MissingPlayerDoesNotBlockShutdown()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
            using var client = new BhapticsClient($"ws://127.0.0.1:{port}/v2/feedbacks");
            Assert.IsFalse(client.Pulse());
            await Task.Delay(50);
            client.Dispose();
            await Until(() => client.Completion.IsCompleted);
            await client.Completion;
        }

        private static async Task Until(Func<bool> condition)
        {
            for (int i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
            Assert.IsTrue(condition(), "Timed out waiting for local Player state");
        }

        private sealed class PlayerStub : IDisposable
        {
            private readonly TcpListener listener = new(IPAddress.Loopback, 0);
            private readonly CancellationTokenSource timeout = new(10000);
            private TcpClient peer;
            public string Address { get; }
            public PlayerStub()
            {
                listener.Start();
                Address = $"ws://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/v2/feedbacks";
            }
            public async Task<WebSocket> Accept()
            {
                peer = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                var stream = peer.GetStream();
                var header = new StringBuilder(); var buffer = new byte[1];
                while (!header.ToString().EndsWith("\r\n\r\n"))
                {
                    int count = await stream.ReadAsync(buffer, 0, 1, timeout.Token).ConfigureAwait(false);
                    if (count == 0 || header.Length > 8192) throw new InvalidOperationException("Bad handshake");
                    header.Append((char)buffer[0]);
                }
                string key = header.ToString().Split('\n').Single(s => s.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)).Split(':')[1].Trim();
                using var sha = SHA1.Create();
                string accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                await stream.WriteAsync(response, 0, response.Length, timeout.Token).ConfigureAwait(false);
                return WebSocket.CreateFromStream(stream, true, null, TimeSpan.FromSeconds(20));
            }
            public async Task Reply(WebSocket socket, string position, bool fragment = false)
            {
                byte[] bytes = Encoding.UTF8.GetBytes("{\"ConnectedPositions\":[\"" + position + "\"]}");
                if (fragment)
                {
                    await socket.SendAsync(new ArraySegment<byte>(bytes, 0, 8), WebSocketMessageType.Text, false, timeout.Token);
                    await socket.SendAsync(new ArraySegment<byte>(bytes, 8, bytes.Length - 8), WebSocketMessageType.Text, true, timeout.Token);
                }
                else await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, timeout.Token);
            }
            public async Task<string> Receive(WebSocket socket)
            {
                var bytes = new byte[8192];
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(bytes), timeout.Token);
                Assert.IsTrue(result.EndOfMessage);
                return Encoding.UTF8.GetString(bytes, 0, result.Count);
            }
            public void Dispose() { timeout.Cancel(); peer?.Dispose(); listener.Stop(); timeout.Dispose(); }
        }
    }
}
