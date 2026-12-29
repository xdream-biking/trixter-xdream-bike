using System;
using System.Windows;
using System.Windows.Controls;

namespace Trixter.XDream.Diagnostics.Controls.Wpf
{
    public sealed class CrankPositionPanel : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in InternalChildren)
                child.Measure(new Size(14, 14));
            return new Size(360, 360);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double radius = Math.Max(0, Math.Min(finalSize.Width, finalSize.Height) / 2 - 10);
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                double angle = 2 * Math.PI * i / InternalChildren.Count;
                double x = finalSize.Width / 2 + Math.Cos(angle) * radius - 7;
                double y = finalSize.Height / 2 + Math.Sin(angle) * radius - 7;
                InternalChildren[i].Arrange(new Rect(x, y, 14, 14));
            }
            return finalSize;
        }
    }
}
