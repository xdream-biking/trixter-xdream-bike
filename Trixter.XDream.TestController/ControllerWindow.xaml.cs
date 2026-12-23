using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Trixter.XDream.API;
using Trixter.XDream.API.Communications;
using Trixter.XDream.API.Meters;
using Trixter.XDream.TestController.Controls;

namespace Trixter.XDream.TestController
{
    public partial class ControllerWindow : Window
    {
        private Controller controller;
        private XDreamFanSerialPortClient fanClient;
        private readonly DispatcherTimer fanRequestsPerSecondTimer;
        private readonly object fanPacketSamplesSync = new object();
        private readonly Queue<DateTimeOffset> fanPacketSamples = new Queue<DateTimeOffset>();
        private readonly System.Timers.Timer updateTimer;
        private bool suppressEvents;
        private bool controllerConnected;
        private bool fanConnected;
        private DateTimeOffset lastCrankPositionUpdate = DateTimeOffset.MinValue;

        private const int MaxBrake = Constants.MaxBrake;
        private const int MinBrake = Constants.MinBrake;
        private const int MaxCrankRPM = 300;
        private const int MaxFlywheelRPM = Controller.GearRatio * MaxCrankRPM;
        private readonly Func<int, int> invertBrakeValue = value => MaxBrake - value + MinBrake;

        public ControllerWindow()
        {
            InitializeComponent();

            SetButtonFlags();
            ConfigureNumericInputs();
            controller = new Controller();
            fanClient = new XDreamFanSerialPortClient();
            fanClient.StateUpdated += FanClient_StateUpdated;
            controller.ResistanceChanged += Controller_ResistanceChanged;
            controller.CrankPositionChanged += Controller_CrankPositionChanged;

            ConfigureEvents();
            PopulateComPortBox();
            PopulateFanComPortBox();
            SetFanConnectionState(false);

            fanRequestsPerSecondTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            fanRequestsPerSecondTimer.Tick += FanRequestsPerSecondTimer_Tick;
            fanRequestsPerSecondTimer.Start();

            updateTimer = new System.Timers.Timer(1000) { AutoReset = true };
            updateTimer.Elapsed += (sender, args) => Dispatcher.BeginInvoke(new Action(() =>
                lbRequestsPerSecond.Text = controller.ResistanceRequestsPerSecond.ToString("N1")));

            Closed += ControllerWindow_Closed;
        }

        private void SetButtonFlags()
        {
            bnLeft.Tag = XDreamControllerButtons.LeftArrow;
            bnRight.Tag = XDreamControllerButtons.RightArrow;
            bnUp.Tag = XDreamControllerButtons.UpArrow;
            bnDown.Tag = XDreamControllerButtons.DownArrow;
            bnLeftGearDown.Tag = XDreamControllerButtons.FrontGearDown;
            bnLeftGearUp.Tag = XDreamControllerButtons.FrontGearUp;
            bnRightGearUp.Tag = XDreamControllerButtons.BackGearUp;
            bnRightGearDown.Tag = XDreamControllerButtons.BackGearDown;
            bnRed.Tag = XDreamControllerButtons.Red;
            bnBlue.Tag = XDreamControllerButtons.Blue;
            bnGreen.Tag = XDreamControllerButtons.Green;

            foreach (Button button in new[] { bnLeft, bnRight, bnUp, bnDown, bnLeftGearDown, bnLeftGearUp,
                bnRightGearUp, bnRightGearDown, bnRed, bnBlue, bnGreen })
            {
                button.PreviewMouseDown += Button_Pressed;
                button.PreviewMouseUp += Button_Released;
                button.PreviewKeyDown += Button_KeyDown;
                button.PreviewKeyUp += Button_KeyUp;
            }
        }

