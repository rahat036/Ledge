using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ledge.Core;

namespace Ledge.Platform;

/// <summary>Encrypts with the key Windows keeps for this user. Another user, or somebody with only the disk, cannot read it.</summary>
internal sealed class UserProtector : IProtector
{
    private static readonly byte[] Purpose = "Ledge clipboard"u8.ToArray();
    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, Purpose, DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, Purpose, DataProtectionScope.CurrentUser);
}

/// <summary>Keeps the clipboard history and its pictures, both encrypted.</summary>
internal sealed class ClipboardWatcher : IDisposable
{
    private readonly UserProtector _protector = new();
    private readonly JsonFile<ClipboardHistory> _file;
    private readonly HwndSource _window;
    private readonly DispatcherTimer _settle;
    private readonly Dictionary<string, BitmapSource?> _thumbnails = [];

    public ClipboardHistory History { get; }
    public bool Enabled { get; set; }
    public event Action? Changed;

    public ClipboardWatcher(bool enabled)
    {
        Enabled = enabled;
        _file = new JsonFile<ClipboardHistory>(Path.Combine(AppFolders.Data, "clipboard.dat"), _protector);
        History = _file.Load();
        // One copy causes several messages, and the program that copied may still be busy with it.
        _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _settle.Tick += (_, _) => { _settle.Stop(); Take(); };
        var messageOnly = new HwndSourceParameters("Ledge clipboard") { ParentWindow = -3, WindowStyle = 0 };
        _window = new HwndSource(messageOnly);
        _window.AddHook(OnMessage);
        Native.AddClipboardFormatListener(_window.Handle);
    }

    private nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message == Native.WM_CLIPBOARDUPDATE && Enabled)
        {
            _settle.Stop();
            _settle.Start();
        }
        return 0;
    }

    private void Take()
    {
        if (!Enabled) return;
        try
        {
            var data = Clipboard.GetDataObject();
            if (data is null || IsPrivate(data)) return;
            var now = DateTimeOffset.Now;
            List<string> gone = [];
            if (data.GetData(DataFormats.FileDrop) is string[] files) gone = History.AddFiles(files, now);
            else if (data.GetData(DataFormats.UnicodeText) is string text) gone = History.AddText(text, now);
            else if (data.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } image) gone = TakeImage(image, now);
            else return;
            Forget(gone);
            Save();
        }
        catch (Exception e) when (e is COMException or ExternalException or OutOfMemoryException or IOException or UnauthorizedAccessException)
        {
            Log.Write("clipboard", e);
        }
    }

    private List<string> TakeImage(BitmapSource image, DateTimeOffset now)
    {
        const int largest = 40_000_000;
        if ((long)image.PixelWidth * image.PixelHeight > largest) return [];
        var png = Pictures.ToPng(image);
        var name = Convert.ToHexStringLower(SHA256.HashData(png))[..32];
        if (!File.Exists(PathOf(name))) SafeFile.Write(PathOf(name), _protector.Protect(png));
        return History.AddImage(name, $"{image.PixelWidth} × {image.PixelHeight}", now);
    }

    /// <summary>Password managers mark what they copy. Windows honours the same marks for its own history.</summary>
    private static bool IsPrivate(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || data.GetDataPresent("Clipboard Viewer Ignore")) return true;
        return data.GetData("CanIncludeInClipboardHistory") is MemoryStream { Length: >= 1 } allowed && allowed.ReadByte() == 0;
    }

    private static string PathOf(string image) => Path.Combine(AppFolders.Pictures, image + ".dat");

    public BitmapSource? Image(string name, int width)
    {
        if (width > 0 && _thumbnails.TryGetValue(name, out var known)) return known;
        BitmapSource? image = null;
        try { image = Pictures.Decode(_protector.Unprotect(File.ReadAllBytes(PathOf(name))), width); }
        catch (Exception e) when (e is IOException or CryptographicException) { Log.Write("clipboard picture", e); }
        if (width > 0) _thumbnails[name] = image;
        return image;
    }

    /// <summary>Puts an entry back on the clipboard. It moves to the top of the list like anything else that is copied.</summary>
    public bool Copy(Clip clip)
    {
        try
        {
            switch (clip.Kind)
            {
                case ClipKind.Files:
                    var paths = new System.Collections.Specialized.StringCollection();
                    paths.AddRange(clip.Text.Split('\n'));
                    Clipboard.SetFileDropList(paths);
                    break;
                case ClipKind.Image:
                    if (clip.Image is null || Image(clip.Image, 0) is not { } image) return false;
                    Clipboard.SetImage(image);
                    break;
                default:
                    Clipboard.SetText(clip.Text);
                    break;
            }
            return true;
        }
        catch (Exception e) when (e is COMException or ExternalException)
        {
            // Another program holds the clipboard.
            Log.Write("clipboard", e);
            return false;
        }
    }

    public void Remove(Clip clip)
    {
        if (History.Remove(clip.Id) is { } image) Forget([image]);
        Save();
    }

    public void TogglePin(Clip clip)
    {
        clip.Pinned = !clip.Pinned;
        Save();
    }

    public void Clear()
    {
        Forget(History.Clear());
        Save();
    }

    private void Forget(List<string> images)
    {
        foreach (var image in images)
        {
            _thumbnails.Remove(image);
            try { File.Delete(PathOf(image)); }
            catch (IOException e) { Log.Write("clipboard picture", e); }
        }
    }

    private void Save()
    {
        try { _file.Save(History); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("clipboard", e); }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _settle.Stop();
        Native.RemoveClipboardFormatListener(_window.Handle);
        _window.Dispose();
    }
}
