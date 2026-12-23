using System;
using System.Collections.ObjectModel;
using System.IO.Ports;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Trixter.XDream.API;
using Trixter.XDream.API.Communications;
using Trixter.XDream.API.Meters;

namespace Trixter.XDream.TestController
{
    internal sealed class ControllerWindowViewModel : ViewModelBase, IDisposable
    {
        private const int MaxBrake = Constants.MaxBrake;
        private const int MinBrake = Constants.MinBrake;
        private const int MaxCrankRPM = 300;
        private const int MaxFlywheelRPM = Controller.GearRatio * MaxCrankRPM;
        private readonly Controller controller;
        private readonly XDreamFanSerialPortClient fanClient;
        private readonly DispatcherTimer updateTimer;
        private readonly DispatcherTimer fanRequestsTimer;
        private readonly Dispatcher dispatcher;
        private readonly object fanSamplesSync = new object();
        private readonly System.Collections.Generic.Queue<DateTimeOffset> fanPacketSamples = new System.Collections.Generic.Queue<DateTimeOffset>();
        private bool updatingValues;
        private bool controllerConnected;
        private bool fanConnected;
        private string bikePort;
        private string fanPort;
        private string connectButtonText = "Connect";
        private string fanConnectButtonText = "Connect";
        private bool bikePortEnabled = true;
        private bool fanPortEnabled = true;
        private bool fanConnectEnabled;
        private bool seated;
        private bool connectCrank = true;
        private bool unknownsEnabled;
        private double steering = Constants.MidSteering;
        private double leftBrakeSlider = MinBrake;
        private double rightBrakeSlider = MinBrake;
        private double bothBrakesSlider = MinBrake;
        private byte leftBrake = MaxBrake;
        private byte rightBrake = MaxBrake;
        private byte heartRate = Constants.MinHeartRate;
        private int crankRPM;
        private int crankRevTime = 65534;
        private int crankPosition = 1;
        private int flywheelRPM;
        private int flywheelRevTime;
        private byte unknown02 = 128;
        private byte unknown06 = 255;
        private byte unknown07 = 255;
        private int resistance;
        private string resistanceRequestsPerSecond = "0.0";
        private string fanVoltage = "0";
        private string fanRequestsPerSecond = "0.0";
        private DateTimeOffset lastCrankPositionUpdate = DateTimeOffset.MinValue;

        public ObservableCollection<string> BikePorts { get; } = new ObservableCollection<string>();
        public ObservableCollection<string> FanPorts { get; } = new ObservableCollection<string>();
        public ICommand ToggleBikeConnectionCommand { get; }
        public ICommand ToggleFanConnectionCommand { get; }
        public ICommand OpenGamePadCommand { get; }
        public event Action<Controller> GamePadRequested;

        public ControllerWindowViewModel()
        {
            dispatcher = Application.Current.Dispatcher;
            controller = new Controller();
            fanClient = new XDreamFanSerialPortClient();
            controller.ResistanceChanged += Controller_ResistanceChanged;
            controller.CrankPositionChanged += Controller_CrankPositionChanged;
            fanClient.StateUpdated += FanClient_StateUpdated;

            ToggleBikeConnectionCommand = new RelayCommand(ToggleBikeConnection);
            ToggleFanConnectionCommand = new RelayCommand(ToggleFanConnection, () => fanConnectEnabled);
            OpenGamePadCommand = new RelayCommand(() => GamePadRequested?.Invoke(controller));

            foreach (string port in SerialPort.GetPortNames().OrderBy(port => port))
            {
                BikePorts.Add(port);
                FanPorts.Add(port);
            }
            BikePort = Properties.Settings.Default.ComPort;
            string savedFanPort = Properties.Settings.Default.FanComPort;
            if (FanPorts.Contains(savedFanPort))
                FanPort = savedFanPort;

            controller.State.Flywheel = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(0);
            crankRevTime = MappedCrankMeter.DefaultMappingRpmToRaw(0);
            flywheelRevTime = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(0);
            OnPropertyChanged(nameof(CrankRevTime));
            OnPropertyChanged(nameof(FlywheelRevTime));
            fanRequestsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            fanRequestsTimer.Tick += FanRequestsTimer_Tick;
            fanRequestsTimer.Start();
            updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            updateTimer.Tick += UpdateTimer_Tick;
        }

