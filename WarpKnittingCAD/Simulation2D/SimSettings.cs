using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace WarpKnittingCAD
{
    internal sealed class SimBar
    {
        public double? Tension { get; set; }
        public double Width { get; set; } = 1;
        public string Tint { get; set; }
        public bool Visible { get; set; } = true;
        public bool Force { get; set; } = true;

        internal SimBar Copy() => (SimBar)MemberwiseClone();

        internal void Apply(ref double tension, ref double thickness, ref SolidColorBrush brush)
        {
            tension = Tension ?? tension;
            thickness *= Width;
            if (Tint == null) return;
            var color = (Color)ColorConverter.ConvertFromString(Tint);
            color.A = brush.Color.A;
            brush = new SolidColorBrush(color);
            brush.Freeze();
        }
    }

    internal sealed class SimSettings
    {
        public Dictionary<string, SimBar> Bars { get; set; } = new Dictionary<string, SimBar>();
        public bool HorizontalRepeat { get; set; } = true;
        public bool StructurePreview { get; set; }
        public bool TechnicalBack { get; set; }
        internal const double DefaultResponse = .45;
        public double Response { get; set; } = DefaultResponse;
        public double Resistance { get; set; } = 1;
        public double Retraction { get; set; } = 1;
        public double LengthConstraint { get; set; } = .5;
        public double InterlockTightness { get; set; } = .5;
        public double EdgeBalance { get; set; } = .35;

        internal SimSettings Copy()
        {
            var copy = (SimSettings)MemberwiseClone();
            copy.Bars = new Dictionary<string, SimBar>();
            foreach (var item in Bars) copy.Bars.Add(item.Key, item.Value.Copy());
            return copy;
        }

        internal void Validate()
        {
            bool Range(double x, double low, double high) => x >= low && x <= high;
            if (Bars == null || !Range(Response, 0, 3) || !Range(Resistance, .25, 2) || !Range(Retraction, 0, 1)
                || !Range(LengthConstraint, 0, 1) || !Range(EdgeBalance, 0, 1)
                || !Range(InterlockTightness, 0, 1))
                throw new FormatException();
            foreach (var bar in Bars.Values)
                if (bar == null || !Range(bar.Width, .5, 2) || !Range(bar.Tension ?? 0, 0, 1)
                    || (bar.Tint != null && !System.Text.RegularExpressions.Regex.IsMatch(bar.Tint, "^#[0-9a-fA-F]{6}$")))
                    throw new FormatException();
        }
    }
}
