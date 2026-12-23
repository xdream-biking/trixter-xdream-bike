using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Trixter.XDream.API;

namespace Trixter.XDream.TestController
{
    public partial class ControllerWindow : Window
    {
        private ControllerWindowViewModel ViewModel => (ControllerWindowViewModel)DataContext;

        public ControllerWindow()
        {
            InitializeComponent();
            ControllerWindowViewModel viewModel = new ControllerWindowViewModel();
            DataContext = viewModel;
            viewModel.GamePadRequested += ShowGamePad;
            Closed += (sender, args) => viewModel.Dispose();
        }

        private void ShowGamePad(Controller controller)
        {
            GamePadWindow gamePad = new GamePadWindow(new GamePadWindowViewModel(controller))
            {
                Owner = this
            };
            gamePad.ShowDialog();
        }

        private void Button_Pressed(object sender, MouseButtonEventArgs e)
        {
            Button button = (Button)sender;
            ViewModel.SetButtonState((XDreamControllerButtons)button.Tag, true);
            button.CaptureMouse();
            e.Handled = true;
        }

        private void Button_Released(object sender, MouseButtonEventArgs e)
        {
            Button button = (Button)sender;
            ViewModel.SetButtonState((XDreamControllerButtons)button.Tag, false);
            if (button.IsMouseCaptured)
                button.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void Button_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space && e.Key != Key.Enter)
                return;
            ViewModel.SetButtonState((XDreamControllerButtons)((Button)sender).Tag, true);
            e.Handled = true;
        }

        private void Button_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space && e.Key != Key.Enter)
                return;
            ViewModel.SetButtonState((XDreamControllerButtons)((Button)sender).Tag, false);
            e.Handled = true;
        }

        private void Steering_MouseUp(object sender, MouseButtonEventArgs e) => ViewModel.ResetSteering();

        private void BrakeSlider_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (sender == tbBothBrakes)
                ViewModel.ReleaseBrakeSlider(false, false, true);
            else
                ViewModel.ReleaseBrakeSlider(sender == tbLeftBrake, sender == tbRightBrake);
        }
    }
}
