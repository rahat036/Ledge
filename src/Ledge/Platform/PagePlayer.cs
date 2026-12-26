using System.Runtime.InteropServices;
using Ledge.Core;

namespace Ledge.Platform;

/// <summary>A player that Windows does not know, reached through its window.</summary>
internal interface IWindowPlayer : IPlayer
{
    string Kind { get; }
    bool CanNext { get; }
    bool CanPrevious { get; }
    Task<bool> NextAsync();
    Task<bool> PreviousAsync();
}

/// <summary>
/// Some browsers do not tell Windows what they play, and then its media keys lead nowhere. This presses the buttons
/// of the YouTube page instead, through the interface that screen readers use. The pointer and the keyboard stay
/// where they are, and the browser does not have to be in front.
/// </summary>
internal sealed class PagePlayer : IWindowPlayer
{
    private readonly IPageButton _play;
    private readonly IPageButton? _next, _previous;
    private bool _pressed;

    private PagePlayer(string kind, IPageButton play, IPageButton? next, IPageButton? previous) => (Kind, _play, _next, _previous) = (kind, play, next, previous);

    public string Kind { get; }
    public bool CanNext => _next is not null;
    public bool CanPrevious => _previous is not null;

    /// <summary>The button says what it would do, so "Pause" means that it plays.</summary>
    public bool? Playing => _play.Name is { } name ? Players.ButtonMeansPlaying(name) : null;

    /// <summary>Whether the page still has this button.</summary>
    public bool IsAlive => _play.Name is { Length: > 0 };

    public Task<bool> SetAsync(bool playing)
    {
        _pressed = false;
        if (Playing is null) return Task.FromResult(false);
        return Task.FromResult(_pressed = _play.Press());
    }

    /// <summary>There is only one button for both, so one press is enough.</summary>
    public Task<bool> ToggleAsync() => Task.FromResult(!_pressed && _play.Press());
    public Task<bool> NextAsync() => Task.FromResult(_next is not null && _next.Press());
    public Task<bool> PreviousAsync() => Task.FromResult(_previous is not null && _previous.Press());

    /// <summary>
    /// Looks for the player on the page that a browser window shows. The first time a browser is asked it has yet to
    /// prepare the answer, so finding nothing does not mean there is nothing.
    /// </summary>
    public static PagePlayer? Find(nint window)
    {
        if (PageButtons.Find(window) is { } found) return new PagePlayer("page", found.Play, found.Next, found.Previous);
        return FindNewer(window);
    }

    /// <summary>The same with UI Automation, for browsers that have only that. It also knows the ids and classes of the page.</summary>
    private static PagePlayer? FindNewer(nint window)
    {
        var automation = (Automation)new AutomationClass();
        if (automation.ElementFromHandle(window, out var browser) != 0 || browser is null) return null;

        static PagePlayer Made(Element play, Element? next, Element? previous)
            => new("page, newer way", new Button(play), next is null ? null : new Button(next), previous is null ? null : new Button(previous));

        // YouTube, and YouTube Music.
        if (First(automation, browser, "movie_player") is { } player)
        {
            var buttons = All(automation, player);
            Element? With(string name) => buttons.Find(b => b.Class.Split(' ').Contains(name)).Element;
            if (With("ytp-play-button") is { } play) return Made(play, With("ytp-next-button"), With("ytp-prev-button"));
        }
        if (First(automation, browser, "play-pause-button") is { } music)
        {
            var buttons = All(automation, browser);
            Element? With(string name) => buttons.Find(b => b.Class.Split(' ').Contains(name)).Element;
            return Made(Inner(automation, music), Inner(automation, With("next-button")), Inner(automation, With("previous-button")));
        }
        return null;
    }

    private sealed class Button(Element element) : IPageButton
    {
        public string? Name
        {
            get
            {
                try { return element.GetCurrentPropertyValue(NameProperty, out var value) == 0 ? value as string ?? "" : null; }
                catch (COMException) { return null; }
            }
        }

        public bool Press()
        {
            try { return element.GetCurrentPattern(InvokePattern, out var pattern) == 0 && pattern is Invokable button && button.Invoke() == 0; }
            catch (COMException) { return false; }
        }
    }

    private static Element? First(Automation automation, Element below, string id)
        => automation.CreatePropertyCondition(IdProperty, id, out var condition) == 0 && below.FindFirst(Descendants, condition!, out var found) == 0 ? found : null;

    private static List<(Element? Element, string Class)> All(Automation automation, Element below)
    {
        var all = new List<(Element?, string)>();
        // The class is fetched along with the elements. Asking for each on its own takes a long time on a large page.
        if (automation.CreateCacheRequest(out var cache) != 0 || cache!.AddProperty(ClassProperty) != 0) return all;
        if (automation.CreateTrueCondition(out var any) != 0 || below.FindAllBuildCache(Descendants, any!, cache, out var found) != 0 || found is null) return all;
        found.GetLength(out var count);
        for (var i = 0; i < count; i++)
            if (found.GetElement(i, out var element) == 0 && element is not null && element.GetCachedPropertyValue(ClassProperty, out var name) == 0)
                all.Add((element, name as string ?? ""));
        return all;
    }