        public string BikePort { get => bikePort; set => SetProperty(ref bikePort, value); }
        public string FanPort
        {
            get => fanPort;
            set
            {
                if (!SetProperty(ref fanPort, value)) return;
                UpdateFanConnectionCanExecute();
            }
        }
        public string ConnectButtonText { get => connectButtonText; private set => SetProperty(ref connectButtonText, value); }
        public string FanConnectButtonText { get => fanConnectButtonText; private set => SetProperty(ref fanConnectButtonText, value); }
        public bool BikePortEnabled { get => bikePortEnabled; private set => SetProperty(ref bikePortEnabled, value); }
        public bool FanPortEnabled { get => fanPortEnabled; private set => SetProperty(ref fanPortEnabled, value); }
        public bool FanConnectEnabled { get => fanConnectEnabled; private set { if (SetProperty(ref fanConnectEnabled, value)) ((RelayCommand)ToggleFanConnectionCommand).RaiseCanExecuteChanged(); } }
        public bool Seated
        {
            get => seated;
            set
            {
                if (!SetProperty(ref seated, value)) return;
                controller.State.Seated = value;
                controller.Send();
            }
        }
        public bool ConnectCrank { get => connectCrank; set => SetProperty(ref connectCrank, value); }
        public bool UnknownsEnabled
        {
            get => unknownsEnabled;
            set
            {
                if (!SetProperty(ref unknownsEnabled, value)) return;
                if (!value)
                {
                    Unknown02 = 128;
                    Unknown06 = 255;
                    Unknown07 = 255;
                }
            }
        }
        public double Steering
        {
            get => steering;
            set
            {
                if (!SetProperty(ref steering, value) || updatingValues) return;
                controller.State.Steering = (int)value;
                controller.Send();
            }
        }
        public double LeftBrakeSlider { get => leftBrakeSlider; set { if (updatingValues) { SetProperty(ref leftBrakeSlider, value); return; } SetBrakeSlider(true, value); } }
        public double RightBrakeSlider { get => rightBrakeSlider; set { if (updatingValues) { SetProperty(ref rightBrakeSlider, value); return; } SetBrakeSlider(false, value); } }
        public double BothBrakesSlider { get => bothBrakesSlider; set { if (updatingValues) { SetProperty(ref bothBrakesSlider, value); return; } SetBothBrakes(value); } }
        public byte LeftBrake { get => leftBrake; set { if (updatingValues) { SetProperty(ref leftBrake, value); return; } SetBrakeValue(true, value); } }
        public byte RightBrake { get => rightBrake; set { if (updatingValues) { SetProperty(ref rightBrake, value); return; } SetBrakeValue(false, value); } }
        public byte HeartRate
        {
            get => heartRate;
            set
            {
                if (!SetProperty(ref heartRate, value) || updatingValues) return;
                controller.State.HeartRate = value;
                controller.Send();
            }
        }
        public int CrankRPM
        {
            get => crankRPM;
            set
            {
                int bounded = (int)Math.Max(0, Math.Min(MaxCrankRPM, value));
                if (!SetProperty(ref crankRPM, bounded) || updatingValues) return;
                updatingValues = true;
                try
                {
                    SetProperty(ref crankRevTime, MappedCrankMeter.DefaultMappingRpmToRaw(bounded), nameof(CrankRevTime));
                    controller.CrankRPM = bounded;
                    if (ConnectCrank)
                        SetFlywheelRPM((int)Math.Min(MaxFlywheelRPM, Controller.GearRatio * bounded));
                }
                finally { updatingValues = false; }
            }
        }
        public int CrankRevTime
        {
            get => crankRevTime;
            set
            {
                int bounded = (int)Math.Max(0, Math.Min(65534, value));
                if (!SetProperty(ref crankRevTime, bounded) || updatingValues) return;
                CrankRPM = MappedCrankMeter.DefaultMappingRawToRpm(bounded);
            }
        }
        public int CrankPosition { get => crankPosition; private set => SetProperty(ref crankPosition, value); }
        public int FlywheelRPM
        {
            get => flywheelRPM;
            set
            {
                int bounded = (int)Math.Max(0, Math.Min(MaxFlywheelRPM, value));
                if (!SetProperty(ref flywheelRPM, bounded) || updatingValues) return;
                updatingValues = true;
                try
                {
                    SetFlywheelRPM(bounded);
                }
                finally { updatingValues = false; }
            }
        }
        public int FlywheelRevTime
        {
            get => flywheelRevTime;
            set
            {
                int bounded = (int)Math.Max(0, Math.Min(65534, value));
                if (!SetProperty(ref flywheelRevTime, bounded) || updatingValues) return;
                FlywheelRPM = MappedFlywheelMeter.DefaultFlywheelRawToRpm(bounded);
            }
        }
        public byte Unknown02 { get => unknown02; set { if (SetProperty(ref unknown02, value)) controller.u02 = value; } }
        public byte Unknown06 { get => unknown06; set { if (SetProperty(ref unknown06, value)) controller.u06 = value; } }
        public byte Unknown07 { get => unknown07; set { if (SetProperty(ref unknown07, value)) controller.u07 = value; } }
        public int Resistance { get => resistance; private set => SetProperty(ref resistance, value); }
        public string ResistanceRequestsPerSecond { get => resistanceRequestsPerSecond; private set => SetProperty(ref resistanceRequestsPerSecond, value); }
        public string FanVoltage { get => fanVoltage; private set => SetProperty(ref fanVoltage, value); }
        public string FanRequestsPerSecond { get => fanRequestsPerSecond; private set => SetProperty(ref fanRequestsPerSecond, value); }

