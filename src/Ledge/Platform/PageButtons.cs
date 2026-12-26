using System.Diagnostics;
using System.Runtime.InteropServices;
using Accessibility;
using Ledge.Core;

namespace Ledge.Platform;

internal interface IPageButton
{
    /// <summary>Null when the button is gone.</summary>
    string? Name { get; }
    bool Press();
}

/// <summary>
/// Finds the buttons of a player on a web page with Active Accessibility, which every browser on Windows has for
/// screen readers. It knows names, kinds and shortcuts, which is enough: YouTube's play button has the shortcut K
/// in every language.
/// </summary>
internal static class PageButtons
{
    private const int PushButton = 43, Link = 30;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(8);

    private sealed class Button(IAccessible thing) : IPageButton
    {
        public string? Name
        {
            get
            {
                try { return thing.get_accName(0) ?? ""; }
                catch (Exception e) when (IsGone(e)) { return null; }
            }
        }

        /// <summary>
        /// Chromium prepares the actions of a page only after somebody has asked for one. Until then it accepts a
        /// press and does nothing.
        /// </summary>
        private void Prepare()
        {
            for (var i = 0; i < 15 && Get(() => thing.get_accDefaultAction(0)).Length == 0; i++) Thread.Sleep(100);
        }

        public bool Press()
        {
            try
            {
                Prepare();
                thing.accDoDefaultAction(0);
                return true;
            }
            catch (Exception e) when (IsGone(e)) { return false; }
        }
    }

    private static bool IsGone(Exception e) => e is COMException or ArgumentException or InvalidCastException or NotImplementedException or UnauthorizedAccessException or InvalidOperationException;

    public static (IPageButton Play, IPageButton? Next, IPageButton? Previous)? Find(nint browser)
    {
        foreach (var page in Pages(browser))
        {
            if (PageOf(page) is not { } root) continue;
            var clock = Stopwatch.StartNew();
            foreach (var (thing, siblings, index) in Everything(root, clock))
            {
                if (RoleOf(thing) != PushButton) continue;
                var name = Get(() => thing.get_accName(0));
                if (Players.IsPlayButton(name, Get(() => thing.get_accKeyboardShortcut(0))))
                {
                    // So that the first press need not wait for it.
                    Get(() => thing.get_accDefaultAction(0));
                    return (new Button(thing), Beside(siblings, "SHIFT+n"), Beside(siblings, "SHIFT+p"));
                }
                // YouTube Music has no shortcuts in its names, but always the same three in a row.
                if (index > 0 && index + 1 < siblings.Count && name.Length < 24 && Players.ButtonMeansPlaying(name) is not null && RoleOf(siblings[index - 1]) == PushButton && RoleOf(siblings[index + 1]) == PushButton)
                    return (new Button(thing), new Button(siblings[index + 1]), new Button(siblings[index - 1]));
            }
        }
        return null;
    }

    private static Button? Beside(List<IAccessible> siblings, string shortcut)
        => siblings.Find(s => RoleOf(s) is PushButton or Link && (Get(() => s.get_accKeyboardShortcut(0)) + " " + Get(() => s.get_accName(0))).Contains(shortcut, StringComparison.OrdinalIgnoreCase)) is { } found ? new Button(found) : null;

    /// <summary>The parts of a browser window that show a page. Firefox has none of its own for that.</summary>
    private static List<nint> Pages(nint browser)
    {
        var pages = new List<nint>();
        Native.EnumChildWindows(browser, (window, _) =>
        {
            if (Native.IsWindowVisible(window) && Native.ClassOf(window) == "Chrome_RenderWidgetHostHWND") pages.Add(window);
            return true;
        }, 0);
        return pages.Count > 0 ? pages : [browser];
    }

    private static IAccessible? PageOf(nint window)
    {
        const int client = -4;
        // Browsers describe their pages only when something asks that sounds like a screen reader. This is how one sounds.
        const uint getObject = 0x3D, giveUpIfHung = 2;
        Native.SendMessageTimeout(window, getObject, 0, 1, giveUpIfHung, 500, out _);
        var id = typeof(IAccessible).GUID;
        if (AccessibleObjectFromWindow(window, client, in id, out var root) != 0 || root is not IAccessible page) return null;
        Get(() => page.get_accName(0));
        return page;
    }

    /// <summary>All there is on a page, in the order it is read, with its neighbours.</summary>
    private static IEnumerable<(IAccessible Thing, List<IAccessible> Siblings, int Index)> Everything(IAccessible root, Stopwatch clock)
    {
        var waiting = new Stack<(IAccessible Thing, List<IAccessible> Siblings, int Index)>();
        void Add(IAccessible parent)
        {
            var children = ChildrenOf(parent);
            for (var i = children.Count - 1; i >= 0; i--) waiting.Push((children[i], children, i));
        }
        Add(root);
        while (waiting.Count > 0 && clock.Elapsed < Longest)
        {
            var next = waiting.Pop();
            yield return next;
            Add(next.Thing);
        }
    }

    private static List<IAccessible> ChildrenOf(IAccessible parent)
    {
        try
        {
            var count = parent.accChildCount;
            if (count <= 0) return [];
            var children = new object[count];
            return AccessibleChildren(parent, 0, count, children, out var got) >= 0 ? [.. children.Take(got).OfType<IAccessible>()] : [];
        }
        catch (Exception e) when (IsGone(e)) { return []; }
    }

    private static int RoleOf(IAccessible thing)
    {
        try { return thing.get_accRole(0) is int role ? role : 0; }
        catch (Exception e) when (IsGone(e)) { return 0; }
    }

    private static string Get(Func<string?> ask)
    {
        try { return ask() ?? ""; }
        catch (Exception e) when (IsGone(e)) { return ""; }
    }

    [DllImport("oleacc")] private static extern int AccessibleObjectFromWindow(nint window, int part, in Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object? found);
    [DllImport("oleacc")] private static extern int AccessibleChildren(IAccessible parent, int first, int count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] children, out int got);
}
