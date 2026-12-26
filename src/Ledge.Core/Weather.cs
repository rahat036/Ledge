using System.Globalization;
using System.Text.Json;

namespace Ledge.Core;

public enum Sky { Clear, PartlyCloudy, Cloudy, Fog, Rain, Snow, Storm }

public sealed record HourForecast(DateTime Time, double Temperature, Sky Sky, int RainChance);
public sealed record DayForecast(DateTime Date, double High, double Low, Sky Sky);

/// <summary>Temperatures are in °C and wind in km/h; the interface converts them.</summary>
public sealed record WeatherReport(string Place, double Temperature, double FeelsLike, int Humidity, double Wind, int Code, bool IsDay, IReadOnlyList<HourForecast> Hours, IReadOnlyList<DayForecast> Days)
{
    public Sky Sky => WeatherCodes.Sky(Code);
    public string Description => WeatherCodes.Describe(Code);
}

/// <summary>Weather codes of the World Meteorological Organization, as Open-Meteo uses them.</summary>
public static class WeatherCodes
{
    public static Sky Sky(int code) => code switch
    {
        0 or 1 => Core.Sky.Clear,
        2 => Core.Sky.PartlyCloudy,
        45 or 48 => Core.Sky.Fog,
        (>= 51 and <= 67) or (>= 80 and <= 82) => Core.Sky.Rain,
        (>= 71 and <= 77) or 85 or 86 => Core.Sky.Snow,
        >= 95 and <= 99 => Core.Sky.Storm,
        _ => Core.Sky.Cloudy,
    };

    public static string Describe(int code) => code switch
    {
        0 => "Clear",
        1 => "Mostly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        >= 51 and <= 57 => "Drizzle",
        61 or 80 => "Light rain",
        63 or 81 => "Rain",
        65 or 82 => "Heavy rain",
        66 or 67 => "Freezing rain",
        71 or 85 => "Light snow",
        73 => "Snow",
        75 or 86 => "Heavy snow",
        77 => "Snow grains",
        >= 95 and <= 99 => "Thunderstorm",
        _ => "Unknown",
    };
}

/// <summary>Asks Open-Meteo, which needs no account or key. It learns the coordinates and the place that is typed, nothing else.</summary>
public sealed class WeatherClient(HttpClient http)
{
    public async Task<IReadOnlyList<Place>> FindPlacesAsync(string name, CancellationToken cancel = default)
    {
        if (name.Trim().Length < 2) return [];
        return ParsePlaces(await http.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?count=6&language=en&name={Uri.EscapeDataString(name.Trim())}", cancel));
    }

    public async Task<WeatherReport> GetAsync(Place place, CancellationToken cancel = default)
    {
        // Two decimals are about a kilometre: enough for weather, and no more than the service needs to know.
        var url = string.Create(CultureInfo.InvariantCulture, $"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude:0.##}&longitude={place.Longitude:0.##}")
            + "&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day"
            + "&hourly=temperature_2m,weather_code,precipitation_probability&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=6";
        return ParseReport(await http.GetStringAsync(url, cancel), place.Name);
    }

    public static IReadOnlyList<Place> ParsePlaces(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("results", out var results)) return [];
        return [.. results.EnumerateArray().Select(r =>
        {
            var parts = new[] { "name", "admin1", "country" }.Select(k => r.TryGetProperty(k, out var v) ? v.GetString() : null).Where(s => !string.IsNullOrEmpty(s)).Distinct();
            return new Place(string.Join(", ", parts), r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
        })];
    }

    public static WeatherReport ParseReport(string json, string place)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var current = root.GetProperty("current");
        var now = Time(current.GetProperty("time"));

        var hourly = root.GetProperty("hourly");
        var hours = hourly.GetProperty("time").EnumerateArray()
            .Select((t, i) => new HourForecast(Time(t), Number(hourly, "temperature_2m", i), WeatherCodes.Sky((int)Number(hourly, "weather_code", i)), (int)Number(hourly, "precipitation_probability", i)))
            .Where(h => h.Time > now).Take(12).ToList();

        var daily = root.GetProperty("daily");
        var days = daily.GetProperty("time").EnumerateArray()
            .Select((t, i) => new DayForecast(Time(t), Number(daily, "temperature_2m_max", i), Number(daily, "temperature_2m_min", i), WeatherCodes.Sky((int)Number(daily, "weather_code", i))))
            .ToList();

        return new WeatherReport(place, current.GetProperty("temperature_2m").GetDouble(), current.GetProperty("apparent_temperature").GetDouble(),
            (int)current.GetProperty("relative_humidity_2m").GetDouble(), current.GetProperty("wind_speed_10m").GetDouble(),
            current.GetProperty("weather_code").GetInt32(), current.GetProperty("is_day").GetInt32() == 1, hours, days);
    }

    private static DateTime Time(JsonElement e) => DateTime.Parse(e.GetString()!, CultureInfo.InvariantCulture);

    // Open-Meteo sends null for hours it has no value for.
    private static double Number(JsonElement parent, string key, int index)
        => parent.GetProperty(key)[index] is { ValueKind: JsonValueKind.Number } n ? n.GetDouble() : 0;
}
