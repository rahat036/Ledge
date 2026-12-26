using System.Runtime.InteropServices;

namespace Ledge.Platform;

internal sealed record AppVolume(uint Process, string Name, string Path, float Level, bool Muted);

/// <summary>The volume of the default output and of each program that plays something.</summary>
internal static class Audio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint states, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, [MarshalAs(UnmanagedType.Interface)] out IDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(in Guid id, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(nint notify);
        [PreserveSig] int UnregisterControlChangeNotify(nint notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float decibels, nint context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, nint context);
        [PreserveSig] int GetMasterVolumeLevel(out float decibels);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibels, nint context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, nint context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibels);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, nint context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionManager
    {
        [PreserveSig] int GetAudioSessionControl(nint id, uint flags, out nint control);
        [PreserveSig] int GetSimpleAudioVolume(nint id, uint flags, out nint volume);
        [PreserveSig] int GetSessionEnumerator([MarshalAs(UnmanagedType.Interface)] out ISessionEnumerator? sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object? session);
    }

    // IAudioSessionControl2, with the methods of the interface it extends in front.
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISessionControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out nint name);
        [PreserveSig] int SetDisplayName(nint name, nint context);
        [PreserveSig] int GetIconPath(out nint path);
        [PreserveSig] int SetIconPath(nint path, nint context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(in Guid group, nint context);
        [PreserveSig] int RegisterNotification(nint events);
        [PreserveSig] int UnregisterNotification(nint events);
        [PreserveSig] int GetSessionIdentifier(out nint id);
        [PreserveSig] int GetSessionInstanceIdentifier(out nint id);
        [PreserveSig] int GetProcessId(out uint process);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleVolume
    {
        [PreserveSig] int SetMasterVolume(float level, nint context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, nint context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }

    /// <summary>The default output is looked up each time, because it changes when headphones are plugged in.</summary>
    private static T? Open<T>() where T : class
    {
        const int output = 0, multimedia = 1;
        const uint anyContext = 23;
        IDevice? device = null;
        object? enumerator = null;
        try
        {
            enumerator = new DeviceEnumerator();
            if (((IDeviceEnumerator)enumerator).GetDefaultAudioEndpoint(output, multimedia, out device) != 0 || device is null) return null;
            return device.Activate(typeof(T).GUID, anyContext, 0, out var instance) == 0 ? instance as T : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return null;
        }
        finally
        {
            Release(device);
            Release(enumerator);
        }
    }

    private static void Release(object? instance)
    {
        if (instance is not null) Marshal.ReleaseComObject(instance);
    }

    /// <summary>Null when there is no sound output.</summary>
    public static (float Level, bool Muted)? Get()
    {
        var volume = Open<IEndpointVolume>();
        if (volume is null) return null;
        try
        {
            return volume.GetMasterVolumeLevelScalar(out var level) == 0 && volume.GetMute(out var muted) == 0 ? (level, muted) : null;
        }
        finally
        {
            Release(volume);
        }
    }

    public static void Set(float level) => With<IEndpointVolume>(v => v.SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 1), 0));
    public static void SetMuted(bool muted) => With<IEndpointVolume>(v => v.SetMute(muted, 0));

    private static void With<T>(Action<T> use) where T : class
    {
        var instance = Open<T>();
        if (instance is null) return;
        try { use(instance); }
        finally { Release(instance); }
    }

    public static List<AppVolume> Mixer()
    {
        var apps = new Dictionary<uint, AppVolume>();
        ForEachSession((process, volume) =>
        {
            if (process == 0 || apps.ContainsKey(process)) return;
            var path = Native.PathOfProcess(process);
            if (path is null) return;
            volume.GetMasterVolume(out var level);
            volume.GetMute(out var muted);
            apps[process] = new AppVolume(process, NameOf(path), path, level, muted);
        });
        return [.. apps.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The programs that make a sound right now.</summary>
    public static HashSet<string> Sounding()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ForEachSession((process, _) => { if (process != 0 && Native.PathOfProcess(process) is { } path) paths.Add(path); }, soundingOnly: true);
        return paths;
    }

    private static string NameOf(string path)
    {
        try
        {
            var name = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription;
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        catch (FileNotFoundException) { }
        return Path.GetFileNameWithoutExtension(path);
    }

    public static void SetApp(uint process, float level) => ForEachSession((p, volume) =>
    {
        if (p == process) volume.SetMasterVolume(Math.Clamp(level, 0, 1), 0);
    });

    private static void ForEachSession(Action<uint, ISimpleVolume> use, bool soundingOnly = false) => With<ISessionManager>(manager =>
    {
        if (manager.GetSessionEnumerator(out var sessions) != 0 || sessions is null) return;
        try
        {
            sessions.GetCount(out var count);
            for (var i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var session) != 0 || session is null) continue;
                try
                {
                    const int active = 1, expired = 2;
                    if (session is ISessionControl control && session is ISimpleVolume volume
                        && control.GetState(out var state) == 0 && state != expired && (!soundingOnly || state == active) && control.GetProcessId(out var process) >= 0)
                        use(process, volume);
                }
                finally
                {
                    Release(session);
                }
            }
        }
        finally
        {
            Release(sessions);
        }
    });
}
