using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CushtyUI.Platform.Cocoa;

namespace CushtyUI.Tests;

/// <summary>One of AppKit's objects, watched without keeping it.</summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class MacObject
{
    private readonly nint _slot; // zeroed by the system as the object goes

    private MacObject(nint watched)
    {
        _slot = (nint)NativeMemory.AllocZeroed((nuint)sizeof(nint));
        InitWeak(_slot, watched);
    }

    /// <summary>Whether something still has it: "kept" or "gone".</summary>
    public string State
    {
        get
        {
            nint found = LoadWeakRetained(_slot);
            bool alive = found != 0;
            Objc.Release(ref found);
            return alive ? "kept" : "gone";
        }
    }

    /// <summary>The object at an address the app has.</summary>
    public static MacObject At(nint address) => new(address);

    /// <summary>
    /// What the element VoiceOver finds the first page in is called, each up to the window holding the next, and
    /// whether the point at the page's middle is something of its own rather than an element of the app's.
    /// </summary>
    public static string ReadPage()
    {
        nint pool = Objc.PoolPush();
        nint main = Objc.Send(Objc.Send(CocoaApp.App, Objc.Sel("windows")), Objc.Sel("firstObject"));
        nint content = Objc.Send(main, Objc.Sel("contentView"));
        nint page = Find(content, Objc.Class("CushtyWebView"));
        int steps = 0;
        nint child = page;
        while (child != content && child != 0)
        {
            nint parent = Objc.Send(child, Objc.Sel("accessibilityParent"));
            nint children = parent == 0 ? 0 : Objc.Send(parent, Objc.Sel("accessibilityChildren"));
            bool held = children != 0 && Objc.SendBool(children, Objc.Sel("containsObject:"), child);
            child = held ? parent : 0;
            steps++;
        }

        nint holder = Objc.Send(page, Objc.Sel("accessibilityParent"));
        string name = holder == 0 ? "" : Objc.Text(Objc.Send(holder, Objc.Sel("accessibilityLabel")));
        NSRect bounds = Objc.SendRect(page, Sels.Bounds);
        NSRect inWindow = Objc.SendRect(page, Objc.Sel("convertRect:toView:"), bounds, 0);
        NSRect onScreen = Objc.SendRect(main, Objc.Sel("convertRectToScreen:"), inWindow);
        var middle = new NSPoint(onScreen.X + (onScreen.Width / 2), onScreen.Y + (onScreen.Height / 2));
        var hitTest = (delegate* unmanaged<nint, nint, NSPoint, nint>)Objc.SendAddress;
        nint hit = hitTest(content, Objc.Sel("accessibilityHitTest:"), middle);
        nint owner = Objc.Send(hit, Objc.Sel("class"));
        string type = Objc.Text(Objc.Send(owner, Objc.Sel("description")));
        bool ofTheApp = hit != page && type.StartsWith("Cushty", StringComparison.Ordinal);
        Objc.PoolPop(pool);
        string reached = child != content ? $"lost at step {steps}" : steps > 1 ? $"in {name}" : "beside it";
        return $"{reached}, {(ofTheApp ? type : "hit")}";
    }

    /// <summary>
    /// The first view of the class in the app's first window, or what it has under <paramref name="property"/>.
    /// </summary>
    public static MacObject Of(string type, string? property = null)
    {
        nint pool = Objc.PoolPush();
        nint main = Objc.Send(Objc.Send(CocoaApp.App, Objc.Sel("windows")), Objc.Sel("firstObject"));
        nint content = Objc.Send(main, Objc.Sel("contentView"));
        nint view = Find(content, Objc.Class(type));
        nint found = view == 0 || property == null ? view : Objc.Send(view, Objc.Sel(property));
        if (found == 0)
        {
            throw new InvalidOperationException($"no {type} in the window");
        }

        var watched = new MacObject(found);
        Objc.PoolPop(pool);
        return watched;
    }

    /// <summary>Has the app asked to quit in so many seconds, from the run loop, as the Dock's menu asks.</summary>
    public static void AskToQuit(double after)
    {
        var perform = (delegate* unmanaged<nint, nint, nint, nint, double, void>)Objc.SendAddress;
        perform(CocoaApp.App, Objc.Sel("performSelector:withObject:afterDelay:"), Objc.Sel("terminate:"), 0, after);
    }

    /// <summary>Tells the app's first window that it's on another screen, in AppKit's own notification.</summary>
    public static void TellScreenChanged()
    {
        nint pool = Objc.PoolPush();
        nint main = Objc.Send(Objc.Send(CocoaApp.App, Objc.Sel("windows")), Objc.Sel("firstObject"));
        nint center = Objc.Send(Objc.Class("NSNotificationCenter"), Objc.Sel("defaultCenter"));
        nint name = Objc.String("NSWindowDidChangeScreenNotification");
        Objc.Call(center, Objc.Sel("postNotificationName:object:"), name, main);
        Objc.PoolPop(pool);
    }

    /// <summary>
    /// Tells the app that the screen was locked or unlocked. On a build machine it's told as macOS tells it, by a
    /// notification every app on the Mac hears; on a person's Mac that would lock their password manager too, so there
    /// only the app's own delegate is told.
    /// </summary>
    public static void TellLocked(bool locked)
    {
        nint pool = Objc.PoolPush();
        if (Environment.GetEnvironmentVariable("CI") == "true")
        {
            nint center = Objc.Send(Objc.Class("NSDistributedNotificationCenter"), Objc.Sel("defaultCenter"));
            nint name = Objc.String(locked ? "com.apple.screenIsLocked" : "com.apple.screenIsUnlocked");
            var post = (delegate* unmanaged<nint, nint, nint, nint, nint, byte, void>)Objc.SendAddress;
            post(center, Objc.Sel("postNotificationName:object:userInfo:deliverImmediately:"), name, 0, 0, 1);
        }
        else
        {
            nint app = Objc.Send(CocoaApp.App, Objc.Sel("delegate"));
            Objc.Call(app, Objc.Sel(locked ? "screenLocked:" : "screenUnlocked:"), 0);
        }

        Objc.PoolPop(pool);
    }

    /// <summary>Tells the app its Dock icon was clicked, as AppKit does.</summary>
    public static void ClickDockIcon()
    {
        nint pool = Objc.PoolPush();
        nint app = Objc.Send(CocoaApp.App, Objc.Sel("delegate"));
        var reopen = (delegate* unmanaged<nint, nint, nint, byte, byte>)Objc.SendAddress;
        reopen(app, Objc.Sel("applicationShouldHandleReopen:hasVisibleWindows:"), CocoaApp.App, 0);
        Objc.PoolPop(pool);
    }

    /// <summary>What the process has on the GPU: its textures, buffers and windows' drawables.</summary>
    public static long GpuBytes()
    {
        nint device = CreateDevice(); // one object for the whole process
        long bytes = Objc.Send(device, Objc.Sel("currentAllocatedSize"));
        Objc.Release(ref device);
        return bytes;
    }

    [LibraryImport("/System/Library/Frameworks/Metal.framework/Metal", EntryPoint = "MTLCreateSystemDefaultDevice")]
    private static partial nint CreateDevice();

    private static nint Find(nint view, nint type)
    {
        if (Objc.Send(view, Objc.Sel("class")) == type)
        {
            return view;
        }

        nint children = Objc.Send(view, Objc.Sel("subviews"));
        nint count = Objc.Send(children, Sels.Count);
        for (nint i = 0; i < count; i++)
        {
            nint found = Find(Objc.Send(children, Sels.ObjectAtIndex, i), type);
            if (found != 0)
            {
                return found;
            }
        }

        return 0;
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_initWeak")]
    private static partial nint InitWeak(nint slot, nint target);

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_loadWeakRetained")]
    private static partial nint LoadWeakRetained(nint slot);
}
