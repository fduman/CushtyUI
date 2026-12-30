using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CushtyUI.Hosting;
using CushtyUI.Platform.Cocoa;

namespace CushtyUI.Tests;

/// <summary>
/// Shows a web page and closes it, twice: the first is in the app's first render, before its loop runs, the second in
/// a batch of the loop's. Says after each what of it the app still holds.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed partial class ClosedPageApp : App
{
    private const int StepMs = 50, PatienceMs = 5000, DrawnMs = 500;

    private WebViewState? _page = NewPage();

    public ClosedPageApp() => Post(WalkCommand); // delivered after the first render

    protected override void Render()
    {
        Text("Page");
        if (_page != null)
        {
            WebView(_page).Width(400).Height(200);
        }

        Text("Drawn over the page");
    }

    private static WebViewState NewPage()
    {
        var page = new WebViewState();
        page.ShowHtml("<p>A page</p>");
        return page;
    }

    [Command]
    private async void Walk()
    {
        for (int round = 1; round <= 2; round++)
        {
            _page ??= NewPage();
            WebViewState page = _page;
            bool ran = await Within(() => page.Status == WebViewStatus.Running);
            await Task.Delay(DrawnMs);
            (WeakObject view, WeakObject layer) = MacClosedPage.Find();
            bool shown = ran && view.IsAlive && layer.IsAlive;
            _page = null;
            page.Dispose();
            await Within(() => !view.IsAlive && !layer.IsAlive);
            Console.WriteLine($"round {round}: shown {shown}, page {Fate(view)}, layer over it {Fate(layer)}");
        }

        Quit();
    }

    private static string Fate(WeakObject watched) => watched.IsAlive ? "kept" : "gone";

    private static async Task<bool> Within(Func<bool> done)
    {
        for (int waited = 0; waited < PatienceMs; waited += StepMs)
        {
            if (done())
            {
                return true;
            }

            await Task.Delay(StepMs);
        }

        return done();
    }
}

/// <summary>An Objective-C object watched without keeping it: its weak reference empties as it's let go of.</summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class WeakObject
{
    private readonly nint* _place = (nint*)NativeMemory.AllocZeroed((nuint)sizeof(nint));

    internal WeakObject(nint target) => InitWeak(_place, target);

    internal bool IsAlive
    {
        get
        {
            nint target = LoadWeakRetained(_place);
            bool alive = target != 0;
            Objc.Release(ref target);
            return alive;
        }
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_initWeak")]
    private static partial nint InitWeak(nint* place, nint target);

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_loadWeakRetained")]
    private static partial nint LoadWeakRetained(nint* place);
}

[SupportedOSPlatform("macos")]
internal static class MacClosedPage
{
    private const string Name = "closed page";
    private const double LimitSeconds = 40; // two pages, each waited for as it starts and as it goes

    [ModuleInitializer]
    internal static void Case() => MainThreadCase.Answer(Name, () =>
        DesktopHost.Run(new ClosedPageApp(), new WindowOptions { Title = Name, Width = 480, Height = 320 }));

    /// <summary>What the case printed.</summary>
    internal static async Task<string> Run()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip.Test("WKWebView is the Mac's");
        }

        (bool ended, string printed) = await MainThreadCase.Run(Name, LimitSeconds);
        await Assert.That(ended).IsTrue().Because(printed);
        return printed;
    }

    /// <summary>The page's view and the layer the window draws over it, found in the app's window.</summary>
    internal static (WeakObject View, WeakObject Layer) Find()
    {
        nint pool = Objc.PoolPush();
        nint app = Objc.Send(Objc.Class("NSApplication"), Objc.Sel("sharedApplication"));
        nint windows = Objc.Send(app, Objc.Sel("windows"));
        nint view = 0, layer = 0;
        for (nint i = 0; i < Objc.Send(windows, Sels.Count); i++)
        {
            nint content = Objc.Send(Objc.Send(windows, Sels.ObjectAtIndex, i), Objc.Sel("contentView"));
            nint over = ChildOf(content, "CushtyOverPages");
            if (over != 0)
            {
                view = ChildOf(ChildOf(content, "CushtyWebClip"), "WKWebView");
                layer = Objc.Send(over, Objc.Sel("layer"));
            }
        }

        var found = (new WeakObject(view), new WeakObject(layer));
        Objc.PoolPop(pool);
        return found;
    }

    private static nint ChildOf(nint view, string type)
    {
        nint children = Objc.Send(view, Objc.Sel("subviews"));
        for (nint i = 0; i < Objc.Send(children, Sels.Count); i++)
        {
            nint child = Objc.Send(children, Sels.ObjectAtIndex, i);
            if (Objc.SendBool(child, Objc.Sel("isKindOfClass:"), Objc.Class(type)))
            {
                return child;
            }
        }

        return 0;
    }
}
