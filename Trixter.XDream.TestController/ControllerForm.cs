
using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Windows.Forms;
using Trixter.XDream.API;
using Trixter.XDream.API.Communications;
using Trixter.XDream.API.Meters;

namespace Trixter.XDream.TestController
{
    public partial class ControllerForm : Form
    {

        Controller controller;
        private XDreamFanSerialPortClient fanClient;
        private System.Windows.Forms.Timer fanRequestsPerSecondTimer;
        private readonly object fanPacketSamplesSync = new object();
        private readonly Queue<DateTimeOffset> fanPacketSamples = new Queue<DateTimeOffset>();
        private bool controllerConnected;

        bool suppressEvents = false;
        const int MaxBrake = Constants.MaxBrake, MinBrake = Constants.MinBrake;
        Func<int, int> invertBrakeValue = v => MaxBrake - v + MinBrake;
        const int MaxFlywheelRPM = 1000;
        DateTimeOffset lastCrankPositionInvalidated = DateTimeOffset.MinValue;
        System.Timers.Timer updateTimer;

        public ControllerForm()
        {
            InitializeComponent();

            this.bnLeft.Tag = XDreamControllerButtons.LeftArrow;
            this.bnRight.Tag = XDreamControllerButtons.RightArrow;
            this.bnUp.Tag = XDreamControllerButtons.UpArrow;
            this.bnDown.Tag = XDreamControllerButtons.DownArrow;

            this.bnLeftGearDown.Tag = XDreamControllerButtons.FrontGearDown;
            this.bnLeftGearUp.Tag = XDreamControllerButtons.FrontGearUp;
            this.bnRightGearUp.Tag = XDreamControllerButtons.BackGearUp;
            this.bnRightGearDown.Tag = XDreamControllerButtons.BackGearDown;

            this.bnRed.Tag = XDreamControllerButtons.Red;
            this.bnBlue.Tag = XDreamControllerButtons.Blue;
            this.bnGreen.Tag = XDreamControllerButtons.Green;

            this.DoWithSuppressedEvents(() =>
            {

                this.tbLeftBrake.Minimum = MinBrake;
                this.tbLeftBrake.Maximum = MaxBrake;
                this.tbRightBrake.Minimum = MinBrake;
                this.tbRightBrake.Maximum = MaxBrake;
                this.tbBothBrakes.Minimum = MinBrake;
                this.tbBothBrakes.Maximum = MaxBrake;
                this.nudLeftBrake.Minimum = MinBrake;
                this.nudLeftBrake.Maximum = MaxBrake;
                this.nudRightBrake.Minimum = MinBrake;
                this.nudRightBrake.Maximum = MaxBrake;

                this.nudRightBrake.Value = MaxBrake;
                this.nudLeftBrake.Value = MaxBrake;

                this.tbSteering.Maximum = Constants.MaxSteering;
                this.tbSteering.Minimum = Constants.MinSteering;
                this.tbSteering.Value = Constants.MidSteering;
                
                this.nudHeartRate.Maximum = Constants.MaxHeartRate;
                this.nudHeartRate.Minimum = Constants.MinHeartRate;

                this.nudFlywheelRevTime.Maximum = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(0);
                this.nudFlywheelRevTime.Minimum = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(MaxFlywheelRPM);
                this.nudRPM.Maximum = MaxFlywheelRPM;
                this.tbFlywheelSpeed.Maximum = MaxFlywheelRPM;
            });
            this.controller = new Controller();
            this.fanClient = new XDreamFanSerialPortClient();
            this.fanClient.StateUpdated += FanClient_StateUpdated;
            this.fanRequestsPerSecondTimer = new System.Windows.Forms.Timer();
            this.fanRequestsPerSecondTimer.Interval = 100;
            this.fanRequestsPerSecondTimer.Tick += FanRequestsPerSecondTimer_Tick;
            this.fanRequestsPerSecondTimer.Start();
            this.FormClosed += ControllerForm_FormClosed;

            this.controller.ResistanceChanged += Controller_ResistanceChanged;
            this.controller.CrankPositionChanged += Controller_CrankPositionChanged;

            this.PopulateComPortBox();
            this.PopulateFanComPortBox();
            this.cbFanSerialPort.SelectedIndexChanged += FanSerialPort_SelectedIndexChanged;
            this.SetFanConnectionState(false);

            this.nudCrankPosition.Paint += (s, e) =>
            {
                this.DoWithSuppressedEvents(() => this.nudCrankPosition.Value = this.controller.State.CrankPosition);
            };

            this.updateTimer = new System.Timers.Timer();
            this.updateTimer.Interval = 1000;
            this.updateTimer.Elapsed += (s, e) =>
            {
                this.DoWithSuppressedEvents(() =>
                {
                    this.Invoke(new MethodInvoker(() =>
                    {
                        this.lbRequestsPerSecond.Text = this.controller.ResistanceRequestsPerSecond.ToString("N2");
                    }));                    
                });
            };
            this.updateTimer.AutoReset = true;

            this.nudCrankRPM.Maximum = 300;
            this.nudCrankRPM.Minimum = 0;
            this.nudCrankRevTime.Maximum = 65534;
            int crankTime = MappedCrankMeter.DefaultMappingRpmToRaw((int)this.nudCrankRPM.Maximum);
            this.nudCrankRevTime.Minimum = crankTime;
            

        }

