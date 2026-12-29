using System;
using System.Collections.ObjectModel;
using System.IO.Ports;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using Trixter.XDream.API;
using Trixter.XDream.API.Communications;
using Trixter.XDream.API.Crank;
using Trixter.XDream.Diagnostics.Properties;
using Trixter.XDream.Diagnostics.Update;
using UpdateCheckState = Trixter.XDream.Diagnostics.Update.UpdateState;

namespace Trixter.XDream.Diagnostics.ViewModels
{
    internal sealed class DiagnosticsViewModel : ViewModelBase
    {
        private readonly DataAccess dataAccess;
        private readonly UpdateManager updateManager;
        private readonly Dispatcher dispatcher;
        private readonly DispatcherTimer crankTimer;
        private readonly ObservableCollection<string> ports = new ObservableCollection<string>();
        private readonly ObservableCollection<string> policyDevices = new ObservableCollection<string>();
        private readonly ObservableCollection<CrankPositionViewModel> crankPositions = new ObservableCollection<CrankPositionViewModel>();
        private readonly DateTimeOffset[] crankVisits;
        private readonly RelayCommand connectCommand, refreshPortsCommand, checkForUpdatesCommand;
        private XDreamMachine machine;
        private XDreamSerialPortClient port;
        private XDreamStateUpdatedDelegate<XDreamMachine> stateHandler;
        private EventHandler disconnectedHandler;
        private XDreamState message;
        private DateTimeOffset lastDisplayUpdate;
        private int generation;
        private bool disposed, isConnected, paused, applyBrakes = true, showRawData, checkingForUpdates;
        private int resistance;
        private string selectedPort, policySummary, policyOpinion;
        private bool policyBlocking, policyRetroactive;
        private UpdateCheckState updateState;

        public DiagnosticsViewModel(DataAccess dataAccess, UpdateManager updateManager, Dispatcher dispatcher)
        {
            this.dataAccess = dataAccess ?? throw new ArgumentNullException(nameof(dataAccess));
            this.updateManager = updateManager ?? throw new ArgumentNullException(nameof(updateManager));
            this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            dispatcher.VerifyAccess();
            Ports = new ReadOnlyObservableCollection<string>(ports);
            PolicyDevices = new ReadOnlyObservableCollection<string>(policyDevices);
            CrankPositions = new ReadOnlyObservableCollection<CrankPositionViewModel>(crankPositions);
            var specification = XDreamCrankSpecification.Default;
            crankVisits = new DateTimeOffset[specification.Positions];
            for (int i = specification.MinCrankPosition; i <= specification.MaxCrankPosition; i++)
                crankPositions.Add(new CrankPositionViewModel(i));
            crankTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
            crankTimer.Tick += CrankTimerTick;
            connectCommand = new RelayCommand(ConnectOrDisconnect, () => !disposed && (IsConnected || !string.IsNullOrEmpty(SelectedPort)));
            refreshPortsCommand = new RelayCommand(RefreshPorts, () => !disposed && !IsConnected);
            checkForUpdatesCommand = new RelayCommand(CheckForUpdates, () => !disposed && !checkingForUpdates);
            ConnectCommand = connectCommand;
            RefreshPortsCommand = refreshPortsCommand;
            CheckForUpdatesCommand = checkForUpdatesCommand;
            RefreshPolicyCommand = new RelayCommand(RefreshPolicy, () => !disposed);
            TogglePauseCommand = new RelayCommand(() => IsPaused = !IsPaused, () => !disposed);
            ResetCrankCommand = new RelayCommand(ResetCrank, () => !disposed);
            OpenReleasesCommand = new RelayCommand(() => Run(() => OpenUriRequested?.Invoke(updateManager.ReleasesUri)), () => !disposed);
            SetAutomaticUpdatesCommand = new RelayCommand(() => SetUpdateMode(true), () => !disposed);
            SetManualUpdatesCommand = new RelayCommand(() => SetUpdateMode(false), () => !disposed);
            updateState = updateManager.UpdateState;
            updateManager.UpdateStateChanged += UpdateStateChanged;
        }

        // The view owns dialogs and navigation. These events are raised on the dispatcher.
        public event Action<Exception> ErrorOccurred;
        public event Action<string, string> MessageRequested;
        public event Action<Version, Uri> UpdateAvailableRequested;
        public event Action<Uri> OpenUriRequested;

