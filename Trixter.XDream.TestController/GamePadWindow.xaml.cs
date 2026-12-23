using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Trixter.XDream.API;

namespace Trixter.XDream.TestController
{
    public partial class GamePadWindow : Window
    {
        private const double ControlRadius = 5;
        private Point controlPoint;
        private Point controlOrigin;
        private bool controlling;
        private Controller controller;
        private readonly Dictionary<Key, Button> keyButtons = new Dictionary<Key, Button>();

        internal Controller Controller
        {
            get { return controller; }
            set
            {
                if (controller != null)
                    throw new InvalidOperationException("Controller is already assigned.");
                controller = value ?? throw new ArgumentNullException(nameof(value));
                cbSeated.IsChecked = controller.State.Seated;
            }
        }

        public GamePadWindow()
        {
            InitializeComponent();
            Loaded += GamePadWindow_Loaded;
            cbSeated.Checked += Seated_Changed;
            cbSeated.Unchecked += Seated_Changed;
            SetButtonFlags();
            SetKeyBindings();
        }

        private void GamePadWindow_Loaded(object sender, RoutedEventArgs e)
        {
            controlOrigin = new Point(controlCanvas.ActualWidth / 2, controlCanvas.ActualHeight * 3 / 4);
            controlPoint = controlOrigin;
            DrawControlPoint();
        }

        private void SetButtonFlags()
        {
            SetButtonFlag(bnLeft, XDreamControllerButtons.LeftArrow);
            SetButtonFlag(bnRight, XDreamControllerButtons.RightArrow);
            SetButtonFlag(bnUp, XDreamControllerButtons.UpArrow);
            SetButtonFlag(bnDown, XDreamControllerButtons.DownArrow);
            SetButtonFlag(bnLeftGearDown, XDreamControllerButtons.FrontGearDown);
            SetButtonFlag(bnLeftGearUp, XDreamControllerButtons.FrontGearUp);
            SetButtonFlag(bnRightGearUp, XDreamControllerButtons.BackGearUp);
            SetButtonFlag(bnRightGearDown, XDreamControllerButtons.BackGearDown);
            SetButtonFlag(bnRed, XDreamControllerButtons.Red);
            SetButtonFlag(bnBlue, XDreamControllerButtons.Blue);
            SetButtonFlag(bnGreen, XDreamControllerButtons.Green);
        }

        private void SetButtonFlag(Button button, XDreamControllerButtons flag)
        {
            button.Tag = flag;
            button.PreviewMouseDown += Button_Pressed;
            button.PreviewMouseUp += Button_Released;
            button.PreviewKeyDown += Button_KeyDown;
            button.PreviewKeyUp += Button_KeyUp;
        }

        private void SetKeyBindings()
        {
            keyButtons[Key.Up] = bnUp;
            keyButtons[Key.Down] = bnDown;
            keyButtons[Key.Left] = bnLeft;
            keyButtons[Key.Right] = bnRight;
            keyButtons[Key.Enter] = bnGreen;
            keyButtons[Key.Escape] = bnRed;
            keyButtons[Key.V] = bnBlue;
            keyButtons[Key.Insert] = bnLeftGearUp;
            keyButtons[Key.Delete] = bnLeftGearDown;
            keyButtons[Key.PageUp] = bnRightGearUp;
            keyButtons[Key.PageDown] = bnRightGearDown;
        }

        private bool IsControlPoint(Point point)
        {
            double dx = point.X - controlPoint.X;
            double dy = point.Y - controlPoint.Y;
            return dx * dx + dy * dy <= ControlRadius * ControlRadius;
        }

        private void ControlCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Point location = e.GetPosition(controlCanvas);
            controlling = IsControlPoint(location);
            if (!controlling)
                return;

            controlCanvas.CaptureMouse();
            UpdateController(location);
            e.Handled = true;
        }

        private void ControlCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (controlling)
                UpdateController(e.GetPosition(controlCanvas));
        }

        private void ControlCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!controlling)
                return;

            controlPoint = controlOrigin;
            controlling = false;
            controlCanvas.ReleaseMouseCapture();
            DrawControlPoint();
            UpdateController(controlPoint);
            e.Handled = true;
        }

        private void DrawControlPoint()
        {
            Canvas.SetLeft(controlHandle, controlPoint.X - ControlRadius);
            Canvas.SetTop(controlHandle, controlPoint.Y - ControlRadius);
            controlLine.X1 = controlOrigin.X;
            controlLine.Y1 = controlOrigin.Y;
            controlLine.X2 = controlPoint.X;
            controlLine.Y2 = controlPoint.Y;
        }

        private void UpdateController(Point location)
        {
            double width = controlCanvas.ActualWidth;
            double height = controlCanvas.ActualHeight;
            location = new Point(Math.Max(0, Math.Min(width, location.X)), Math.Max(0, Math.Min(height, location.Y)));
            controlPoint = location;
            DrawControlPoint();
            controller.State.Steering = width <= 0 ? Constants.MidSteering : (int)(255d * location.X / width);

            double deltaY = controlOrigin.Y - location.Y;
            if (deltaY >= 0)
            {
                controller.CrankRPM = controlOrigin.Y <= 0 ? 0 : (int)(300d * deltaY / controlOrigin.Y);
                controller.State.LeftBrake = controller.State.RightBrake = Constants.MaxBrake;
            }
            else
            {
                controller.CrankRPM = 0;
                double bottomHeight = height - controlOrigin.Y;
                int brake = bottomHeight <= 0 ? Constants.MaxBrake :
                    (int)(Constants.MaxBrake + (double)(Constants.MaxBrake - Constants.MinBrake) * deltaY / bottomHeight);
                controller.State.LeftBrake = controller.State.RightBrake = brake;
            }
            controller.Send();
        }

        private void Button_Pressed(object sender, MouseButtonEventArgs e)
        {
            SetButtonPressed((Button)sender, true);
            ((Button)sender).CaptureMouse();
        }

        private void Button_Released(object sender, MouseButtonEventArgs e)
        {
            SetButtonPressed((Button)sender, false);
            Button button = (Button)sender;
            if (button.IsMouseCaptured)
                button.ReleaseMouseCapture();
        }

        private void Button_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                SetButtonPressed((Button)sender, true);
                e.Handled = true;
            }
        }

        private void Button_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                SetButtonPressed((Button)sender, false);
                e.Handled = true;
            }
        }

        private void SetButtonPressed(Button button, bool pressed)
        {
            XDreamControllerButtons flag = (XDreamControllerButtons)button.Tag;
            if (pressed)
                controller.State.Buttons |= flag;
            else
                controller.State.Buttons &= ~flag;
            controller.Send();
        }

        private void Seated_Changed(object sender, RoutedEventArgs e)
        {
            if (controller == null)
                return;
            controller.State.Seated = cbSeated.IsChecked == true;
            controller.Send();
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (e.Key == Key.Space)
            {
                cbSeated.IsChecked = !cbSeated.IsChecked;
                e.Handled = true;
            }
            else if (keyButtons.TryGetValue(e.Key, out Button button))
            {
                SetButtonPressed(button, true);
                e.Handled = true;
            }
        }

        private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (keyButtons.TryGetValue(e.Key, out Button button))
            {
                SetButtonPressed(button, false);
                e.Handled = true;
            }
        }
    }
}
