using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Trixter.XDream.API;
using Trixter.XDream.API.Communications;
using Trixter.XDream.API.Meters;

namespace Trixter.XDream.Diagnostics.Controls
{
    public partial class Details : UserControl
    {
        private int updateInterval=100;
        private DateTimeOffset lastUpdate;
        private DataAccess dataAccess;

        public DataAccess DataAccess
        {
            get => this.dataAccess;
            set
            {
                this.dataAccess = value;
                if(value==null) 
                    UpdateControls(null, null);
            }
        }

        /// <summary>
        /// The minimum number of milliseconds between each update.
        /// </summary>
        [Browsable(true), Category(Constants.BehaviorCategory)]
        public int UpdateInterval
        {
            get => this.updateInterval;
            set { this.updateInterval = Math.Max(1000, Math.Min(0,value)); }
        }

        public Details()
        {
            InitializeComponent();
            
            this.vbActualResistance.Maximum = XDreamSerialPortClient.MaxResistance;
            this.tbResistance.Maximum = XDreamSerialPortClient.MaxResistance;

            this.EnabledChanged += Details_EnabledChanged;
        }

        private void Details_EnabledChanged(object sender, EventArgs e)
        {
            if(!this.Enabled)
            {
                UpdateControls(null, null);
            }
        }

        private void cbRawData_CheckedChanged(object sender, EventArgs e)
        {
            this.pnRawData.Visible = this.cbRawData.Checked;
        }

        private int GetResistance()
        {
            const double scale = 1d / (API.Constants.MaxBrake - API.Constants.MinBrake);
            int result = this.tbResistance.Value;
            int brake = 0;
            XDreamState lastMessage = this.DataAccess.LastMessage;

            if (lastMessage != null && this.cbApplyBrakes.Checked)
            {
                brake = (int)(0.5 + (2 * API.Constants.MaxBrake - lastMessage.LeftBrake - lastMessage.RightBrake) * scale * XDreamSerialPortClient.MaxResistance / 2);
            }

            return Math.Max(0, Math.Min(XDreamSerialPortClient.MaxResistance, result + brake));

        }

        private void UpdateResistance()
        {

            if (this.InvokeRequired)
            {
                this.Invoke(new MethodInvoker(this.UpdateResistance));
                return;
            }

            if (this.DataAccess?.XDreamMachine != null)
            {
                int actualResistance = this.GetResistance();

                this.DataAccess.XDreamMachine.Resistance = actualResistance;
            }
        }

        public void UpdateDetails()
        {
            // Adjust brake value from [MinBrake, MaxBrake] to [100, 0] for the value bar

            if (DateTimeOffset.UtcNow.Subtract(this.lastUpdate).TotalMilliseconds < this.updateInterval)
                return;

            this.lastUpdate = DateTimeOffset.UtcNow;

            XDreamMachine xdm = this.DataAccess?.XDreamMachine;
            
            if (xdm == null)
                return;

            XDreamState message = this.DataAccess.LastMessage;

            this.Enabled = message != null;
            if (!this.Enabled) return;

            this.UpdateResistance();

            UpdateControls(xdm, message);
        }

        private void UpdateControls(XDreamMachine xdm, XDreamState message)
        {
            if(xdm==null || message==null)
            {
                this.tbResistance.Value = 0;
                this.vbActualResistance.Value = 0;
                this.vbSteering.Value = 0;
                this.lbSteeringValue.Text = null;

                this.vbLeftBrake.Value = 0;
                this.lbLeftBrakeValue.Text = null;
                this.vbRightBrake.Value = 0;
                this.lbRightBrakeValue.Text = null;
                this.lbCrankPositionValue.Text = null;
                this.lbCrankTimeValue.Text = null;

                this.lbCrankSpeedValue.Text = null;
                this.lbCrankDirectionValue.Text = null;
                this.lbFlywheelTimeValue.Text = null;
                this.lbFlywheelSpeedValue.Text = null;
                this.lbHeartRateValue.Text = null;

                this.lbFlywheelRevsValue.Text = null;
                this.lbCrankRevsValue.Text = null;

                this.lbPowerValue.Text = null;
                this.lbTotalEnergyValue.Text = null;

                this.clbButtons.SelectedItems.Clear();

                return;
            }

            this.vbActualResistance.Value = xdm.Resistance;
            this.vbSteering.Value = message.Steering;
            this.lbSteeringValue.Text = message.Steering.ToString();
            
            this.vbLeftBrake.Value = AdjustBrake(message.LeftBrake);
            this.lbLeftBrakeValue.Text = message.LeftBrake.ToString();
            this.vbRightBrake.Value = AdjustBrake(message.RightBrake);
            this.lbRightBrakeValue.Text = message.RightBrake.ToString();
            this.lbCrankPositionValue.Text = message.CrankPosition.ToString();
            this.lbCrankTimeValue.Text = message.Crank.ToString();



            this.lbCrankSpeedValue.Text = xdm.CrankMeter.RPM.ToString() + " RPM";
            this.lbCrankDirectionValue.Text = $"{xdm.CrankMeter.Direction}";
            this.lbFlywheelTimeValue.Text = message?.Flywheel.ToString();
            this.lbFlywheelSpeedValue.Text = xdm.FlywheelMeter.RPM.ToString() + " RPM";
            this.lbHeartRateValue.Text = $"{message.HeartRate} BPM";

            this.lbFlywheelRevsValue.Text = xdm.TripMeter.FlywheelRevolutions.ToString("0.0");
            this.lbCrankRevsValue.Text = xdm.TripMeter.CrankRevolutions.ToString("0.0");

            this.lbPowerValue.Text = xdm.PowerMeter.Power + " W";

            var energy = (double)xdm.TripMeter.Energy * 0.001;
           

            this.lbTotalEnergyValue.Text = energy.ToString("0.00 kJ");

            this.clbButtons.SetItemChecked(0, message.FrontGearUp);
            this.clbButtons.SetItemChecked(1, message.FrontGearDown);
            this.clbButtons.SetItemChecked(2, message.BackGearUp);
            this.clbButtons.SetItemChecked(3, message.BackGearDown);
            this.clbButtons.SetItemChecked(4, message.UpArrow);
            this.clbButtons.SetItemChecked(5, message.DownArrow);
            this.clbButtons.SetItemChecked(6, message.LeftArrow);
            this.clbButtons.SetItemChecked(7, message.RightArrow);
            this.clbButtons.SetItemChecked(8, message.Red);
            this.clbButtons.SetItemChecked(9, message.Green);
            this.clbButtons.SetItemChecked(10, message.Blue);
            this.clbButtons.SetItemChecked(11, message.Seated);

            int AdjustBrake(int input)
            {
                const int brakeRange = API.Constants.MaxBrake - API.Constants.MinBrake;
                const double scale = 100.0 / brakeRange;

                // Subtract min value to change range from [MinBrake, MaxBrake] to [0, MaxBrake - MinBrake]
                var newValue = brakeRange - input + API.Constants.MinBrake;

                return (int)(Math.Max(0, Math.Min(newValue, brakeRange)) * scale+0.5);
            }
        }

        private void tbResistance_ValueChanged(object sender, EventArgs e)
        {
            this.UpdateResistance();

        }
    }
}