        public void SetButtonState(XDreamControllerButtons button, bool pressed)
        {
            if (pressed) controller.State.Buttons |= button;
            else controller.State.Buttons &= ~button;
            controller.Send();
        }

        public void ResetSteering() => Steering = Constants.MidSteering;

        public void ReleaseBrakeSlider(bool left, bool right, bool both = false)
        {
            double neutral = MaxBrake - MaxBrake + MinBrake;
            if (both)
            {
                BothBrakesSlider = neutral;
                LeftBrakeSlider = neutral;
                RightBrakeSlider = neutral;
            }
            else
            {
                if (left) LeftBrakeSlider = neutral;
                if (right) RightBrakeSlider = neutral;
            }
        }

        private void SetFlywheelRPM(int rpm)
        {
            int bounded = Math.Max(0, Math.Min(MaxFlywheelRPM, rpm));
            SetProperty(ref flywheelRPM, bounded, nameof(FlywheelRPM));
            int raw = MappedFlywheelMeter.DefaultFlywheelRpmToRaw(bounded);
            SetProperty(ref flywheelRevTime, raw, nameof(FlywheelRevTime));
            controller.State.Flywheel = raw;
            controller.Send();
        }

        private void SetBrakeSlider(bool left, double sliderValue)
        {
            updatingValues = true;
            try
            {
                int value = MaxBrake - (int)sliderValue + MinBrake;
                if (left) { SetProperty(ref leftBrakeSlider, sliderValue, nameof(LeftBrakeSlider)); SetProperty(ref leftBrake, (byte)value, nameof(LeftBrake)); controller.State.LeftBrake = value; }
                else { SetProperty(ref rightBrakeSlider, sliderValue, nameof(RightBrakeSlider)); SetProperty(ref rightBrake, (byte)value, nameof(RightBrake)); controller.State.RightBrake = value; }
                controller.Send();
            }
            finally { updatingValues = false; }
        }

        private void SetBrakeValue(bool left, byte brakeValue)
        {
            int value = Math.Max(MinBrake, Math.Min(MaxBrake, (int)brakeValue));
            updatingValues = true;
            try
            {
                if (left) { SetProperty(ref leftBrake, (byte)value, nameof(LeftBrake)); SetProperty(ref leftBrakeSlider, (double)(MaxBrake - value + MinBrake), nameof(LeftBrakeSlider)); controller.State.LeftBrake = value; }
                else { SetProperty(ref rightBrake, (byte)value, nameof(RightBrake)); SetProperty(ref rightBrakeSlider, (double)(MaxBrake - value + MinBrake), nameof(RightBrakeSlider)); controller.State.RightBrake = value; }
                controller.Send();
            }
            finally { updatingValues = false; }
        }

