using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using NUnit.Framework;

namespace OrbitalCourier.Tests
{
    public class FuturiftTests
    {
        private sealed class Transport : IFuturiftTransport
        {
            public readonly List<byte[]> Frames = new();
            public bool Closed, Throw;
            public void Send(byte[] packet)
            { if (Throw) throw new SocketException(); Frames.Add(packet); }
            public void Dispose() { Closed = true; }
        }

        [Test]
        public void NoCommandsBeforeArmAndOnlyNeutralKeepaliveAfterReturn()
        {
            var sink = new Transport();
            using var session = new FuturiftSession(new FuturiftConfig(), () => sink);
            session.Input(1, 1, true, 0); session.Tick(0, .1f);
            Assert.IsEmpty(sink.Frames);
            session.Arm(0);
            session.Input(1, 0, true, .1); session.Tick(.1, .1f);
            Assert.AreEqual(-.1f, session.Snapshot.roll, .0001);
            session.Disarm("PAUSE"); session.Tick(.2, .1f);
            Assert.AreEqual(FuturiftState.Off, session.Snapshot.state);
            Assert.IsFalse(sink.Closed);
            CollectionAssert.AreEqual(FuturiftProtocol.Encode(0, 0), sink.Frames[^1]);
            int count = sink.Frames.Count;
            session.Input(1, 0, true, .3); session.Tick(.3, .1f);
            Assert.AreEqual(count + 1, sink.Frames.Count);
            CollectionAssert.AreEqual(FuturiftProtocol.Encode(0, 0), sink.Frames[^1]);
        }

        [Test]
        public void LimitsSlewAndWatchdogReturnsWithoutMainThreadInput()
        {
            var sink = new Transport();
            using var session = new FuturiftSession(new FuturiftConfig(), () => sink);
            session.Arm(0);
            for (int i = 1; i <= 40; i++)
            { session.Input(20, -20, true, i * .1); session.Tick(i * .1, .1f); }
            Assert.AreEqual(2, session.Snapshot.pitch, .0001);
            Assert.AreEqual(-2, session.Snapshot.roll, .0001);
            session.Tick(5, 1); // Даже при задержке на секунду угол изменится максимум на 0,1 градуса
            Assert.AreEqual(1.9f, session.Snapshot.pitch, .0001);
            Assert.AreEqual(FuturiftState.Returning, session.Snapshot.state);
            for (int i = 1; i <= 25; i++) session.Tick(5 + i * .1, .1f);
            Assert.AreEqual(FuturiftState.Off, session.Snapshot.state);
            Assert.AreEqual("HEARTBEAT_TIMEOUT", session.Snapshot.reason);
            CollectionAssert.AreEqual(FuturiftProtocol.Encode(0, 0), sink.Frames[^1]);
        }

        [Test]
        public void AxisInversionAndNoMovementOutsideFlight()
        {
            using var session = new FuturiftSession(new FuturiftConfig { invertPitch = true, invertRoll = true }, () => new Transport());
            session.Arm(0); session.Input(1, 1, true, .1); session.Tick(.1, .1f);
            Assert.Greater(session.Snapshot.pitch, 0); Assert.Greater(session.Snapshot.roll, 0);
            session.Input(1, 1, false, .2); session.Tick(.2, .1f);
            Assert.AreEqual(0, session.Snapshot.pitch); Assert.AreEqual(0, session.Snapshot.roll);
        }

        [Test]
        public void SendFailureLatchesUntilRestart()
        {
            var sink = new Transport { Throw = true };
            using var session = new FuturiftSession(new FuturiftConfig(), () => sink);
            session.Arm(0); session.Tick(.1, .1f);
            Assert.AreEqual(FuturiftState.Fault, session.Snapshot.state);
            Assert.IsTrue(sink.Closed);
            session.Arm(.2); Assert.AreEqual(FuturiftState.Fault, session.Snapshot.state);
        }

        [Test]
        public void RejectsBadConfigAndNonFiniteInput()
        {
            Assert.Throws<ArgumentException>(() => new FuturiftConfig { pitchDegrees = 20 }.Validate());
            Assert.Throws<ArgumentException>(() => new FuturiftConfig { degreesPerSecond = float.NaN }.Validate());
            Assert.Throws<ArgumentException>(() => new FuturiftConfig { host = "bad" }.Validate());
            using var session = new FuturiftSession(new FuturiftConfig(), () => new Transport());
            session.Arm(0); session.Input(float.NaN, 0, true, .1);
            Assert.AreEqual(FuturiftState.Returning, session.Snapshot.state);
        }

        [Test]
        public void UdpDatagramArrivesIntactOnLoopback()
        {
            using var listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            listener.Client.ReceiveTimeout = 1000;
            int port = ((IPEndPoint)listener.Client.LocalEndPoint).Port;
            using var sender = new FuturiftUdp(new FuturiftConfig { port = port });
            var expected = FuturiftProtocol.Encode(1.25f, -2.5f);
            sender.Send(expected);
            var endpoint = new IPEndPoint(IPAddress.Any, 0);
            CollectionAssert.AreEqual(expected, listener.Receive(ref endpoint));
        }

        [Test]
        public void EscapedFloatBytesAndChecksumDecodeWithIndependentBitwiseCrc()
        {
            float pitch = BitConverter.ToSingle(new byte[] { 253, 254, 255, 63 }, 0);
            float roll = -1.25f;
            var packet = FuturiftProtocol.Encode(pitch, roll);
            Assert.AreEqual(33, packet.Length);
            Assert.AreEqual(255, packet[0]);
            var raw = new List<byte> { packet[1], packet[2], packet[3] };
            int index = 4;
            while (packet[index] != 254)
            {
                byte b = packet[index++];
                if (b == 253) b = (byte)(packet[index++] + 253);
                raw.Add(b);
            }
            Assert.AreEqual(17, raw.Count);
            var data = raw.ToArray();
            Assert.AreEqual(pitch, BitConverter.ToSingle(data, 3));
            Assert.AreEqual(roll, BitConverter.ToSingle(data, 7));
            Assert.AreEqual(0, BitConverter.ToSingle(data, 11));
            int crc = 58005;
            for (int i = 0; i < 15; i++)
            {
                crc ^= data[i] << 8;
                for (int bit = 0; bit < 8; bit++) crc = ((crc << 1) ^ ((crc & 0x8000) != 0 ? 0x1021 : 0)) & 65535;
            }
            Assert.AreEqual(crc, data[15] | data[16] << 8);
        }
    }
}
