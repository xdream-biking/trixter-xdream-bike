using System;

namespace Trixter.XDream.API
{
    public class XDreamFanMessage : XDreamFanState
    {
        /* Packet content
         *                            6A 00 00
         * (00) Header ---------------+  |  |
         * (01) Voltage -----------------+  |
         * (02) XOR of header and voltage -+
         */

        public DateTimeOffset TimeStamp { get; private set; }
        public int FanVoltage { get; private set; }

        public XDreamFanMessage(DateTimeOffset timeStamp, byte[] rawInput) : this(rawInput, timeStamp)
        {
        }

        public XDreamFanMessage(byte[] rawInput, DateTimeOffset? timeStamp = null)
        {
            if (rawInput == null)
                throw new ArgumentNullException(nameof(rawInput));

            if (rawInput.Length != 3)
                throw new ArgumentException("Fan packets must contain exactly three bytes.", nameof(rawInput));

            if (rawInput[0] != 0x6A)
                throw new ArgumentException("Invalid header.", nameof(rawInput));

            if (rawInput[2] != (byte)(rawInput[0] ^ rawInput[1]))
                throw new ArgumentException("Packet checksum mismatch.", nameof(rawInput));

            this.TimeStamp = timeStamp ?? DateTimeOffset.Now;
            this.FanVoltage = rawInput[1];
        }
    }
}