        private void SetBothBrakes(double sliderValue)
        {
            int value = (int)sliderValue;
            updatingValues = true;
            try
            {
                SetProperty(ref bothBrakesSlider, sliderValue, nameof(BothBrakesSlider));
                SetProperty(ref leftBrakeSlider, sliderValue, nameof(LeftBrakeSlider));
                SetProperty(ref rightBrakeSlider, sliderValue, nameof(RightBrakeSlider));
                int brakeValue = MaxBrake - value + MinBrake;
                SetProperty(ref leftBrake, (byte)brakeValue, nameof(LeftBrake));
                SetProperty(ref rightBrake, (byte)brakeValue, nameof(RightBrake));
                controller.State.LeftBrake = controller.State.RightBrake = brakeValue;
                controller.Send();
            }
            finally { updatingValues = false; }
        }

        private void ToggleBikeConnection()
        {
            if (controllerConnected)
            {
                controller.Disconnect();
                controllerConnected = false;
                BikePortEnabled = true;
                ConnectButtonText = "Connect";
                updateTimer.Stop();
                return;
            }
            controller.COMPort = BikePort;
            controller.Connect();
            controller.Send();
            controllerConnected = true;
            BikePortEnabled = false;
            ConnectButtonText = "Disconnect";
            Properties.Settings.Default.ComPort = BikePort;
            Properties.Settings.Default.Save();
            updateTimer.Start();
        }

        private void ToggleFanConnection()
        {
            if (fanConnected)
            {
                fanClient.Disconnect();
                fanConnected = false;
                FanPortEnabled = true;
                FanConnectButtonText = "Connect";
            }
            else
            {
                fanClient.Connect(FanPort);
                fanConnected = true;
                FanPortEnabled = false;
                FanConnectButtonText = "Disconnect";
                Properties.Settings.Default.FanComPort = FanPort;
                Properties.Settings.Default.Save();
            }
            UpdateFanConnectionCanExecute();
        }

        private void UpdateFanConnectionCanExecute() => FanConnectEnabled = fanConnected || !string.IsNullOrWhiteSpace(FanPort);

        private void Controller_ResistanceChanged(Controller sender)
        {
            dispatcher.BeginInvoke(new Action(() => Resistance = controller.Resistance));
        }

        private void Controller_CrankPositionChanged(Controller sender, int delta)
        {
            if ((DateTimeOffset.Now - lastCrankPositionUpdate).TotalMilliseconds < 10) return;
            lastCrankPositionUpdate = DateTimeOffset.Now;
            dispatcher.BeginInvoke(new Action(() => CrankPosition = controller.State.CrankPosition));
        }

        private void FanClient_StateUpdated(XDreamFanClient sender, XDreamFanState state)
        {
            lock (fanSamplesSync) fanPacketSamples.Enqueue(DateTimeOffset.UtcNow);
            dispatcher.BeginInvoke(new Action(() => FanVoltage = sender.FanVoltage.ToString()));
        }

        private void FanRequestsTimer_Tick(object sender, EventArgs e)
        {
            DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-1);
            int count;
            lock (fanSamplesSync)
            {
                while (fanPacketSamples.Count > 0 && fanPacketSamples.Peek() <= cutoff) fanPacketSamples.Dequeue();
                count = fanPacketSamples.Count;
            }
            FanVoltage = fanClient.FanVoltage.ToString();
            FanRequestsPerSecond = count.ToString("N1");
        }

        private void UpdateTimer_Tick(object sender, EventArgs e) => ResistanceRequestsPerSecond = controller.ResistanceRequestsPerSecond.ToString("N1");

        public void Dispose()
        {
            fanRequestsTimer.Stop();
            updateTimer.Stop();
            controller.ResistanceChanged -= Controller_ResistanceChanged;
            controller.CrankPositionChanged -= Controller_CrankPositionChanged;
            fanClient.StateUpdated -= FanClient_StateUpdated;
            fanClient.Dispose();
            if (controllerConnected) controller.Disconnect();
        }
    }
}
