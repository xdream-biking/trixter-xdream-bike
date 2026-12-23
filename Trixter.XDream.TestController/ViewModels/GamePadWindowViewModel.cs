using Trixter.XDream.API;

namespace Trixter.XDream.TestController
{
    internal sealed class GamePadWindowViewModel : ViewModelBase
    {
        private readonly Controller controller;
        private bool seated;

        public GamePadWindowViewModel(Controller controller)
        {
            this.controller = controller ?? throw new System.ArgumentNullException(nameof(controller));
            seated = controller.State.Seated;
        }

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

        public void UpdateController(double x, double y, double width, double height, double originY)
        {
            controller.State.Steering = width <= 0 ? Constants.MidSteering : (int)(255d * x / width);
            double deltaY = originY - y;
            if (deltaY >= 0)
            {
                controller.CrankRPM = originY <= 0 ? 0 : (int)(300d * deltaY / originY);
                controller.State.LeftBrake = controller.State.RightBrake = Constants.MaxBrake;
            }
            else
            {
                controller.CrankRPM = 0;
                double bottomHeight = height - originY;
                int brake = bottomHeight <= 0 ? Constants.MaxBrake :
                    (int)(Constants.MaxBrake + (double)(Constants.MaxBrake - Constants.MinBrake) * deltaY / bottomHeight);
                controller.State.LeftBrake = controller.State.RightBrake = brake;
            }
            controller.Send();
        }

        public void SetButtonState(XDreamControllerButtons button, bool pressed)
        {
            if (pressed) controller.State.Buttons |= button;
            else controller.State.Buttons &= ~button;
            controller.Send();
        }

        public void ToggleSeated() => Seated = !Seated;
    }
}
