using System.Threading;
using NUnit.Framework;
using Trixter.XDream.API.Communications;

namespace Trixter.XDream.API.Testing.Communications
{
    [TestFixture]
    public class XDreamSerialPortServerResistanceTests
    {
        [TestCase(-1, 0)]
        [TestCase(0, 0)]
        [TestCase(125, 125)]
        [TestCase(250, 250)]
        [TestCase(251, 250)]
        public void ResistanceIsClampedToSupportedRange(int requested, int expected)
        {
            using (var server = new TestableServer())
            {
                server.Resistance = requested;

                Assert.That(server.Resistance, Is.EqualTo(expected));
            }
        }

        [Test]
        public void ResistanceChangedIsRaisedOnlyWhenResistanceChanges()
        {
            using (var server = new TestableServer())
            {
                int eventCount = 0;
                server.ResistanceChanged += sender => Interlocked.Increment(ref eventCount);

                server.Resistance = 75;
                server.Resistance = 75;

                Assert.That(server.Resistance, Is.EqualTo(75));
                Assert.That(Volatile.Read(ref eventCount), Is.EqualTo(1));
            }
        }

        [Test]
        public void PositiveResistanceExpiresAfterInterval()
        {
            using (var server = new TestableServer())
            using (var resistanceChangedToZero = new ManualResetEventSlim())
            {
                server.ResistanceChanged += sender =>
                {
                    if (server.Resistance == 0)
                        resistanceChangedToZero.Set();
                };

                server.Resistance = 100;

                Assert.That(resistanceChangedToZero.Wait(2000), Is.True,
                    "Positive resistance did not expire to zero.");
                Assert.That(server.Resistance, Is.Zero);
            }
        }

        [Test]
        public void SettingZeroCancelsPositiveResistance()
        {
            using (var server = new TestableServer())
            using (var resistanceChangedToZero = new ManualResetEventSlim())
            {
                server.ResistanceChanged += sender =>
                {
                    if (server.Resistance == 0)
                        resistanceChangedToZero.Set();
                };

                server.Resistance = 100;
                server.Resistance = 0;

                Assert.That(resistanceChangedToZero.Wait(250), Is.True);
                Assert.That(server.Resistance, Is.Zero);
            }
        }

        [Test]
        public void ReceivedResistancePacketUpdatesResistance()
        {
            using (var server = new TestableServer())
            {
                server.ReceiveResistancePacket(123);

                Assert.That(server.Resistance, Is.EqualTo(123));
            }
        }

        [Test]
        public void ReceivedResistancePacketsAreCountedPerSecond()
        {
            using (var server = new TestableServer())
            {
                server.ReceiveResistancePacket(10);
                server.ReceiveResistancePacket(20);
                server.ReceiveResistancePacket(30);

                Assert.That(server.ResistancePacketsPerSecond, Is.EqualTo(3));
            }
        }

        [Test]
        public void RepeatedPositiveResistanceRefreshesExpiration()
        {
            using (var server = new TestableServer())
            using (var resistanceChangedToZero = new ManualResetEventSlim())
            {
                server.ResistanceChanged += sender =>
                {
                    if (server.Resistance == 0)
                        resistanceChangedToZero.Set();
                };

                server.Resistance = 100;
                Thread.Sleep(30);
                server.Resistance = 110;

                Thread.Sleep(40);
                Assert.That(server.Resistance, Is.EqualTo(110));
                Assert.That(resistanceChangedToZero.Wait(2000), Is.True);
                Assert.That(server.Resistance, Is.Zero);
            }
        }

        private sealed class TestableServer : XDreamSerialPortServer
        {
            public void ReceiveResistancePacket(int resistance)
            {
                byte[] packet = new byte[XDreamSerialData.ResistancePacketLength];
                packet[0] = XDreamSerialData.MessageHeader;
                packet[1] = (byte)resistance;
                base.OnPacketReceived(packet);
            }
        }
    }
}