        public ReadOnlyObservableCollection<string> Ports { get; }
        public ReadOnlyObservableCollection<string> PolicyDevices { get; }
        public ReadOnlyObservableCollection<CrankPositionViewModel> CrankPositions { get; }
        public ICommand ConnectCommand { get; }
        public ICommand RefreshPortsCommand { get; }
        public ICommand RefreshPolicyCommand { get; }
        public ICommand TogglePauseCommand { get; }
        public ICommand ResetCrankCommand { get; }
        public ICommand CheckForUpdatesCommand { get; }
        public ICommand OpenReleasesCommand { get; }
        public ICommand SetAutomaticUpdatesCommand { get; }
        public ICommand SetManualUpdatesCommand { get; }
        public int MaxResistance => XDreamSerialPortClient.MaxResistance;
        public string SelectedPort { get => selectedPort; set { if (SetProperty(ref selectedPort, value)) connectCommand.RaiseCanExecuteChanged(); } }
        public bool IsConnected { get => isConnected; private set { if (SetProperty(ref isConnected, value)) { OnPropertyChanged(nameof(ConnectText)); OnPropertyChanged(nameof(CanSelectPort)); connectCommand.RaiseCanExecuteChanged(); refreshPortsCommand.RaiseCanExecuteChanged(); } } }
        public string ConnectText => IsConnected ? "Disconnect" : "Connect";
        public bool CanSelectPort => !IsConnected;
        public bool HasLiveData => IsConnected && message != null;
        public bool IsPaused { get => paused; set { if (SetProperty(ref paused, value)) { OnPropertyChanged(nameof(PauseText)); if (!value) UpdateCrankSeries(); } } }
        public string PauseText => IsPaused ? "Resume" : "Pause";
        public bool ShowRawData { get => showRawData; set => SetProperty(ref showRawData, value); }
        public bool ApplyBrakes { get => applyBrakes; set { if (SetProperty(ref applyBrakes, value)) Run(ApplyResistance); } }
        public int Resistance { get => resistance; set { if (SetProperty(ref resistance, Math.Max(0, Math.Min(MaxResistance, value)))) Run(ApplyResistance); } }
        public int ActualResistance => machine != null && IsConnected ? machine.Resistance : 0;
        public XDreamState LiveState => HasLiveData ? message : null;
        public int? Steering => LiveState?.Steering;
        public int? LeftBrake => LiveState?.LeftBrake;
        public int? RightBrake => LiveState?.RightBrake;
        public int LeftBrakePercent => LiveState == null ? 0 : BrakePercent(LiveState.LeftBrake);
        public int RightBrakePercent => LiveState == null ? 0 : BrakePercent(LiveState.RightBrake);
        public int? CrankPosition => LiveState?.CrankPosition;
        public int? CrankTime => LiveState?.Crank;
        public int? FlywheelTime => LiveState?.Flywheel;
        public int? HeartRate => LiveState?.HeartRate;
        public int? CrankRpm => HasLiveData ? machine.CrankMeter.RPM : (int?)null;
        public string CrankDirection => HasLiveData ? machine.CrankMeter.Direction.ToString() : null;
        public int? FlywheelRpm => HasLiveData ? machine.FlywheelMeter.RPM : (int?)null;
        public decimal? CrankRevolutions => HasLiveData ? machine.TripMeter.CrankRevolutions : (decimal?)null;
        public decimal? FlywheelRevolutions => HasLiveData ? machine.TripMeter.FlywheelRevolutions : (decimal?)null;
        public decimal? EnergyKilojoules => HasLiveData ? machine.TripMeter.Energy * 0.001m : (decimal?)null;
        public int? Power => HasLiveData ? machine.PowerMeter.Power : (int?)null;
        public string RawData => (LiveState as XDreamMessage) == null ? null : string.Concat(((XDreamMessage)LiveState).RawInput.Select(b => b.ToString("x2")));
        public bool FrontGearUp => LiveState?.FrontGearUp ?? false;
        public bool FrontGearDown => LiveState?.FrontGearDown ?? false;
        public bool BackGearUp => LiveState?.BackGearUp ?? false;
        public bool BackGearDown => LiveState?.BackGearDown ?? false;
        public bool UpArrow => LiveState?.UpArrow ?? false;
        public bool DownArrow => LiveState?.DownArrow ?? false;
        public bool LeftArrow => LiveState?.LeftArrow ?? false;
        public bool RightArrow => LiveState?.RightArrow ?? false;
        public bool Red => LiveState?.Red ?? false;
        public bool Green => LiveState?.Green ?? false;
        public bool Blue => LiveState?.Blue ?? false;
        public bool Seated => LiveState?.Seated ?? false;
        public string PolicySummary { get => policySummary; private set => SetProperty(ref policySummary, value); }
        public string PolicyOpinion { get => policyOpinion; private set => SetProperty(ref policyOpinion, value); }
        public bool PolicyBlocking { get => policyBlocking; private set { if (SetProperty(ref policyBlocking, value)) OnPropertyChanged(nameof(PolicyRetroactiveEnabled)); } }
        public bool PolicyRetroactive { get => policyRetroactive; private set => SetProperty(ref policyRetroactive, value); }
        public bool PolicyRetroactiveEnabled => PolicyBlocking;
        public UpdateCheckState UpdateState { get => updateState; private set => SetProperty(ref updateState, value); }
        public bool IsCheckingForUpdates { get => checkingForUpdates; private set { if (SetProperty(ref checkingForUpdates, value)) checkForUpdatesCommand.RaiseCanExecuteChanged(); } }
        public bool AutomaticUpdateChecksEnabled
        {
            get => Settings.Default.AutomaticUpdateChecksEnabled;
            set
            {
                if (Settings.Default.AutomaticUpdateChecksEnabled == value) return;
                bool previous = Settings.Default.AutomaticUpdateChecksEnabled;
                try { Settings.Default.AutomaticUpdateChecksEnabled = value; Settings.Default.Save(); }
                catch (Exception ex) { Settings.Default.AutomaticUpdateChecksEnabled = previous; ErrorOccurred?.Invoke(ex); }
                OnPropertyChanged();
                OnPropertyChanged(nameof(ManualUpdateChecksEnabled));
            }
        }
        public bool ManualUpdateChecksEnabled { get => !AutomaticUpdateChecksEnabled; set { if (value) AutomaticUpdateChecksEnabled = false; } }

