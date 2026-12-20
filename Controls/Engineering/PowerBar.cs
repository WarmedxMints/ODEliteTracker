using ODEliteTracker.Models.Engineering;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ODEliteTracker.Controls.Engineering
{
    /// <summary>The power that each priority uses, and how much of it the power plant can supply.</summary>
    public sealed class PowerBar : FrameworkElement
    {
        public static readonly DependencyProperty PowerProperty = Register<IReadOnlyList<double>?>(nameof(Power), null);
        public static readonly DependencyProperty OutputProperty = Register(nameof(Output), 0d);
        public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 0d);
        public static readonly DependencyProperty FillProperty = Register<Brush>(nameof(Fill), Brushes.Orange);
        public static readonly DependencyProperty TextBrushProperty = Register<Brush>(nameof(TextBrush), Brushes.Black);

        /// <summary>Megawatts for each priority, starting with 1.</summary>
        public IReadOnlyList<double>? Power { get => (IReadOnlyList<double>?)GetValue(PowerProperty); set => SetValue(PowerProperty, value); }
        /// <summary>Of the power plant.</summary>
        public double Output { get => (double)GetValue(OutputProperty); set => SetValue(OutputProperty, value); }
        /// <summary>What the whole width stands for, so that two bars can have the same scale.</summary>
        public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
        /// <summary>For the priorities that have power, but would lose it if the power plant broke.</summary>
        public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
        public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

        private static DependencyProperty Register<T>(string name, T value) =>
            DependencyProperty.Register(name, typeof(T), typeof(PowerBar), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

        protected override void OnRender(DrawingContext context)
        {
            var (width, height) = (ActualWidth, ActualHeight);

            //Also lets the tooltip work over the empty part
            context.PushOpacity(0.15);
            context.DrawRectangle(Fill, null, new Rect(0, 0, width, height));
            context.Pop();

            if (Power == null || Maximum <= 0)
                return;

            var scale = width / Maximum;
            var used = 0d;

            for (var i = 0; i < Power.Count; i++)
            {
                if (Power[i] <= 0)
                    continue;

                var start = used * scale;
                used += Power[i];
                //A gap between each one
                var area = new Rect(start, 0, Math.Max(used * scale - start - 1, 1), height);
                var brush = ShipDesignStats.GetPowerState(used, Output) switch
                {
                    PowerState.Protected => Brushes.LimeGreen,
                    PowerState.Running => Fill,
                    _ => Brushes.OrangeRed
                };
                context.DrawRectangle(brush, null, area);

                var text = new FormattedText((i + 1).ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture, FlowDirection,
                                             new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                                             height * 0.7, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

                if (text.Width + 4 < area.Width)
                    context.DrawText(text, new Point(area.X + (area.Width - text.Width) / 2, (height - text.Height) / 2));
            }

            context.PushOpacity(0.5);
            DrawLine(Output * ShipDesignStats.MalfunctioningPlant * scale, 1);
            DrawLine(Output * ShipDesignStats.BrokenPlant * scale, 1);
            context.Pop();
            DrawLine(Output * scale, 2);

            void DrawLine(double x, double thickness) =>
                context.DrawRectangle(Brushes.White, null, new Rect(Math.Clamp(x - thickness / 2, 0, Math.Max(width - thickness, 0)), 0, thickness, height));
        }
    }
}
