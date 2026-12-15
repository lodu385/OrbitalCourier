using System;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace OrbitalCourier
{
    [Serializable]
    public sealed class FuturiftConfig
    {
        public string host = "127.0.0.1";
        public int port = 6065;
        public float pitchDegrees = 2;
        public float rollDegrees = 2;
        public float degreesPerSecond = 1;
        public bool invertPitch;
        public bool invertRoll;

        public void Validate()
        {
            if (!IPAddress.TryParse(host, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
                throw new ArgumentException("host must be an IPv4 address");
            if (port < 1 || port > 65535) throw new ArgumentException("port must be 1..65535");
            Check(pitchDegrees, .1f, 5, "pitchDegrees");
            Check(rollDegrees, .1f, 5, "rollDegrees");
            Check(degreesPerSecond, .5f, 2, "degreesPerSecond");
        }

        private static void Check(float value, float min, float max, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
                throw new ArgumentException(name + " outside test limits " + min + ".." + max);
        }
    }

    // Формат пакета взят из FutuRiftController.cs в архиве materials/packages/Futurift.unitypackage
    // Сохраняем длину пакета в 33 байта, экранирование, порядок байтов от младшего к старшему для float32 и начальное значение CRC
    public static class FuturiftProtocol
    {
        public static byte[] Encode(float pitch, float roll)
        {
            var frame = new byte[33];
            frame[0] = 255; frame[1] = 33; frame[2] = 12; frame[3] = 3;
            int index = 4;
            ushort crc = 58005;
            for (int i = 1; i < 4; i++) crc = Crc(crc, frame[i]);
            foreach (float value in new[] { pitch, roll, 0f })
            {
                var bytes = BitConverter.GetBytes(value);
                if (!BitConverter.IsLittleEndian) Array.Reverse(bytes);
                foreach (byte b in bytes) { crc = Crc(crc, b); Escape(frame, ref index, b); }
            }
            Escape(frame, ref index, (byte)crc);
            Escape(frame, ref index, (byte)(crc >> 8));
            frame[index] = 254;
            return frame;
        }

        private static void Escape(byte[] frame, ref int index, byte value)
        {
            if (value >= 253) { frame[index++] = 253; frame[index++] = (byte)(value - 253); }
            else frame[index++] = value;
        }

        private static ushort Crc(ushort crc, byte b)
        {
            var a = (ushort)(255 & (crc >> 8 ^ b));
            var c = (ushort)(a ^ (uint)a >> 4);
            return (ushort)((crc ^ c << 4 ^ c >> 3) << 8 ^ (c ^ c << 5) & 255);
        }
    }

    public interface IFuturiftTransport : IDisposable { void Send(byte[] packet); }

    public sealed class FuturiftUdp : IFuturiftTransport
    {
        private readonly UdpClient client = new();
        private readonly IPEndPoint endpoint;
        public FuturiftUdp(FuturiftConfig config)
        {
            endpoint = new IPEndPoint(IPAddress.Parse(config.host), config.port);
            client.Client.SendTimeout = 100;
        }
        public void Send(byte[] packet) => client.Send(packet, packet.Length, endpoint);
        public void Dispose() => client.Dispose();
    }

    public enum FuturiftState { Off, Armed, Returning, Fault }

    // Сеанс выполняет команды по очереди, поэтому фоновый поток может вернуть кресло в нейтральное положение при потере фокуса
    // Положение камеры и импульс столкновения не используются для управления креслом
    public sealed class FuturiftSession : IDisposable
    {
        private readonly object gate = new();
        private readonly float pitchLimit, rollLimit, slew, pitchSign, rollSign;
        private readonly Func<IFuturiftTransport> factory;
        private IFuturiftTransport transport;
        private FuturiftState state;
        private double heartbeat;
        private float targetPitch, targetRoll, pitch, roll;
        private string reason = "OFF";
        private long packets;

        public FuturiftSession(FuturiftConfig config, Func<IFuturiftTransport> factory)
        {
            config.Validate(); this.factory = factory;
            pitchLimit = config.pitchDegrees; rollLimit = config.rollDegrees; slew = config.degreesPerSecond;
            pitchSign = config.invertPitch ? -1 : 1; rollSign = config.invertRoll ? -1 : 1;
        }

        public (FuturiftState state, float pitch, float roll, long packets, string reason) Snapshot
        { get { lock (gate) return (state, pitch, roll, packets, reason); } }

        public void Arm(double now)
        {
            lock (gate)
            {
                if (state != FuturiftState.Off) return;
                try
                {
                    transport ??= factory(); heartbeat = now;
                    targetPitch = targetRoll = pitch = roll = 0;
                    state = FuturiftState.Armed; reason = "ARMED";
                }
                catch (Exception e) { Fail(e); }
            }
        }

        public void Input(float x, float y, bool flying, double now)
        {
            lock (gate)
            {
                if (state != FuturiftState.Armed) return;
                heartbeat = now;
                if (float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y))
                { Disarm("INVALID_INPUT"); return; }
                targetPitch = flying ? -Mathf.Clamp(y, -1, 1) * pitchLimit * pitchSign : 0;
                targetRoll = flying ? -Mathf.Clamp(x, -1, 1) * rollLimit * rollSign : 0;
            }
        }

        public void Disarm(string why)
        {
            lock (gate)
            {
                if (state != FuturiftState.Armed) return;
                state = FuturiftState.Returning; targetPitch = targetRoll = 0; reason = why;
            }
        }

        public void Tick(double now, float dt)
        {
            lock (gate)
            {
                if (state == FuturiftState.Fault || transport == null) return;
                if (now - heartbeat > .5) Disarm("HEARTBEAT_TIMEOUT");
                // После задержки планировщика ограничиваем шаг, чтобы кресло не меняло наклон рывком
                float step = slew * Mathf.Clamp(dt, 0, .1f);
                pitch = Mathf.MoveTowards(pitch, targetPitch, step);
                roll = Mathf.MoveTowards(roll, targetRoll, step);
                try
                {
                    transport.Send(FuturiftProtocol.Encode(pitch, roll)); packets++;
                    if (state == FuturiftState.Returning && pitch == 0 && roll == 0)
                    { state = FuturiftState.Off; }
                }
                catch (Exception e) { Fail(e); }
            }
        }

        private void Fail(Exception e)
        {
            state = FuturiftState.Fault; reason = e.GetType().Name + ": " + e.Message;
            try { transport?.Dispose(); } catch { /* Сохраняем исходную ошибку отправки */ }
            transport = null;
        }

        public void Dispose()
        {
            lock (gate)
            {
                // При завершении работы повторно отправляем нейтральное положение на случай сбоя после штатного плавного возврата
                try { transport?.Send(FuturiftProtocol.Encode(0, 0)); }
                catch (Exception e) { reason = e.Message; }
                finally { transport?.Dispose(); transport = null; state = FuturiftState.Off; }
            }
        }
    }
}