        private void SetUpdateMode(bool automatic)
        {
            AutomaticUpdateChecksEnabled = automatic;
            OnPropertyChanged(nameof(AutomaticUpdateChecksEnabled));
            OnPropertyChanged(nameof(ManualUpdateChecksEnabled));
        }

        private static int BrakePercent(int brake)
        {
            int range = API.Constants.MaxBrake - API.Constants.MinBrake;
            return (int)(Math.Max(0, Math.Min(range, API.Constants.MaxBrake - brake)) * 100.0 / range + 0.5);
        }

        private void ApplyResistance()
        {
            if (!IsConnected || machine == null) return;
            int brake = 0;
            if (ApplyBrakes && message != null)
                brake = (int)(0.5 + (2 * API.Constants.MaxBrake - message.LeftBrake - message.RightBrake) * (double)MaxResistance / (2 * (API.Constants.MaxBrake - API.Constants.MinBrake)));
            int actual = Math.Max(0, Math.Min(MaxResistance, Resistance + brake));
            if (machine.Resistance != actual)
            {
                machine.Resistance = actual;
                OnPropertyChanged(nameof(ActualResistance));
            }
        }

        private void RefreshPorts()
        {
            Run(() =>
            {
                string[] available = SerialPort.GetPortNames();
                Array.Sort(available, StringComparer.OrdinalIgnoreCase);
                string selected = XDreamSerialPortClient.FindPorts(available).FirstOrDefault() ?? available.FirstOrDefault();
                ports.Clear();
                foreach (string item in available) ports.Add(item);
                SelectedPort = selected;
            });
        }

        private void ConnectOrDisconnect()
        {
            if (IsConnected) { Disconnect(); return; }
            Run(() =>
            {
                if (dataAccess.XDreamMachine != null) throw new InvalidOperationException("DataAccess is already connected to a machine.");
                int current = ++generation;
                try
                {
                    machine = XDreamBikeFactory.CreatePremium();
                    port = (XDreamSerialPortClient)machine.DataSource;
                    XDreamMachine source = machine;
                    stateHandler = (sender, state) => Post(() => { if (!disposed && generation == current && IsConnected && ReferenceEquals(machine, source)) Run(() => UpdateStateFromBike(state)); });
                    disconnectedHandler = (sender, args) => Post(() => { if (!disposed && generation == current && ReferenceEquals(machine, source)) Disconnect(); });
                    machine.StateUpdated += stateHandler;
                    port.Disconnected += disconnectedHandler;
                    dataAccess.XDreamMachine = machine;
                    port.Connect(SelectedPort);
                    IsConnected = true;
                    crankTimer.Start();
                    ApplyResistance();
                }
                catch
                {
                    Disconnect();
                    throw;
                }
            });
        }