        private void ConfigureNumericInputs()
        {
            DoWithSuppressedEvents(() =>
            {
                nudLeftBrake.Maximum = MaxBrake;
                nudLeftBrake.Minimum = MinBrake;
                nudRightBrake.Maximum = MaxBrake;
                nudRightBrake.Minimum = MinBrake;
                nudLeftBrake.Value = MaxBrake;
                nudRightBrake.Value = MaxBrake;
                tbLeftBrake.Value = MinBrake;
                tbRightBrake.Value = MinBrake;
                tbBothBrakes.Minimum = MinBrake;
                tbBothBrakes.Maximum = MaxBrake;
                tbBothBrakes.Value = MinBrake;

                tbSteering.Minimum = Constants.MinSteering;
                tbSteering.Maximum = Constants.MaxSteering;
                tbSteering.Value = Constants.MidSteering;

                nudHeartRate.Minimum = Constants.MinHeartRate;
                nudHeartRate.Maximum = Constants.MaxHeartRate;

                nudFlywheelRevTime.Maximum = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(0);
                nudFlywheelRevTime.Minimum = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(MaxFlywheelRPM);
                nudFlywheelRevTime.Value = nudFlywheelRevTime.Maximum;
                nudRPM.Minimum = 0;
                nudRPM.Maximum = MaxFlywheelRPM;
                tbFlywheelSpeed.Maximum = MaxFlywheelRPM;

                nudCrankRPM.Minimum = 0;
                nudCrankRPM.Maximum = MaxCrankRPM;
                tbCrankSpeed.Maximum = MaxCrankRPM;
                nudCrankRevTime.Maximum = 65534;
                nudCrankRevTime.Minimum = MappedCrankMeter.DefaultMappingRpmToRaw(MaxCrankRPM);
                nudCrankRevTime.Value = nudCrankRevTime.Maximum;
                nudCrankPosition.Minimum = 1;
                nudCrankPosition.Maximum = 60;

                nudU02.Minimum = nudU06.Minimum = nudU07.Minimum = 0;
                nudU02.Maximum = nudU06.Maximum = nudU07.Maximum = 255;
                nudU02.Value = 128;
                nudU06.Value = 255;
                nudU07.Value = 255;
            });
        }

        private void ConfigureEvents()
        {
            bikeConnectButton.Click += BikeConnectButton_Click;
            gamePadButton.Click += GamePadButton_Click;
            bnFanConnectionToggle.Click += FanConnectionToggle_Click;
            cbFanSerialPort.SelectionChanged += FanSerialPort_SelectionChanged;
            cbSeated.Checked += Seated_Changed;
            cbSeated.Unchecked += Seated_Changed;
            cbUnknownsEnabled.Unchecked += UnknownsEnabled_Unchecked;

            tbSteering.ValueChanged += Steering_ValueChanged;
            tbSteering.PreviewMouseUp += Steering_MouseUp;
            tbLeftBrake.ValueChanged += Brake_ValueChanged;
            tbRightBrake.ValueChanged += Brake_ValueChanged;
            tbBothBrakes.ValueChanged += Brake_ValueChanged;
            tbLeftBrake.PreviewMouseUp += Brake_MouseUp;
            tbRightBrake.PreviewMouseUp += Brake_MouseUp;
            tbBothBrakes.PreviewMouseUp += Brake_MouseUp;

            nudLeftBrake.ValueChanged += Brake_ValueChanged;
            nudRightBrake.ValueChanged += Brake_ValueChanged;
            nudHeartRate.ValueChanged += HeartRate_ValueChanged;
            nudFlywheelRevTime.ValueChanged += FlywheelRevTime_ValueChanged;
            nudRPM.ValueChanged += FlywheelSpeed_ValueChanged;
            tbFlywheelSpeed.ValueChanged += FlywheelSpeed_ValueChanged;
            nudCrankRPM.ValueChanged += CrankSpeed_ValueChanged;
            tbCrankSpeed.ValueChanged += CrankSpeed_ValueChanged;
            nudU02.ValueChanged += Unknown_ValueChanged;
            nudU06.ValueChanged += Unknown_ValueChanged;
            nudU07.ValueChanged += Unknown_ValueChanged;
        }

        private void PopulateComPortBox()
        {
            string[] ports = SerialPort.GetPortNames().OrderBy(port => port).ToArray();
            bikePortCombo.ItemsSource = ports;
            bikePortCombo.Text = Properties.Settings.Default.ComPort;
        }

