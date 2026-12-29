namespace Trixter.XDream.Diagnostics.ViewModels
{
    internal sealed class CrankPositionViewModel : ViewModelBase
    {
        private CrankVisitStatus status;
        internal CrankPositionViewModel(int position) { Position = position; }
        public int Position { get; }
        public CrankVisitStatus Status { get => status; internal set => SetProperty(ref status, value); }
    }
}