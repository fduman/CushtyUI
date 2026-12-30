using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using CushtyUI.Hosting;
using CushtyUI.Platform.Cocoa;

namespace CushtyUI.Tests;

/// <summary>An app at rest: nothing moves, so its loop waits for an event for as long as it takes.</summary>
internal sealed partial class RestingApp : App
{
    public required Action OnStarted;

    public void Start() => Post(StartedCommand); // delivered after the first render

    public void Arrive() => Post(ArrivedCommand);

    [Command]
    private void Started() => OnStarted();

    [Command]
    private void Arrived() => Quit();

    protected override void Render() => Text("At rest");
}

// What AppKit calls while the loop waits for its next event, as it does for Quit in the Dock's menu (an Apple event)
// and for a notification or a timer of the app's: it runs inside the wait, which goes on until something ends it.
[NotInParallel("windows")]
[SupportedOSPlatform("macos")]
public sealed class MacWakeTests
{
    private const double AtRestSeconds = 1.5, LimitSeconds = 10;

    private static RestingApp? s_app;

    [ModuleInitializer]
    internal static unsafe void Cases()
    {
        MainThreadCase.Answer("quit inside the wait", () => RunAtRest(() =>
            Later(Objc.Send(Objc.Class("NSApplication"), Objc.Sel("sharedApplication")), "terminate:")));
        MainThreadCase.Answer("post inside the wait", () => RunAtRest(() =>
        {
            nint type = Objc.NewClass("NSObject", "CushtyTestPoster");
            Objc.AddMethod(type, "post:", (delegate* unmanaged<nint, nint, nint, void>)&PostArrived, "v@:@");
            Objc.Register(type);
            Later(Objc.Send(Objc.Send(type, Sels.Alloc), Sels.Init), "post:");
        }));
    }

    [UnmanagedCallersOnly]
    private static void PostArrived(nint self, nint selector, nint argument) => s_app!.Arrive();

    // The message sent by the main thread's run loop once the app is at rest, which only the wait runs by then.
    private static unsafe void Later(nint target, string selector)
    {
        var perform = (delegate* unmanaged<nint, nint, nint, nint, double, void>)Objc.SendAddress;
        perform(
            target, Objc.Sel("performSelector:withObject:afterDelay:"), Objc.Sel(selector), 0, AtRestSeconds);
    }

    // Ends only if the app quits by what it's asked, which is asked from its first batch on.
    private static int RunAtRest(Action ask)
    {
        s_app = new RestingApp { OnStarted = ask };
        s_app.Start();
        return DesktopHost.Run(s_app, new WindowOptions { Title = "At rest", Width = 320, Height = 200 });
    }

    [Test]
    [Arguments("quit inside the wait")]
    [Arguments("post inside the wait")]
    public async Task WhatAppKitCallsInsideTheWaitIsHeardAtOnce(string name)
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip.Test("AppKit is the Mac's");
        }

        (bool ended, string printed) = await MainThreadCase.Run(name, LimitSeconds);
        await Assert.That(ended).IsTrue().Because("the app should quit by itself: " + printed);
    }
}