        private void PopulateComPortBox()
        {
            string[] ports = SerialPort.GetPortNames().OrderBy(p => p).ToArray();
            this.tscSerialPorts.Items.Clear();
            this.tscSerialPorts.Items.AddRange(ports);
            string userSettings = Properties.Settings.Default.ComPort;

            int i = Array.IndexOf(ports, userSettings);
            if (i >= 0)
                this.tscSerialPorts.SelectedIndex = i;

        }

        private void PopulateFanComPortBox()
        {
            string[] ports = SerialPort.GetPortNames().OrderBy(p => p).ToArray();
            this.cbFanSerialPort.Items.Clear();
            this.cbFanSerialPort.Items.AddRange(ports);

            string userSettings = Properties.Settings.Default.FanComPort;

            int i = Array.IndexOf(ports, userSettings);
            if (i >= 0)
                this.cbFanSerialPort.SelectedIndex = i;
        }

        private void FanSerialPort_SelectedIndexChanged(object sender, EventArgs e)
        {
            this.SetFanConnectionState(this.fanConnected);
        }

        private bool fanConnected;

        private void SetFanConnectionState(bool connected)
        {
            this.fanConnected = connected;
            this.cbFanSerialPort.Enabled = !connected;
            this.bnFanConnectionToggle.Text = connected ? "Disconnect" : "Connect";
            this.bnFanConnectionToggle.Enabled = connected || this.cbFanSerialPort.SelectedIndex >= 0;
        }

        private void FanClient_StateUpdated(XDreamFanClient sender, XDreamFanState state)
        {
            lock (this.fanPacketSamplesSync)
            {
                this.fanPacketSamples.Enqueue(DateTimeOffset.UtcNow);
            }

            if (this.IsDisposed || this.Disposing || !this.IsHandleCreated)
                return;

            try
            {
                this.BeginInvoke(new MethodInvoker(() => this.lbFanVoltageValue.Text = sender.FanVoltage.ToString()));
            }
            catch (InvalidOperationException) when (this.IsDisposed || this.Disposing)
            {
            }
        }

        private void FanRequestsPerSecondTimer_Tick(object sender, EventArgs e)
        {
            DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-1);
            int requestsPerSecond;

            lock (this.fanPacketSamplesSync)
            {
                while (this.fanPacketSamples.Count > 0 && this.fanPacketSamples.Peek() <= cutoff)
                    this.fanPacketSamples.Dequeue();

                requestsPerSecond = this.fanPacketSamples.Count;
            }

            this.lbFanVoltageValue.Text = this.fanClient.FanVoltage.ToString();
            this.lbFanRequestsPerSecondValue.Text = requestsPerSecond.ToString("N2");
        }

        private void ControllerForm_FormClosed(object sender, FormClosedEventArgs e)
        {
            this.fanRequestsPerSecondTimer.Stop();
            this.fanRequestsPerSecondTimer.Dispose();
            this.fanClient.StateUpdated -= FanClient_StateUpdated;
            this.fanClient.Dispose();
        }

        private void bnFanConnectionToggle_Click(object sender, EventArgs e)
        {
            if (this.fanConnected)
            {
                this.fanClient.Disconnect();
                this.SetFanConnectionState(false);
            }
            else
            {
                this.fanClient.Connect(this.cbFanSerialPort.SelectedItem.ToString());
                this.SetFanConnectionState(true);
            }
        }

