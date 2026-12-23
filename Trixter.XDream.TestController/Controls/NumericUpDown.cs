using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Trixter.XDream.TestController.Controls
{
    public sealed class NumericUpDown : Grid
    {
        private readonly TextBox textBox;
        private decimal minimum;
        private decimal maximum = 100;
        private decimal value;

        public event EventHandler ValueChanged;

        public NumericUpDown()
        {
            MinWidth = 72;
            Height = 25;
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            textBox = new TextBox
            {
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Right,
                Padding = new Thickness(3, 0, 3, 0),
                Text = "0"
            };
            textBox.LostKeyboardFocus += TextBox_LostKeyboardFocus;
            textBox.PreviewKeyDown += TextBox_PreviewKeyDown;
            Children.Add(textBox);

            var buttons = new Grid();
            buttons.RowDefinitions.Add(new RowDefinition());
            buttons.RowDefinitions.Add(new RowDefinition());
            var increment = new Button { Content = "▲", Padding = new Thickness(2, 0, 2, 0), FontSize = 8, MinWidth = 18 };
            var decrement = new Button { Content = "▼", Padding = new Thickness(2, 0, 2, 0), FontSize = 8, MinWidth = 18 };
            increment.SetResourceReference(StyleProperty, "NumericUpDownButtonStyle");
            decrement.SetResourceReference(StyleProperty, "NumericUpDownButtonStyle");
            increment.Click += (sender, args) => Value += Increment;
            decrement.Click += (sender, args) => Value -= Increment;
            Grid.SetRow(increment, 0);
            Grid.SetRow(decrement, 1);
            buttons.Children.Add(increment);
            buttons.Children.Add(decrement);
            Grid.SetColumn(buttons, 1);
            Children.Add(buttons);
        }

        public decimal Minimum
        {
            get { return minimum; }
            set
            {
                if (value > maximum)
                    throw new ArgumentOutOfRangeException(nameof(value), "Minimum cannot exceed maximum.");
                minimum = value;
                if (this.value < minimum)
                    Value = minimum;
            }
        }

        public decimal Maximum
        {
            get { return maximum; }
            set
            {
                if (value < minimum)
                    throw new ArgumentOutOfRangeException(nameof(value), "Maximum cannot be less than minimum.");
                maximum = value;
                if (this.value > maximum)
                    Value = maximum;
            }
        }

        public decimal Increment { get; set; } = 1;

        public decimal Value
        {
            get { return value; }
            set
            {
                decimal boundedValue = Math.Max(minimum, Math.Min(maximum, value));
                bool changed = this.value != boundedValue;
                this.value = boundedValue;
                textBox.Text = this.value.ToString(CultureInfo.CurrentCulture);
                if (changed)
                    ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void TextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            CommitText();
        }

        private void TextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitText();
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                Value += Increment;
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                Value -= Increment;
                e.Handled = true;
            }
        }

        private void CommitText()
        {
            decimal parsed;
            if (decimal.TryParse(textBox.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out parsed))
                Value = parsed;
            else
                textBox.Text = value.ToString(CultureInfo.CurrentCulture);
        }
    }
}
