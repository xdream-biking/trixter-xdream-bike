using System;
using System.Threading;
using NUnit.Framework;
using Trixter.XDream.API.Communications;

namespace Trixter.XDream.API.Testing.Communications
{
    [TestFixture]
    public class XDreamFanPacketTests
    {
        [Test]
        public void FanPacketStateMachineParsesByteTriple()
        {
            IPacketStateMachine stateMachine = XDreamSerialData.CreateFanStatePacketStateMachine();
            byte[] packet = { 0x6a, 0x25, (byte)(0x6a ^ 0x25) };

            Assert.That(stateMachine.Add(packet[0]), Is.EqualTo(PacketState.Incomplete));
            Assert.That(stateMachine.Add(packet[1]), Is.EqualTo(PacketState.Incomplete));
            Assert.That(stateMachine.Add(packet[2]), Is.EqualTo(PacketState.Complete));
            Assert.That(stateMachine.LastPacket, Is.EqualTo(packet));
        }

        [Test]
        public void FanPacketStateMachineRejectsIncorrectChecksum()
        {
            IPacketStateMachine stateMachine = XDreamSerialData.CreateFanStatePacketStateMachine();

            Assert.That(stateMachine.Add(0x6a), Is.EqualTo(PacketState.Incomplete));
            Assert.That(stateMachine.Add(0x25), Is.EqualTo(PacketState.Incomplete));
            Assert.That(stateMachine.Add(0x00), Is.EqualTo(PacketState.Invalid));
        }

        [Test]
        public void FanMessageExposesVoltageAndTimestamp()
        {
            DateTimeOffset timestamp = new DateTimeOffset(2026, 12, 6, 16, 0, 0, TimeSpan.Zero);
            XDreamFanMessage message = new XDreamFanMessage(new byte[] { 0x6a, 0x25, (byte)(0x6a ^ 0x25) }, timestamp);

            Assert.That(message.FanVoltage, Is.EqualTo(0x25));
            Assert.That(message.TimeStamp, Is.EqualTo(timestamp));
        }

        [Test]
        public void FanMessageRejectsIncorrectChecksum()
        {
            Assert.Throws<ArgumentException>(() => new XDreamFanMessage(new byte[] { 0x6a, 0x25, 0x00 }));
        }

        [Test]
        public void FanClientVoltageDefaultsToZeroAndExpiresAfterConfiguredTimeout()
        {
            using (TestableXDreamFanSerialPortClient client = new TestableXDreamFanSerialPortClient())
            {
                Assert.That(client.FanVoltageTimeoutMilliseconds, Is.EqualTo(100));
                Assert.That(client.FanVoltage, Is.Zero);

                client.FanVoltageTimeoutMilliseconds = 30;
                client.ReceivePacket(new byte[] { 0x6a, 0x25, (byte)(0x6a ^ 0x25) });

                Assert.That(client.FanVoltage, Is.EqualTo(0x25));
                Thread.Sleep(80);
                Assert.That(client.FanVoltage, Is.Zero);
            }
        }

        [Test]
        public void FanClientRejectsNegativeVoltageTimeout()
        {
            using (TestableXDreamFanSerialPortClient client = new TestableXDreamFanSerialPortClient())
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => client.FanVoltageTimeoutMilliseconds = -1);
            }
        }

        private sealed class TestableXDreamFanSerialPortClient : XDreamFanSerialPortClient
        {
            public void ReceivePacket(byte[] packet) => this.OnPacketReceived(packet);
        }
    }
}
