using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Windows.Devices.Radios;
using static Ledge.Platform.Native;

namespace Ledge.Platform;

internal sealed record Load(double Cpu, double Memory, double MemoryUsedGb, double MemoryTotalGb, double DiskUsed, double DiskFreeGb, double Down, double Up, double? Temperature);

/// <summary>Processor, memory, disk, network and temperature. Everything here works without administrator rights.</summary>
internal sealed class LoadMeter : IDisposable
{
    private long _idle, _busy, _received, _sent;
    private DateTime _at;
    private nint _query, _thermal;

    public LoadMeter()
    {
        // Many desktop boards do not report this zone, and then there is nothing to show.
        if (PdhOpenQuery(null, 0, out _query) == 0 && PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\Temperature", 0, out _thermal) != 0) _thermal = 0;
    }

    public Load Read()
    {
        GetSystemTimes(out var idle, out var kernel, out var user);
        // Kernel time includes idle time.
        var total = kernel + user;
        var (idleStep, totalStep) = (idle - _idle, total - _busy);
        var cpu = _busy == 0 || totalStep <= 0 ? 0 : Math.Clamp(1 - (double)idleStep / totalStep, 0, 1);
        (_idle, _busy) = (idle, total);

        var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref memory);
        const double gb = 1 << 30;
        var used = memory.TotalPhysical - memory.FreePhysical;

        var (diskUsed, diskFree) = Disk();
        var (down, up) = Network();
        return new Load(cpu, memory.Load / 100.0, used / gb, memory.TotalPhysical / gb, diskUsed, diskFree, down, up, Temperature());
    }

    private static (double Used, double FreeGb) Disk()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C");
            return (1 - (double)drive.AvailableFreeSpace / drive.TotalSize, drive.AvailableFreeSpace / (double)(1 << 30));
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return (0, 0);
        }
    }

    private (double Down, double Up) Network()
    {
        long received = 0, sent = 0;
        try
        {
            // Only adapters with a gateway, or virtual switches would count the same bytes again.
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel
                    || adapter.GetIPProperties().GatewayAddresses.Count == 0) continue;
                var bytes = adapter.GetIPStatistics();
                received += bytes.BytesReceived;
                sent += bytes.BytesSent;
            }
        }
        catch (NetworkInformationException)
        {
            return (0, 0);
        }
        var now = DateTime.UtcNow;
        var seconds = (now - _at).TotalSeconds;
        // The first reading, and one right after an adapter came or went, say nothing about speed.
        var known = _at != default && seconds > 0 && received >= _received && sent >= _sent && _received > 0;
        var result = known ? ((received - _received) / seconds, (sent - _sent) / seconds) : (0, 0);
        (_received, _sent, _at) = (received, sent, now);
        return result;
    }

    private double? Temperature()
    {
        const uint asDouble = 0x200;
        if (_thermal == 0 || PdhCollectQueryData(_query) != 0 || PdhGetFormattedCounterValue(_thermal, asDouble, 0, out var kelvin) != 0) return null;
        var celsius = kelvin.Value - 273.15;
        return celsius is > 5 and < 125 ? celsius : null;
    }

    public void Dispose()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _query = _thermal = 0;
    }
}

internal static class Power
{
    public static double MemoryGb()
    {
        var memory = new MemoryStatus { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref memory) ? memory.TotalPhysical / (double)(1 << 30) : 0;
    }

    /// <summary>Null on a computer without a battery.</summary>
    public static (int Percent, bool Charging)? Battery()
    {
        const byte none = 128, unknown = 255;
        if (!GetSystemPowerStatus(out var status) || status.Flags == unknown || (status.Flags & none) != 0 || status.Percent > 100) return null;
        return (status.Percent, status.OnLine == 1);
    }
}

/// <summary>Brightness of a laptop's own screen. Monitors on a cable are not covered.</summary>
internal static class Brightness
{
    public static int? Get()
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
            using var results = search.Get();
            foreach (var screen in results)
                using (screen) return Convert.ToInt32(screen["CurrentBrightness"]);
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException or PlatformNotSupportedException) { }
        return null;
    }

    public static void Set(int percent)
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
            using var results = search.Get();
            foreach (ManagementObject screen in results.Cast<ManagementObject>())
                using (screen) screen.InvokeMethod("WmiSetBrightness", [1u, (byte)Math.Clamp(percent, 0, 100)]);
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { Log.Write("brightness", e); }
    }
}

/// <summary>Turns Wi-Fi and Bluetooth on and off.</summary>
internal static class RadioSwitch
{
    /// <summary>Null when the computer has no such radio.</summary>
    public static async Task<bool?> IsOnAsync(RadioKind kind)
    {
        try { return (await FindAsync(kind))?.State is { } state ? state == RadioState.On : null; }
        catch (Exception e) { Log.Write("radio", e); return null; }
    }

    public static async Task SetAsync(RadioKind kind, bool on)
    {
        try
        {
            if (await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed && await FindAsync(kind) is { } radio)
                await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
        }
        catch (Exception e) { Log.Write("radio", e); }
    }

    private static async Task<Radio?> FindAsync(RadioKind kind) => (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == kind);
}