    /// <summary>The thing to press may lie inside the one that has the name.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(element))]
    private static Element? Inner(Automation automation, Element? element)
    {
        const int buttonType = 50000;
        if (element is null || Has(element, InvokePattern)) return element;
        return automation.CreatePropertyCondition(TypeProperty, buttonType, out var condition) == 0 && element.FindFirst(Descendants, condition!, out var inner) == 0 && inner is not null ? inner : element;
    }

    private static bool Has(Element element, int pattern) => element.GetCurrentPattern(pattern, out var found) == 0 && found is not null;

    // ---- UI Automation. Only the first methods of each interface, in their order.

    private const int Descendants = 4, InvokePattern = 10000;
    private const int TypeProperty = 30003, NameProperty = 30005, IdProperty = 30011, ClassProperty = 30012;

    [ComImport, Guid("FF48DBA4-60EF-4201-AA87-54103EEF594E")]
    private class AutomationClass;

    [ComImport, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Automation
    {
        [PreserveSig] int CompareElements(nint a, nint b, out int same);
        [PreserveSig] int CompareRuntimeIds(nint a, nint b, out int same);
        [PreserveSig] int GetRootElement(out nint element);
        [PreserveSig] int ElementFromHandle(nint window, out Element? element);
        [PreserveSig] int ElementFromPoint(Native.Point point, out nint element);
        [PreserveSig] int GetFocusedElement(out nint element);
        [PreserveSig] int GetRootElementBuildCache(nint cache, out nint element);
        [PreserveSig] int ElementFromHandleBuildCache(nint window, nint cache, out nint element);
        [PreserveSig] int ElementFromPointBuildCache(Native.Point point, nint cache, out nint element);
        [PreserveSig] int GetFocusedElementBuildCache(nint cache, out nint element);
        [PreserveSig] int CreateTreeWalker(nint condition, out nint walker);
        [PreserveSig] int GetControlViewWalker(out nint walker);
        [PreserveSig] int GetContentViewWalker(out nint walker);
        [PreserveSig] int GetRawViewWalker(out nint walker);
        [PreserveSig] int GetRawViewCondition(out nint condition);
        [PreserveSig] int GetControlViewCondition(out nint condition);
        [PreserveSig] int GetContentViewCondition(out nint condition);
        [PreserveSig] int CreateCacheRequest(out CacheRequest? cache);
        [PreserveSig] int CreateTrueCondition(out Condition? condition);
        [PreserveSig] int CreateFalseCondition(out nint condition);
        [PreserveSig] int CreatePropertyCondition(int property, [MarshalAs(UnmanagedType.Struct)] object value, out Condition? condition);
    }

    [ComImport, Guid("352FFBA8-0973-437C-A61F-F64CAFD81DF9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Condition;

    [ComImport, Guid("B32A92B5-BC25-4078-9C08-D7EE95C48E03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface CacheRequest
    {
        [PreserveSig] int AddProperty(int property);
    }

    [ComImport, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Element
    {
        [PreserveSig] int SetFocus();
        [PreserveSig] int GetRuntimeId(out nint id);
        [PreserveSig] int FindFirst(int scope, Condition condition, out Element? found);
        [PreserveSig] int FindAll(int scope, Condition condition, out Elements? found);
        [PreserveSig] int FindFirstBuildCache(int scope, Condition condition, CacheRequest cache, out Element? found);
        [PreserveSig] int FindAllBuildCache(int scope, Condition condition, CacheRequest cache, out Elements? found);
        [PreserveSig] int BuildUpdatedCache(CacheRequest cache, out Element? updated);
        [PreserveSig] int GetCurrentPropertyValue(int property, [MarshalAs(UnmanagedType.Struct)] out object? value);
        [PreserveSig] int GetCurrentPropertyValueEx(int property, int ignoreDefault, [MarshalAs(UnmanagedType.Struct)] out object? value);
        [PreserveSig] int GetCachedPropertyValue(int property, [MarshalAs(UnmanagedType.Struct)] out object? value);
        [PreserveSig] int GetCachedPropertyValueEx(int property, int ignoreDefault, [MarshalAs(UnmanagedType.Struct)] out object? value);
        [PreserveSig] int GetCurrentPatternAs(int pattern, in Guid id, out nint found);
        [PreserveSig] int GetCachedPatternAs(int pattern, in Guid id, out nint found);
        [PreserveSig] int GetCurrentPattern(int pattern, [MarshalAs(UnmanagedType.IUnknown)] out object? found);
    }

    [ComImport, Guid("14314595-B4BC-4055-95F2-58F2E42C9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Elements
    {
        [PreserveSig] int GetLength(out int count);
        [PreserveSig] int GetElement(int index, out Element? element);
    }

    [ComImport, Guid("FB377FBE-8EA6-46D5-9C73-6499642D3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface Invokable
    {
        [PreserveSig] int Invoke();
    }
}
