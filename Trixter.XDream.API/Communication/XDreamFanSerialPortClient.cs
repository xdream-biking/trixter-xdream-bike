using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Trixter.XDream.API.Communications
{
    /// <summary>
    /// Implementation of <see cref="XDreamFanClient"/> that receives fan data over a serial port.
    /// </summary>
    public class XDreamFanSerialPortClient : XDreamSerialPortBase, XDreamFanClient
    {
        private readonly object fanVoltageSync = new object();
        private int? fanVoltage;
        private DateTimeOffset lastPacketReceived;
        private bool hasReceivedPacket;
        private int fanVoltageTimeoutMilliseconds = 100;

        public event XDreamStateFanUpdatedDelegate<XDreamFanClient> StateUpdated;

        public int FanVoltage
        {
            get
            {
                lock (this.fanVoltageSync)
                {
                    if (!this.fanVoltage.HasValue) return 0;

                    if (this.hasReceivedPacket &&
                        (DateTimeOffset.UtcNow - this.lastPacketReceived).TotalMilliseconds <= this.fanVoltageTimeoutMilliseconds)
                        return this.fanVoltage.Value;

                    this.fanVoltage = null;
                    return 0;
                }
            }
        }

        public int FanVoltageTimeoutMilliseconds
        {
            get
            {
                lock (this.fanVoltageSync)
                    return this.fanVoltageTimeoutMilliseconds;
            }
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value));

                lock (this.fanVoltageSync)
                    this.fanVoltageTimeoutMilliseconds = value;
            }
        }

        protected virtual void OnStateUpdated(XDreamFanState state) => this.StateUpdated?.Invoke(this, state);

        protected override void OnPacketReceived(byte[] packet)
        {
            DateTimeOffset timeStamp = DateTimeOffset.UtcNow;
            XDreamFanMessage state = new XDreamFanMessage(packet, timeStamp);

            lock (this.fanVoltageSync)
            {
                this.fanVoltage = state.FanVoltage;
                this.lastPacketReceived = timeStamp;
                this.hasReceivedPacket = true;
            }

            this.OnStateUpdated(state);
        }

        public XDreamFanSerialPortClient() : base(XDreamSerialData.CreateFanStatePacketStateMachine(), null)
        {
        }

        protected override void AfterConnect()
        {
            base.AfterConnect();
            lock (this.fanVoltageSync)
            {
                this.fanVoltage = 0;
                this.hasReceivedPacket = false;
            }
        }

        protected override void OnSendPacket(out byte[] outputPacket)
        {
            outputPacket = null;
        }
    }
}