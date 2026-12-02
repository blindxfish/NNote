using System.Windows;
using System.Windows.Controls;

namespace NNote
{
    /// <summary>
    /// Lays tabs out left to right at their natural width. When they don't fit, the active tab keeps up to half
    /// the strip so its name stays readable, and the other tabs shrink (widest first) down to just their colour
    /// dot. If even that doesn't fit, the strip shifts so the active tab stays visible and the rest is clipped.
    /// </summary>
    public sealed class TabStripPanel : Panel
    {
        /// <summary>Tab padding (10 + 8) plus the 8px colour dot plus the 2px gap: the dot must stay visible.</summary>
        private const double MinTabWidth = 28;
        /// <summary>The active tab never squeezes below this (dot + close button + a few letters).</summary>
        private const double MinActiveWidth = 80;
        private const double ActiveShare = 0.5;
        private double[] _widths = Array.Empty<double>();

        public TabStripPanel()
        {
            ClipToBounds = true;
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            int count = InternalChildren.Count;
            var natural = new double[count];
            double height = 0;
            for (int i = 0; i < count; i++)
            {
                var child = InternalChildren[i];
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
                natural[i] = child.DesiredSize.Width;
                height = Math.Max(height, child.DesiredSize.Height);
            }

            _widths = Fit(natural, availableSize.Width, ActiveIndex());
            for (int i = 0; i < count; i++)
                InternalChildren[i].Measure(new Size(_widths[i], availableSize.Height));

            double total = _widths.Sum();
            return new Size(double.IsInfinity(availableSize.Width) ? total : Math.Min(total, availableSize.Width), height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            int count = InternalChildren.Count;
            double width(int i) => i < _widths.Length ? _widths[i] : InternalChildren[i].DesiredSize.Width;

            // Shift left just enough to keep the active tab in view when the tabs overflow.
            double offset = 0;
            int active = ActiveIndex();
            if (active >= 0)
            {
                double left = 0;
                for (int i = 0; i < active; i++) left += width(i);
                double right = left + width(active);
                if (right > finalSize.Width) offset = Math.Min(left, right - finalSize.Width);
            }

            double x = -offset;
            for (int i = 0; i < count; i++)
            {
                InternalChildren[i].Arrange(new Rect(x, 0, width(i), finalSize.Height));
                x += width(i);
            }
            return finalSize;
        }

        private int ActiveIndex()
        {
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                if ((InternalChildren[i] as FrameworkElement)?.DataContext is Note { IsActive: true })
                    return i;
            }
            return -1;
        }

        private static double[] Fit(double[] natural, double available, int active)
        {
            if (double.IsInfinity(available) || natural.Sum() <= available)
                return natural;
            if (active < 0)
                return ShareOut(natural, available);

            double activeFloor = Math.Min(natural[active], MinActiveWidth);
            double activeWidth = Math.Min(natural[active], Math.Max(available * ActiveShare, activeFloor));
            var others = natural.Where((_, i) => i != active).ToArray();
            var otherWidths = ShareOut(others, available - activeWidth);
            // Others are already at their minimum: let the active tab give up what it can (ArrangeOverride
            // then shifts the strip so the active tab stays in view).
            activeWidth = Math.Max(activeFloor, Math.Min(activeWidth, available - otherWidths.Sum()));

            var result = new double[natural.Length];
            for (int i = 0, j = 0; i < natural.Length; i++)
                result[i] = i == active ? activeWidth : otherWidths[j++];
            return result;
        }

        /// <summary>Cap the widest entries at a common width so the total fits, never below the minimum.</summary>
        private static double[] ShareOut(double[] natural, double available)
        {
            if (natural.Length == 0 || natural.Sum() <= available)
                return natural;

            var ascending = natural.OrderBy(w => w).ToArray();
            double remaining = Math.Max(0, available);
            double cap = 0;
            for (int i = 0; i < ascending.Length; i++)
            {
                double share = remaining / (ascending.Length - i);
                if (ascending[i] > share)
                {
                    cap = share;
                    break;
                }
                remaining -= ascending[i];
            }
            cap = Math.Max(cap, MinTabWidth);
            return natural.Select(w => Math.Min(w, cap)).ToArray();
        }
    }
}
