using System.Collections.Concurrent;
using System.Data.OleDb;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.Core;
using static Ledge.Platform.Native;

namespace Ledge.Platform;

/// <summary>The programs in the Start menu.</summary>
internal static class Apps
{
    /// <summary>Everything Start knows, desktop programs and store apps alike. Takes a moment, so not on the interface thread.</summary>
    public static List<PinnedApp> All()
    {
        var apps = new Dictionary<string, PinnedApp>(StringComparer.OrdinalIgnoreCase);
        OnComThread(() =>
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return;
            dynamic shell = Activator.CreateInstance(type)!;
            var folder = shell.NameSpace("shell:AppsFolder");
            if (folder is null) return;
            foreach (var item in folder.Items())
            {
                string name = item.Name, id = Resolve(item.Path);
                // Links to websites and manuals are in there too.
                if (!string.IsNullOrWhiteSpace(name) && !id.Contains("://")) apps.TryAdd(id, new PinnedApp(id, name));
            }
        });
        if (apps.Count == 0)
            foreach (var link in Shortcuts()) apps.TryAdd(link, new PinnedApp(link, Path.GetFileNameWithoutExtension(link)));
        return [.. apps.Values.DistinctBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Some desktop programs are listed as {folder id}\name.exe. With a real path they can be matched to their windows.</summary>
    private static string Resolve(string id)
    {
        var end = id.IndexOf(@"}\", StringComparison.Ordinal);
        if (!id.StartsWith('{') || end < 0 || !Guid.TryParse(id[..(end + 1)], out var folder)) return id;
        if (SHGetKnownFolderPath(folder, 0, 0, out var text) != 0) return id;
        var path = Path.Combine(Marshal.PtrToStringUni(text) ?? "", id[(end + 2)..]);
        Marshal.FreeCoTaskMem(text);
        return File.Exists(path) ? path : id;
    }

    private static IEnumerable<string> Shortcuts()
        => new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs }
            .Select(Environment.GetFolderPath).Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }));

    /// <summary>What is pinned to the Windows taskbar, as a start for our own pins.</summary>
    public static List<PinnedApp> TaskbarPins()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        var pins = new List<PinnedApp>();
        if (!Directory.Exists(folder)) return pins;
        OnComThread(() =>
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null) return;
            dynamic shell = Activator.CreateInstance(type)!;
            foreach (var link in Directory.GetFiles(folder, "*.lnk"))
            {
                string target = shell.CreateShortcut(link).TargetPath;
                pins.Add(new PinnedApp(File.Exists(target) ? target : link, Path.GetFileNameWithoutExtension(link)));
            }
        });
        return pins;
    }

    private static void OnComThread(Action work)
    {
        var thread = new Thread(() =>
        {
            try { work(); }
            catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or IOException) { Log.Write("apps", e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    public static void Launch(string id, bool asAdministrator = false)
    {
        var isFile = Path.IsPathFullyQualified(id);
        var start = isFile
            ? new ProcessStartInfo(id) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(id) }
            : new ProcessStartInfo(@"shell:AppsFolder\" + id) { UseShellExecute = true };
        if (asAdministrator) start.Verb = "runas";
        Open(start);
    }

    public static void Open(Uri url)
    {
        if (url.Scheme is "http" or "https") Open(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
    }

    public static void OpenFile(string path) => Open(new ProcessStartInfo(path) { UseShellExecute = true });

    public static void ShowInFolder(string path)
    {
        // Quotes cannot be part of a file name, so the path cannot break out of its argument.
        if (!path.Contains('"')) Open(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    /// <summary>A page of the Windows settings, such as <c>network-wifi</c>.</summary>
    public static void OpenSettings(string page) => Open(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true });

    public static void OpenSnip() => Open(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });

    private static void Open(ProcessStartInfo start)
    {
        try { Process.Start(start)?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { Log.Write("open", e); }
    }

    /// <summary>Asks the index Windows keeps. Folders that are not indexed are not found.</summary>
    public static List<string> FindFiles(string query, int most)
    {
        var found = new List<string>();
        // The index has no parameters, so only characters that cannot end a string get through.
        var safe = new string([.. query.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.')]).Trim();
        if (safe.Length < 2) return found;
        try
        {
            using var connection = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows'");
            connection.Open();
            using var command = new OleDbCommand($"SELECT TOP {most} System.ItemPathDisplay FROM SystemIndex WHERE scope='file:' AND System.FileName LIKE '%{safe}%' ORDER BY System.DateModified DESC", connection);
            command.CommandTimeout = 3;
            using var reader = command.ExecuteReader();
            while (reader.Read())
                if (reader[0] is string path) found.Add(path);
        }
        catch (Exception e) when (e is OleDbException or InvalidOperationException or COMException)
        {
            Log.Write("file search", e);
        }
        return found;
    }
}

/// <summary>Icons of programs and files, remembered after the first time.</summary>
internal static class Icons
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Get(string id) => Cache.GetOrAdd(id, Load);
    public static void Put(string id, ImageSource icon) => Cache[id] = icon;

    private static ImageSource? Load(string id)
    {
        try
        {
            var isFile = Path.IsPathFullyQualified(id);
            return FromShell(isFile ? id : @"shell:AppsFolder\" + id) ?? (isFile ? FromFile(id) : null);
        }
        catch (Exception e) when (e is COMException or ArgumentException or InvalidCastException or NotImplementedException)
        {
            return null;
        }
    }

    private static ImageSource? FromShell(string name)
    {
        const int iconOnly = 4;
        if (SHCreateItemFromParsingName(name, 0, typeof(IShellItemImageFactory).GUID, out var item) != 0 || item is not IShellItemImageFactory factory) return null;
        try
        {
            if (factory.GetImage(new Native.Size { Width = 64, Height = 64 }, iconOnly, out var bitmap) != 0 || bitmap == 0) return null;
            try { return Copy(bitmap); }
            finally { DeleteObject(bitmap); }
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }

    /// <summary>WPF's own conversion throws the transparency away.</summary>
    private static BitmapSource? Copy(nint bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BitmapData>(), out var data) == 0) return null;
        // A negative height asks for the top row first.
        var header = new BitmapHeader { Size = Marshal.SizeOf<BitmapHeader>(), Width = data.Width, Height = -data.Height, Planes = 1, Bits = 32 };
        var pixels = new byte[data.Width * data.Height * 4];
        var dc = GetDC(0);
        var rows = GetDIBits(dc, bitmap, 0, (uint)data.Height, pixels, ref header, 0);
        ReleaseDC(0, dc);
        if (rows == 0) return null;
        // Nothing was drawn at all. There may still be an icon in the file.
        if (!pixels.AsSpan().ContainsAnyExcept((byte)0)) return null;
        // Icons from before Windows XP have no transparency at all, which would make them invisible.
        var format = Transparency.Of(pixels) switch { Alpha.None => PixelFormats.Bgr32, Alpha.Straight => PixelFormats.Bgra32, _ => PixelFormats.Pbgra32 };
        var image = BitmapSource.Create(data.Width, data.Height, 96, 96, format, null, pixels, data.Width * 4);
        image.Freeze();
        return image;
    }

    private static ImageSource? FromFile(string path)
    {
        const uint icon = 0x100;
        var info = new FileInfoData { DisplayName = "", TypeName = "" };
        if (SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<FileInfoData>(), icon) == 0 || info.Icon == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            DestroyIcon(info.Icon);
        }
    }
}

/// <summary>A small file with what went wrong. It never holds what was typed, copied or searched for.</summary>
internal static class Log
{
    private const long Largest = 256 * 1024;
    private static readonly Lock Gate = new();

    public static void Write(string where, Exception e)
    {
        lock (Gate)
        {
            try
            {
                var path = Path.Combine(AppFolders.Data, "ledge.log");
                Directory.CreateDirectory(AppFolders.Data);
                if (File.Exists(path) && new FileInfo(path).Length > Largest) File.Move(path, path + ".old", true);
                // Messages can quote what the user typed, except those about our own markup.
                var about = e is System.Windows.Markup.XamlParseException ? $"\n{e.Message} {e.InnerException?.Message}" : "";
                File.AppendAllText(path, $"{DateTime.Now:s} {where}: {e.GetType().Name} 0x{e.HResult:X8}{about}\n{e.StackTrace}\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
