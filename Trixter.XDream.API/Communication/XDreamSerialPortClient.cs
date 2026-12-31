using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Threading.Tasks;

namespace Trixter.XDream.API.Communications
{
    /// <summary>
    /// Implementation of <see cref="XDreamClient"/> that interacts with a real Trixter X-Dream V1 bike over a serial port.
    /// </summary>
    public class XDreamSerialPortClient : XDreamSerialPortBase, XDreamClient
    {
        private const int detectionTimeoutMilliseconds = 500;

        public const int MaxResistance = XDreamSerialData.MaxResistance;
        public const int ResistancePulseIntervalMilliseconds = 10;
        private const int DefaultDisconnectTimeoutMilliseconds = 1000;
        private const int DisconnectCheckIntervalMilliseconds = 100;
        
        readonly object disconnectSync = new object();
        System.Timers.Timer disconnectTimer;
        int disconnectTimeoutMilliseconds = DefaultDisconnectTimeoutMilliseconds;
        DateTimeOffset lastPacketTimestamp;
        bool isConnected;
        int resistanceLevel = 0;

        public event XDreamStateUpdatedDelegate<XDreamClient> StateUpdated;
        public event EventHandler Disconnected;

        public int DisconnectTimeoutMilliseconds
        {
            get { lock (this.disconnectSync) return this.disconnectTimeoutMilliseconds; }
            set
            {
                if (this.IsDisposed)
                    throw new InvalidOperationException();
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value));

                lock (this.disconnectSync)
                {
                    this.disconnectTimeoutMilliseconds = value;
                    if (value == 0)
                    {
                        this.disconnectTimer.Stop();
                    }
                    else if (this.isConnected && !this.disconnectTimer.Enabled)
                    {
                        this.disconnectTimer.Start();
                    }
                }
            }
        }

        public int Resistance
        { 
            get => this.resistanceLevel; 
            set
            {
                if (this.IsDisposed)
                    throw new InvalidOperationException();

                this.resistanceLevel = Math.Min(XDreamSerialData.ResistanceLevels.Count-1, Math.Max(0, value));

                this.MessageTimerEnabled = this.resistanceLevel != 0;
            }
        }

        protected virtual void OnStateUpdated(XDreamState message) => this.StateUpdated?.Invoke(this, message);
        protected virtual void OnDisconnected() => this.Disconnected?.Invoke(this, EventArgs.Empty);

        protected override void OnPacketReceived(byte[] packet)
        {
            DateTimeOffset timeStamp = DateTimeOffset.Now;
            lock (this.disconnectSync)
            {
                if (this.isConnected)
                    this.lastPacketTimestamp = timeStamp;
            }

            this.OnStateUpdated(new XDreamMessage(packet, timeStamp));
        }

        public XDreamSerialPortClient() : base(XDreamSerialData.CreateBikeStatePacketStateMachine(), ResistancePulseIntervalMilliseconds)
        {
            this.disconnectTimer = new System.Timers.Timer(DisconnectCheckIntervalMilliseconds);
            this.disconnectTimer.AutoReset = true;
            this.disconnectTimer.Elapsed += this.DisconnectTimer_Elapsed;
        }

        private void DisconnectTimer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            lock (this.disconnectSync)
            {
                if (!this.isConnected || this.disconnectTimeoutMilliseconds == 0)
                    return;

                double elapsedMilliseconds = DateTimeOffset.Now.Subtract(this.lastPacketTimestamp).TotalMilliseconds;
                if (elapsedMilliseconds < this.disconnectTimeoutMilliseconds)
                    return;

                this.isConnected = false;
                this.disconnectTimer.Stop();
            }

            try
            {
                this.Disconnect();
            }
            finally
            {
                this.OnDisconnected();
            }
        }

        protected override void AfterConnect()
        {
            base.AfterConnect();

            this.Resistance = 0;

            lock (this.disconnectSync)
            {
                this.isConnected = true;
                this.lastPacketTimestamp = DateTimeOffset.Now;
                if (this.disconnectTimeoutMilliseconds > 0)
                    this.disconnectTimer.Start();
            }
        }

        protected override void BeforeDisconnect()
        {
            base.BeforeDisconnect();

            lock (this.disconnectSync)
            {
                this.isConnected = false;
                this.disconnectTimer.Stop();
            }

            this.Resistance = 0;
        }

        public override void Dispose()
        {
            base.Dispose();

            lock (this.disconnectSync)
            {
                this.disconnectTimer?.Dispose();
                this.disconnectTimer = null;
            }
        }

        protected override void OnSendPacket(out byte [] outputPacket)
        {
            outputPacket = XDreamSerialData.ResistanceLevels[this.resistanceLevel];
        }

        /// <summary>
        /// Locates the serial ports in the computer that appear to have an X-Dream bike attached and delivering valid data.
        /// </summary>
        /// <param name="ports"></param>
        /// <returns></returns>
        public static string[] FindPorts(string[] ports = null)
        {
            if (ports == null)
                ports = SerialPort.GetPortNames() ?? Array.Empty<string>();

            if (ports.Length == 0)
                return ports;

            ports = ports
                .Where(portName => !String.IsNullOrWhiteSpace(portName))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            Task<bool>[] tasks = ports
                .Select(portName => Task.Run(() => TryPort(portName)))
                .ToArray();

            // If it hasn't responded in 500ms, it's unlikely to.
            Task.WhenAll(tasks).Wait(detectionTimeoutMilliseconds);

            return tasks
                .Select((task, index) => task.Status == TaskStatus.RanToCompletion && task.Result ? ports[index] : null)
                .Where(portName => portName != null)
                .OrderBy(portName => portName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }


        private static async Task<bool> TryPort(string portName)
        {
            try
            {
                using (XDreamSerialPortClient port = new XDreamSerialPortClient())
                {
                    var packetReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    port.StateUpdated += (sender, message) => packetReceived.TrySetResult(true);

                    try
                    {
                        port.Connect(portName);
                    }
                    catch
                    {
                        // Ignore exceptions, just means this port isn't usable
                        return false;
                    }

                    Task completedTask = await Task.WhenAny(packetReceived.Task, Task.Delay(detectionTimeoutMilliseconds)).ConfigureAwait(false);
                    return completedTask == packetReceived.Task;
                }
            }
            catch
            {
                // Ignore exceptions, just means this port isn't usable
                return false;
            }
        }
    }
}
