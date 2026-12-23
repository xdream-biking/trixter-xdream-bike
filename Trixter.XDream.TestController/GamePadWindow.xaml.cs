using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Trixter.XDream.API;

namespace Trixter.XDream.TestController
{
    public partial class GamePadWindow : Window
    {
        private const double ControlRadius = 5;
        private readonly GamePadWindowViewModel viewModel;
        private readonly Dictionary<Key, Button> keyButtons = new Dictionary<Key, Button>();
        private Point controlPoint;
        private Point controlOrigin;
        private bool controlling;

        internal GamePadWindow(GamePadWindowViewModel viewModel)
        {
            this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            InitializeComponent();
            DataContext = viewModel;
            Loaded += GamePadWindow_Loaded;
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

        private void GamePadWindow_Loaded(object sender, RoutedEventArgs e)
        {
            controlOrigin = new Point(controlCanvas.ActualWidth / 2, controlCanvas.ActualHeight * 3 / 4);
            controlPoint = controlOrigin;
            DrawControlPoint();
        }

        private void SetButtonFlag(Button button, XDreamControllerButtons flag)
        {
            button.Tag = flag;
            button.PreviewMouseDown += Button_Pressed;
            button.PreviewMouseUp += Button_Released;
            button.PreviewKeyDown += Button_KeyDown;
            button.PreviewKeyUp += Button_KeyUp;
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
            viewModel.UpdateController(controlPoint.X, controlPoint.Y, controlCanvas.ActualWidth, controlCanvas.ActualHeight, controlOrigin.Y);
            e.Handled = true;
        }

        private void UpdateController(Point location)
        {
            double width = controlCanvas.ActualWidth;
            double height = controlCanvas.ActualHeight;
            location = new Point(Math.Max(0, Math.Min(width, location.X)), Math.Max(0, Math.Min(height, location.Y)));
            controlPoint = location;
            DrawControlPoint();
            viewModel.UpdateController(location.X, location.Y, width, height, controlOrigin.Y);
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

        private void Button_Pressed(object sender, MouseButtonEventArgs e)
        {
            Button button = (Button)sender;
            viewModel.SetButtonState((XDreamControllerButtons)button.Tag, true);
            button.CaptureMouse();
        }

        private void Button_Released(object sender, MouseButtonEventArgs e)
        {
            Button button = (Button)sender;
            viewModel.SetButtonState((XDreamControllerButtons)button.Tag, false);
            if (button.IsMouseCaptured)
                button.ReleaseMouseCapture();
        }

        private void Button_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                viewModel.SetButtonState((XDreamControllerButtons)((Button)sender).Tag, true);
                e.Handled = true;
            }
        }

        private void Button_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                viewModel.SetButtonState((XDreamControllerButtons)((Button)sender).Tag, false);
                e.Handled = true;
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (e.Key == Key.Space)
            {
                viewModel.ToggleSeated();
                e.Handled = true;
            }
            else if (keyButtons.TryGetValue(e.Key, out Button button))
            {
                viewModel.SetButtonState((XDreamControllerButtons)button.Tag, true);
                e.Handled = true;
            }
        }

        private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None)
                return;
            if (keyButtons.TryGetValue(e.Key, out Button button))
            {
                viewModel.SetButtonState((XDreamControllerButtons)button.Tag, false);
                e.Handled = true;
            }
        }
    }
}
