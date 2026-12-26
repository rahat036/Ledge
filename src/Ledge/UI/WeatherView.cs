using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ledge.Core;

namespace Ledge.UI;

/// <summary>The weather now, the hours ahead as a line, and the coming days.</summary>
internal sealed class WeatherView : StackPanel
{
    public void Show(WeatherReport report, Live live)
    {
        Children.Clear();

        var icon = new SkyIcon { Kind = Live.IconOf(report.Sky, report.IsDay), Size = 50, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var temperature = new TextBlock { Text = live.Degrees(report.Temperature), FontSize = 32, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("BigFont"), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = report.Description, Style = (Style)FindResource("Heading") });
        words.Children.Add(Quiet(report.Place));
        words.Children.Add(Quiet($"Feels like {live.Degrees(report.FeelsLike)} · wind {report.Wind:0} km/h"));
        Children.Add(new DockPanel { Children = { icon, temperature, words } });

        if (report.Hours.Count > 2) Children.Add(new HourLine(report.Hours, live) { Height = 74, Margin = new Thickness(0, 10, 0, 0) });

        var days = new Row { Even = true, Gap = 4, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var day in report.Days.Skip(1).Take(5))
        {
            var dayIcon = new SkyIcon { Kind = Live.IconOf(day.Sky), Size = 26, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
            var name = Quiet(day.Date.ToString("ddd", CultureInfo.CurrentCulture));
            name.HorizontalAlignment = HorizontalAlignment.Center;
            var low = Quiet(live.Degrees(day.Low));
            low.HorizontalAlignment = HorizontalAlignment.Center;
            days.Children.Add(new StackPanel { Children = { name, dayIcon, new TextBlock { Text = live.Degrees(day.High), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center }, low } });
        }
        Children.Add(days);
    }

    private TextBlock Quiet(string text) => new() { Text = text, Style = (Style)FindResource("QuietText") };

    /// <summary>The temperature of the next hours. Bars below show how likely rain is.</summary>
    private sealed class HourLine(IReadOnlyList<HourForecast> hours, Live live) : FrameworkElement
    {
        private bool _drawn;

        /// <summary>The curve is drawn from left to right the first time it is seen.</summary>
        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            if (_drawn || !Theme.Animate || ActualWidth < 1) return;
            _drawn = true;
            var window = new RectangleGeometry();
            var grow = new System.Windows.Media.Animation.RectAnimation(new Rect(0, 0, 0, ActualHeight), new Rect(0, 0, ActualWidth, ActualHeight), TimeSpan.FromMilliseconds(900)) { BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = new System.Windows.Media.Animation.CubicEase() };
            grow.Completed += (_, _) => Clip = null;
            Clip = window;
            window.BeginAnimation(RectangleGeometry.RectProperty, grow);
        }

        protected override void OnRender(DrawingContext drawing)
        {
            const double top = 18, bottom = 18;
            var accent = (Brush)FindResource("Accent");
            var soft = (Brush)FindResource("AccentSoft");
            var quiet = (Brush)FindResource("Quiet");
            var text = (Brush)FindResource("Text");
            var (low, high) = (hours.Min(h => h.Temperature), hours.Max(h => h.Temperature));
            // A day that hardly changes should look flat.
            var range = Math.Max(4, high - low);
            var step = ActualWidth / hours.Count;
            Point At(int i) => new(step * (i + 0.5), top + (ActualHeight - top - bottom) * (0.5 - (hours[i].Temperature - (low + high) / 2) / range));

            var floor = ActualHeight - bottom;
            for (var i = 0; i < hours.Count; i++)
            {
                var height = (floor - top) * hours[i].RainChance / 100;
                if (height >= 1) drawing.DrawRoundedRectangle(soft, null, new Rect(step * i + 2, floor - height, Math.Max(1, step - 4), height), 2, 2);
            }

            var line = new StreamGeometry();
            using (var context = line.Open())
            {
                context.BeginFigure(At(0), false, false);
                for (var i = 1; i < hours.Count; i++)
                {
                    var (from, to) = (At(i - 1), At(i));
                    var middle = (from.X + to.X) / 2;
                    context.BezierTo(new Point(middle, from.Y), new Point(middle, to.Y), to, true, true);
                }
            }
            line.Freeze();
            drawing.DrawGeometry(null, new Pen(accent, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);

            for (var i = 0; i < hours.Count; i += 3)
            {
                var point = At(i);
                drawing.DrawEllipse(accent, null, point, 3, 3);
                Write(drawing, live.Degrees(hours[i].Temperature), text, point.X, point.Y - 18);
                Write(drawing, hours[i].Time.ToString("%H", CultureInfo.InvariantCulture) + ":00", quiet, point.X, ActualHeight - 14);
            }
        }

        private void Write(DrawingContext drawing, string words, Brush brush, double middle, double y)
        {
            var formatted = new FormattedText(words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface((FontFamily)FindResource("Font"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(formatted, new Point(Math.Clamp(middle - formatted.Width / 2, 0, Math.Max(0, ActualWidth - formatted.Width)), y));
        }
    }
}