        private void Disconnect()
        {
            ++generation;
            crankTimer.Stop();
            var oldMachine = machine;
            var oldPort = port;
            machine = null;
            port = null;
            if (oldMachine != null && stateHandler != null) oldMachine.StateUpdated -= stateHandler;
            if (oldPort != null && disconnectedHandler != null) oldPort.Disconnected -= disconnectedHandler;
            stateHandler = null;
            disconnectedHandler = null;
            if (ReferenceEquals(dataAccess.XDreamMachine, oldMachine)) dataAccess.XDreamMachine = null;
            message = null;
            lastDisplayUpdate = default(DateTimeOffset);
            resistance = 0;
            IsConnected = false;
            ResetCrank();
            OnPropertyChanged(string.Empty);
            if (oldMachine != null) Run(oldMachine.Dispose);
            if (oldPort != null) Run(oldPort.Dispose);
        }

        private void UpdateStateFromBike(XDreamState state)
        {
            if (state == null) return;
            bool firstMessage = message == null;
            message = state;
            var specification = XDreamCrankSpecification.Default;
            int position = state.CrankPosition;
            if (state.Crank > 0 && state.Crank <= 65534 && position >= specification.MinCrankPosition && position <= specification.MaxCrankPosition)
                crankVisits[position - specification.MinCrankPosition] = DateTimeOffset.UtcNow;
            try { ApplyResistance(); }
            finally
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                if (firstMessage || (now - lastDisplayUpdate).TotalMilliseconds >= 100)
                {
                    lastDisplayUpdate = now;
                    OnPropertyChanged(string.Empty);
                }
            }
        }

        private void CrankTimerTick(object sender, EventArgs e) { if (!IsPaused) UpdateCrankSeries(); }
        private void UpdateCrankSeries()
        {
            DateTimeOffset threshold = DateTimeOffset.UtcNow.AddSeconds(-1);
            for (int i = 0; i < crankVisits.Length; i++)
                crankPositions[i].Status = crankVisits[i] == default(DateTimeOffset) ? CrankVisitStatus.Unvisited : crankVisits[i] < threshold ? CrankVisitStatus.Visited : CrankVisitStatus.Current;
        }
        private void ResetCrank() { Array.Clear(crankVisits, 0, crankVisits.Length); UpdateCrankSeries(); }
        private void RefreshPolicy()
        {
            Run(() =>
            {
                var reader = new XDreamDeviceGroupPolicyUsbDeviceRestrictionReader();
                var report = new XDreamDeviceBlockingReport(reader);
                PolicySummary = report.GetSummary();
                PolicyOpinion = report.GetOpinion();
                PolicyBlocking = reader.DenyDeviceIDs;
                PolicyRetroactive = reader.DenyDeviceIDsRetroactive;
                policyDevices.Clear();
                foreach (string device in reader.XDreamDevicesListed) policyDevices.Add(device);
            });
        }
        private async void CheckForUpdates()
        {
            IsCheckingForUpdates = true;
            try
            {
                UpdateCheckState state = await updateManager.CheckForUpdates();
                if (disposed) return;
                if (state == UpdateCheckState.Error)
                    ErrorOccurred?.Invoke(updateManager.LastException ?? new InvalidOperationException("Failed to check for updates."));
                else if (state == UpdateCheckState.UpdateAvailable && updateManager.LatestRelease != null)
                    UpdateAvailableRequested?.Invoke(updateManager.LatestRelease, updateManager.ReleasesUri);
                else
                    MessageRequested?.Invoke("Update", "No updates were found.");
            }
            catch (Exception ex) { if (!disposed) ErrorOccurred?.Invoke(ex); }
            finally { if (!disposed) IsCheckingForUpdates = false; }
        }
        private void UpdateStateChanged(object sender, UpdateCheckState state)
        {
            Action update = () =>
            {
                if (disposed) return;
                UpdateState = state;
                if (state == UpdateCheckState.Error && !IsCheckingForUpdates)
                    ErrorOccurred?.Invoke(updateManager.LastException ?? new InvalidOperationException("Failed to check for updates."));
            };
            if (dispatcher.CheckAccess()) update();
            else Post(update);
        }
        private void Post(Action action)
        {
            try
            {
                if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
                    dispatcher.BeginInvoke(action);
            }
            catch (InvalidOperationException) when (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            {
                // The dispatcher may stop between the shutdown check and BeginInvoke.
            }
        }
        private void Run(Action action) { try { action(); } catch (Exception ex) { ErrorOccurred?.Invoke(ex); } }
        public void Dispose()
        {
            dispatcher.VerifyAccess();
            if (disposed) return;
            disposed = true;
            updateManager.UpdateStateChanged -= UpdateStateChanged;
            crankTimer.Tick -= CrankTimerTick;
            Disconnect();
            connectCommand.RaiseCanExecuteChanged();
            refreshPortsCommand.RaiseCanExecuteChanged();
            checkForUpdatesCommand.RaiseCanExecuteChanged();
        }
    }
}
