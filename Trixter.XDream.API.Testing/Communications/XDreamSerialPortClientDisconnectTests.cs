using System.Threading;
using NUnit.Framework;
using Trixter.XDream.API.Communications;

namespace Trixter.XDream.API.Testing.Communications
{
    [TestFixture]
    public class XDreamSerialPortClientDisconnectTests
    {
        [Test]
        public void DisconnectsWhenNoValidPacketArrives()
        {
            using (var client = new TestableClient())
            using (var disconnected = new ManualResetEventSlim())
            {
                client.DisconnectTimeoutMilliseconds = 100;
                int eventCount = 0;
                client.Disconnected += (sender, args) =>
                {
                    Interlocked.Increment(ref eventCount);
                    disconnected.Set();
                };

                client.StartWatchdog();
                client.Resistance = 1;

                Assert.That(disconnected.Wait(2000), Is.True);
                Assert.That(client.Resistance, Is.Zero);
                Assert.That(Volatile.Read(ref eventCount), Is.EqualTo(1));
            }
        }

        [Test]
        public void ValidPacketResetsDisconnectTimeout()
        {
            using (var client = new TestableClient())
            using (var disconnected = new ManualResetEventSlim())
            {
                client.DisconnectTimeoutMilliseconds = 400;
                client.Disconnected += (sender, args) => disconnected.Set();
                client.StartWatchdog();

                Thread.Sleep(200);
                client.ReceiveValidPacket();

                Assert.That(disconnected.Wait(250), Is.False);
                Assert.That(disconnected.Wait(2000), Is.True);
            }
        }

        private sealed class TestableClient : XDreamSerialPortClient
        {
            public void StartWatchdog() => base.AfterConnect();

            public void ReceiveValidPacket()
            {
                byte[] packet = new byte[16];
                packet[0] = 0x6a;
                packet[15] = 0x6a;
                base.OnPacketReceived(packet);
            }
        }
    }
}
