using System.Globalization;
using System.Text.RegularExpressions;

namespace Ledge.Core;

/// <summary>Converts units typed into search, such as <c>20 c in f</c> or <c>5 miles to km</c>.</summary>
public static partial class UnitConverter
{
    private sealed record Unit(string Kind, string Symbol, double Factor, double Offset = 0);

    private static readonly Dictionary<string, Unit> Units = Build();

    private static Dictionary<string, Unit> Build()
    {
        var units = new Dictionary<string, Unit>(StringComparer.OrdinalIgnoreCase);
        void Add(Unit unit, params string[] names)
        {
            foreach (var name in names) units[name] = unit;
        }

        // Value in the base unit = (value + Offset) * Factor. Bases: kelvin, metre, gram, litre, byte, metre per second.
        Add(new("temperature", "°C", 1, 273.15), "c", "°c", "celsius");
        Add(new("temperature", "°F", 5.0 / 9, 459.67), "f", "°f", "fahrenheit");
        Add(new("temperature", "K", 1), "k", "kelvin");

        Add(new("length", "mm", 0.001), "mm");
        Add(new("length", "cm", 0.01), "cm");
        Add(new("length", "m", 1), "m", "metre", "metres", "meter", "meters");
        Add(new("length", "km", 1000), "km");
        Add(new("length", "in", 0.0254), "in", "inch", "inches");
        Add(new("length", "ft", 0.3048), "ft", "foot", "feet");
        Add(new("length", "mi", 1609.344), "mi", "mile", "miles");

        Add(new("weight", "g", 1), "g", "gram", "grams");
        Add(new("weight", "kg", 1000), "kg");
        Add(new("weight", "oz", 28.349523125), "oz", "ounce", "ounces");
        Add(new("weight", "lb", 453.59237), "lb", "lbs", "pound", "pounds");

        Add(new("volume", "ml", 0.001), "ml");
        Add(new("volume", "l", 1), "l", "litre", "litres", "liter", "liters");

        Add(new("data", "KB", 1e3), "kb");
        Add(new("data", "MB", 1e6), "mb");
        Add(new("data", "GB", 1e9), "gb");
        Add(new("data", "TB", 1e12), "tb");
        Add(new("data", "MiB", 1 << 20), "mib");
        Add(new("data", "GiB", 1 << 30), "gib");

        Add(new("speed", "km/h", 1 / 3.6), "km/h", "kmh", "kph");
        Add(new("speed", "mph", 0.44704), "mph");
        Add(new("speed", "m/s", 1), "m/s");
        return units;
    }

    [GeneratedRegex(@"^\s*(-?\d+(?:[.,]\d+)?)\s*([a-z°/]+)\s+(?:in|to|as)\s+([a-z°/]+)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public static bool TryConvert(string input, out string result)
    {
        result = "";
        var match = Pattern().Match(input);
        if (!match.Success
            || !Units.TryGetValue(match.Groups[2].Value, out var from)
            || !Units.TryGetValue(match.Groups[3].Value, out var to)
            || from.Kind != to.Kind
            || !double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return false;

        var converted = (value + from.Offset) * from.Factor / to.Factor - to.Offset;
        result = $"{Math.Round(converted, 4).ToString("#,##0.####", CultureInfo.InvariantCulture)} {to.Symbol}";
        return true;
    }
}