        private void PopulateFanComPortBox()
        {
            string[] ports = SerialPort.GetPortNames().OrderBy(port => port).ToArray();
            cbFanSerialPort.ItemsSource = ports;
            string savedPort = Properties.Settings.Default.FanComPort;
            if (ports.Contains(savedPort))
                cbFanSerialPort.SelectedItem = savedPort;
        }

        private void SetFanConnectionState(bool connected)
        {
            fanConnected = connected;
            cbFanSerialPort.IsEnabled = !connected;
            bnFanConnectionToggle.Content = connected ? "Disconnect" : "Connect";
            bnFanConnectionToggle.IsEnabled = connected || cbFanSerialPort.SelectedIndex >= 0;
        }

        private void FanClient_StateUpdated(XDreamFanClient sender, XDreamFanState state)
        {
            lock (fanPacketSamplesSync)
                fanPacketSamples.Enqueue(DateTimeOffset.UtcNow);

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsVisible)
                    return;
                lbFanVoltageValue.Text = sender.FanVoltage.ToString();
            }));
        }

        private void FanRequestsPerSecondTimer_Tick(object sender, EventArgs e)
        {
            DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-1);
            int requestsPerSecond;
            lock (fanPacketSamplesSync)
            {
                while (fanPacketSamples.Count > 0 && fanPacketSamples.Peek() <= cutoff)
                    fanPacketSamples.Dequeue();
                requestsPerSecond = fanPacketSamples.Count;
            }

            lbFanVoltageValue.Text = fanClient.FanVoltage.ToString();
            lbFanRequestsPerSecondValue.Text = requestsPerSecond.ToString("N1");
        }

        private void ControllerWindow_Closed(object sender, EventArgs e)
        {
            fanRequestsPerSecondTimer.Stop();
            updateTimer.Stop();
            updateTimer.Dispose();
            fanClient.StateUpdated -= FanClient_StateUpdated;
            fanClient.Dispose();
            if (controllerConnected)
                controller.Disconnect();
        }

        private void BikeConnectButton_Click(object sender, RoutedEventArgs e)
        {
            if (controllerConnected)
            {
                controller.Disconnect();
                controllerConnected = false;
                bikePortCombo.IsEnabled = true;
                bikeConnectButton.Content = "Connect";
                updateTimer.Stop();
                return;
            }

            controller.COMPort = bikePortCombo.Text;
            controller.Connect();
            controller.Send();
            controllerConnected = true;
            bikePortCombo.IsEnabled = false;
            bikeConnectButton.Content = "Disconnect";
            Properties.Settings.Default.ComPort = bikePortCombo.Text;
            Properties.Settings.Default.Save();
            updateTimer.Start();
        }

        private void FanConnectionToggle_Click(object sender, RoutedEventArgs e)
        {
            if (fanConnected)
            {
                fanClient.Disconnect();
                SetFanConnectionState(false);
            }
            else
            {
                fanClient.Connect(cbFanSerialPort.SelectedItem.ToString());
                SetFanConnectionState(true);
                Properties.Settings.Default.FanComPort = cbFanSerialPort.SelectedItem.ToString();
                Properties.Settings.Default.Save();
            }
        }

        private void FanSerialPort_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SetFanConnectionState(fanConnected);
        }

        private void GamePadButton_Click(object sender, RoutedEventArgs e)
        {
            controller.ResistanceChanged -= Controller_ResistanceChanged;
            controller.CrankPositionChanged -= Controller_CrankPositionChanged;
            try
            {
                var gamePad = new GamePadWindow { Controller = controller, Owner = this };
                gamePad.ShowDialog();
            }
            finally
            {
                controller.ResistanceChanged += Controller_ResistanceChanged;
                controller.CrankPositionChanged += Controller_CrankPositionChanged;
            }
        }

        private void DoWithSuppressedEvents(Action action)
        {
            if (action == null)
                throw new ArgumentNullException(nameof(action));
            if (suppressEvents)
                return;

            try
            {
                suppressEvents = true;
                action();
            }
            finally
            {
                suppressEvents = false;
            }
        }

        private void Controller_ResistanceChanged(Controller sender)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                int resistance = controller.Resistance;
                lbResistanceValue.Text = resistance.ToString();
                resistanceBar.Value = resistance;
            }));
        }

        private void Seated_Changed(object sender, RoutedEventArgs e)
        {
            if (suppressEvents)
                return;
            controller.State.Seated = cbSeated.IsChecked == true;
            controller.Send();
        }

        private void Steering_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (suppressEvents)
                return;
            controller.State.Steering = (int)tbSteering.Value;
            controller.Send();
        }

        private void Steering_MouseUp(object sender, MouseButtonEventArgs e)
        {
            tbSteering.Value = Constants.MidSteering;
        }

        private void Button_Pressed(object sender, MouseButtonEventArgs e)
        {
            Button button = sender as Button;
            if (button != null)
            {
                controller.State.Buttons |= (XDreamControllerButtons)button.Tag;
                controller.Send();
                button.CaptureMouse();
            }
        }

        private void Button_Released(object sender, MouseButtonEventArgs e)
        {
            Button button = sender as Button;
            if (button != null)
            {
                controller.State.Buttons &= ~(XDreamControllerButtons)button.Tag;
                controller.Send();
                if (button.IsMouseCaptured)
                    button.ReleaseMouseCapture();
            }
        }

        private void Button_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                Button button = (Button)sender;
                controller.State.Buttons |= (XDreamControllerButtons)button.Tag;
                controller.Send();
                e.Handled = true;
            }
        }

        private void Button_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                Button button = (Button)sender;
                controller.State.Buttons &= ~(XDreamControllerButtons)button.Tag;
                controller.Send();
                e.Handled = true;
            }
        }

        private void CrankSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (suppressEvents)
                return;

            DoWithSuppressedEvents(() =>
            {
                int rpm = sender == tbCrankSpeed ? (int)tbCrankSpeed.Value : (int)nudCrankRPM.Value;
                nudCrankRPM.Value = rpm;
                tbCrankSpeed.Value = rpm;
                nudCrankRevTime.Value = MappedCrankMeter.DefaultMappingRpmToRaw(rpm);
                controller.CrankRPM = rpm;
                if (cbConnectCrank.IsChecked == true)
                    UpdateFlywheelSpeedFromCrank(rpm);
            });
        }

        private void CrankSpeed_ValueChanged(object sender, EventArgs e)
        {
            if (suppressEvents)
                return;

            DoWithSuppressedEvents(() =>
            {
                int rpm = sender == tbCrankSpeed ? (int)tbCrankSpeed.Value : (int)nudCrankRPM.Value;
                nudCrankRPM.Value = rpm;
                tbCrankSpeed.Value = rpm;
                nudCrankRevTime.Value = MappedCrankMeter.DefaultMappingRpmToRaw(rpm);
                controller.CrankRPM = rpm;
                if (cbConnectCrank.IsChecked == true)
                    UpdateFlywheelSpeedFromCrank(rpm);
            });
        }

        private void Controller_CrankPositionChanged(Controller sender, int delta)
        {
            if ((DateTimeOffset.Now - lastCrankPositionUpdate).TotalMilliseconds < 10)
                return;
            lastCrankPositionUpdate = DateTimeOffset.Now;
            Dispatcher.BeginInvoke(new Action(() => nudCrankPosition.Value = controller.State.CrankPosition));
        }

        private void UpdateFlywheelSpeedFromCrank(int crankRpm)
        {
            int rpm = Math.Min(MaxFlywheelRPM, Controller.GearRatio * crankRpm);
            tbFlywheelSpeed.Value = rpm;
            nudRPM.Value = rpm;
            int flywheelTime = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(rpm);
            nudFlywheelRevTime.Value = flywheelTime;
            controller.State.Flywheel = flywheelTime;
            controller.Send();
        }

        private void FlywheelSpeed_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (suppressEvents)
                return;

            DoWithSuppressedEvents(() =>
            {
                int rpm = sender == tbFlywheelSpeed ? (int)tbFlywheelSpeed.Value : (int)nudRPM.Value;
                nudRPM.Value = rpm;
                tbFlywheelSpeed.Value = rpm;
                int flywheelTime = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(rpm);
                nudFlywheelRevTime.Value = flywheelTime;
                controller.State.Flywheel = flywheelTime;
                controller.Send();
            });
        }

        private void FlywheelSpeed_ValueChanged(object sender, EventArgs e)
        {
            if (suppressEvents)
                return;

            DoWithSuppressedEvents(() =>
            {
                int rpm = sender == tbFlywheelSpeed ? (int)tbFlywheelSpeed.Value : (int)nudRPM.Value;
                nudRPM.Value = rpm;
                tbFlywheelSpeed.Value = rpm;
                int flywheelTime = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(rpm);
                nudFlywheelRevTime.Value = flywheelTime;
                controller.State.Flywheel = flywheelTime;
                controller.Send();
            });
        }

        private void FlywheelRevTime_ValueChanged(object sender, EventArgs e)
        {
            if (suppressEvents)
                return;
            DoWithSuppressedEvents(() =>
            {
                int flywheelTime = (int)nudFlywheelRevTime.Value;
                controller.State.Flywheel = flywheelTime;
                int rpm = MappedFlywheelMeter.DefaultFlywheelRawToRpm(flywheelTime);
                tbFlywheelSpeed.Value = rpm;
                nudRPM.Value = rpm;
                controller.Send();
            });
        }

        private void HeartRate_ValueChanged(object sender, EventArgs e)
        {
            if (suppressEvents)
                return;
            controller.State.HeartRate = (int)nudHeartRate.Value;
            controller.Send();
        }

        private void Brake_MouseUp(object sender, MouseButtonEventArgs e)
        {
            ((Slider)sender).Value = invertBrakeValue(MaxBrake);
        }

        private void Unknown_ValueChanged(object sender, EventArgs e)
        {
            NumericUpDown numeric = (NumericUpDown)sender;
            if (numeric == nudU02)
                controller.u02 = (byte)numeric.Value;
            else if (numeric == nudU06)
                controller.u06 = (byte)numeric.Value;
            else if (numeric == nudU07)
                controller.u07 = (byte)numeric.Value;
        }

        private void UnknownsEnabled_Unchecked(object sender, RoutedEventArgs e)
        {
            nudU02.Value = 128;
            nudU06.Value = 255;
            nudU07.Value = 255;
        }

        private void Brake_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (suppressEvents)
                return;

            DoWithSuppressedEvents(() =>
            {
                int value;
                bool isLeft = false;
                bool isRight = false;
                if (sender == tbLeftBrake)
                {
                    isLeft = true;
                    value = invertBrakeValue((int)tbLeftBrake.Value);
                    nudLeftBrake.Value = value;
                }
                else if (sender == nudLeftBrake)
                {
                    isLeft = true;
                    value = (int)nudLeftBrake.Value;
                    tbLeftBrake.Value = invertBrakeValue(value);
                }
                else if (sender == tbRightBrake)
                {
                    isRight = true;
                    value = invertBrakeValue((int)tbRightBrake.Value);
                    nudRightBrake.Value = value;
                }
                else if (sender == nudRightBrake)
                {
                    isRight = true;
                    value = (int)nudRightBrake.Value;
                    tbRightBrake.Value = invertBrakeValue(value);
                }
                else
                {
                    isLeft = isRight = true;
                    value = (int)tbBothBrakes.Value;
                    tbLeftBrake.Value = tbRightBrake.Value = value;
                    value = invertBrakeValue(value);
                    nudLeftBrake.Value = nudRightBrake.Value = value;
                }

                if (isRight)
                    controller.State.RightBrake = value;
                if (isLeft)
                    controller.State.LeftBrake = value;
                if (isLeft || isRight)
                    controller.Send();
            });
        }

        private void Brake_ValueChanged(object sender, EventArgs e)
        {
            if (suppressEvents)
                return;

            DoWithSuppressedEvents(() =>
            {
                int value;
                bool isLeft = false;
                bool isRight = false;
                if (sender == nudLeftBrake)
                {
                    isLeft = true;
                    value = (int)nudLeftBrake.Value;
                    tbLeftBrake.Value = invertBrakeValue(value);
                }
                else
                {
                    isRight = true;
                    value = (int)nudRightBrake.Value;
                    tbRightBrake.Value = invertBrakeValue(value);
                }
                if (isRight)
                    controller.State.RightBrake = value;
                if (isLeft)
                    controller.State.LeftBrake = value;
                controller.Send();
            });
        }
    }
}