        private void DoWithSuppressedEvents(Action action)
        {
            if (action == null)
                throw new ArgumentNullException(nameof(action));

            if (this.suppressEvents)
                return;

            try
            {
                this.suppressEvents = true;

                action();
            }
            finally
            {
                this.suppressEvents = false;
            }
        }

        private void UpdateResistance()
        {
            if (this.InvokeRequired)
            {
                try
                {
                    this.Invoke(new MethodInvoker(UpdateResistance));
                }
                catch (ObjectDisposedException)
                {
                    // TODO: refactor so this doesn't happen
                    // Checking for (!this.IsDisposed && !this.Disposing) is not enough.
                }

                return;
            }
                        
            var resistance = this.controller.Resistance;
            this.lbResistanceValue.Text = resistance.ToString();
            this.vblResistance.Value = resistance;

        }

        private void Controller_ResistanceChanged(Controller sender)
        {
            this.UpdateResistance();
        }

        private void cbSeated_CheckedChanged(object sender, System.EventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {
                controller.State.Seated = this.cbSeated.Checked;
                controller.Send();
            });
        }

        private void tbSteering_ValueChanged(object sender, System.EventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {
                controller.State.Steering = tbSteering.Value;
                controller.Send();
            });

        }

        private void bnButton_Released(object sender, MouseEventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {

                Button button = sender as Button;

                XDreamControllerButtons xdb = (XDreamControllerButtons)button.Tag;

                controller.State.Buttons &= ~xdb;
                controller.Send();
            });
        }

        private void bnButton_KeyUp(object sender, KeyEventArgs e)
        {
            bnButton_Released(sender, null);
        }

        private void bnButton_Pressed(object sender, MouseEventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {
                Button button = sender as Button;

                XDreamControllerButtons xdb = (XDreamControllerButtons)button.Tag;

                controller.State.Buttons |= xdb;
                controller.Send();
            });
        }

        private void bnButton_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
                bnButton_Pressed(sender, null);
        }

        private void tbSteering_MouseUp(object sender, MouseEventArgs e)
        {
            this.tbSteering.Value = Constants.MidSteering;

        }

        private void tbCrankSpeed_ValueChanged(object sender, System.EventArgs e)
        {
            int? flywheelUpdate = null;

            this.DoWithSuppressedEvents(() =>
            {
                int rpm;

                if (sender == this.tbCrankSpeed)
                {
                    rpm = this.tbCrankSpeed.Value;
                    this.nudCrankRPM.Value = rpm;

                }
                else if (sender == this.nudCrankRPM)
                {
                    rpm = (int)this.nudCrankRPM.Value;
                    this.tbCrankSpeed.Value = rpm;
                }
                else
                    throw new Exception("Unexpected sender.");

                int crankTime = MappedCrankMeter.DefaultMappingRpmToRaw(rpm);
                this.nudCrankRevTime.Value = crankTime;

                this.controller.CrankRPM = rpm;

                if (this.cbConnectCrank.Checked)
                {
                    var expectedFlywheelSpeed = Controller.GearRatio * rpm;
                    if (this.tbFlywheelSpeed.Value < expectedFlywheelSpeed)
                        flywheelUpdate = expectedFlywheelSpeed;
                }

            });

            if (flywheelUpdate.HasValue)
                this.tbFlywheelSpeed.Value = flywheelUpdate.Value;
        }

        private void Controller_CrankPositionChanged(Controller sender, int delta)
        {
            if ((DateTimeOffset.Now - this.lastCrankPositionInvalidated).TotalMilliseconds > 10)
            {
                this.nudCrankPosition.Invalidate();
                this.lastCrankPositionInvalidated = DateTimeOffset.Now;
            }
        }

        private void tbFlywheelSpeed_ValueChanged(object sender, System.EventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {
                int rpm;

                if (sender == this.tbFlywheelSpeed)
                {
                    rpm = this.tbFlywheelSpeed.Value;
                    this.nudRPM.Value = rpm;

                }
                else if (sender == this.nudRPM)
                {
                    rpm = (int)this.nudRPM.Value;
                    this.tbFlywheelSpeed.Value = rpm;
                }
                else
                    throw new Exception("Unexpected sender.");

                int flywheelTime = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(rpm);
                this.nudFlywheelRevTime.Value = flywheelTime;

                this.controller.State.Flywheel = flywheelTime;
                this.controller.Send();

            });
        }

        private void nudFlywheelRevTime_ValueChanged(object sender, System.EventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {
                this.suppressEvents = true;
                this.controller.State.Flywheel = (int)this.nudFlywheelRevTime.Value;
                int rpm = MappedFlywheelMeter.DefaultFlywheelRawToRpm(this.controller.State.Flywheel);
                this.tbFlywheelSpeed.Value = rpm;
                this.nudRPM.Value = rpm;
                this.controller.Send();
            });
        }

        private void nudHeartRate_ValueChanged(object sender, EventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {
                this.controller.State.HeartRate = (int)this.nudHeartRate.Value;
                this.controller.Send();
            });
        }

        private void Brake_MouseUp(object sender, MouseEventArgs e)
        {
            ((TrackBar)sender).Value = invertBrakeValue(MaxBrake);
        }

        private void bnGamePad_Click(object sender, EventArgs e)
        {
            this.controller.ResistanceChanged -= Controller_ResistanceChanged;
            this.controller.CrankPositionChanged -= Controller_CrankPositionChanged;

            try
            {
                var gp = new GamePadForm();
                gp.Controller = this.controller;
                gp.ShowDialog();
            }
            finally
            {
                this.controller.ResistanceChanged += Controller_ResistanceChanged;
                this.controller.CrankPositionChanged += Controller_CrankPositionChanged;
            }
        }

        private void bnConnect_Click(object sender, EventArgs e)
        {
            if (this.controllerConnected)
            {
                this.controller.Disconnect();
                this.controllerConnected = false;
                this.tscSerialPorts.Enabled = true;
                this.tsbConnect.Text = "Connect";
                this.updateTimer.Stop();
                return;
            }

            this.controller.COMPort = this.tscSerialPorts.Text;
            this.controller.Connect();
            this.controller.Send();

            this.controllerConnected = true;
            this.tscSerialPorts.Enabled = false;
            this.tsbConnect.Text = "Disconnect";
            Properties.Settings.Default.ComPort = this.tscSerialPorts.Text;
            Properties.Settings.Default.Save();

            this.updateTimer.Start();
        }

        private void nudUnknown_ValueChanged(object sender, EventArgs e)
        {
            NumericUpDown nud = sender as NumericUpDown;

            if(nud==this.nudU02)
            {
                this.controller.u02 = (byte)nud.Value;
            }
            else if(nud==this.nudU06)
            {
                this.controller.u06 = (byte)nud.Value;
            }
            else if(nud==this.nudU07)
            {
                this.controller.u07 = (byte)nud.Value;
            }
        }

        private void Brake_ValueChanged(object sender, EventArgs e)
        {
            this.DoWithSuppressedEvents(() =>
            {
                int value = 0;
                bool isLeft = false, isRight = false;

                if (sender == tbLeftBrake)
                {
                    isLeft = true;
                    value = this.invertBrakeValue(tbLeftBrake.Value);
                    this.nudLeftBrake.Value = value;
                }
                else if (sender == nudLeftBrake)
                {
                    isLeft = true;
                    value = (int)nudLeftBrake.Value;
                    this.tbLeftBrake.Value = this.invertBrakeValue(value);
                }
                else if (sender == tbRightBrake)
                {
                    isRight = true;
                    value = this.invertBrakeValue(tbRightBrake.Value);
                    nudRightBrake.Value = (int)value;
                }
                else if (sender == nudRightBrake)
                {
                    isRight = true;
                    value = (int)nudRightBrake.Value;
                    this.tbRightBrake.Value = this.invertBrakeValue(value);
                }
                else if (sender == tbBothBrakes)
                {
                    isRight = isLeft = true;
                    value = tbBothBrakes.Value;
                    this.tbLeftBrake.Value = value;
                    this.tbRightBrake.Value = value;

                    value = this.invertBrakeValue(value);
                    this.nudLeftBrake.Value = value;
                    this.nudRightBrake.Value = value;
                }

                if (isRight)
                    this.controller.State.RightBrake = value;
                if (isLeft)
                    this.controller.State.LeftBrake = value;

                if (isLeft || isRight)
                    this.controller.Send();

            });
        }

    }
}
