using System.Runtime.Versioning;

namespace CushtyUI.Tests;

// A page's view goes once the app closes it, and WebKit's process for the page with it: what AppKit autoreleases
// during the app's own work is let go of by the loop, not at the app's end.
[NotInParallel("windows")]
[SupportedOSPlatform("macos")]
public sealed class MacClosedPageTests
{
    [Test]
    public async Task AClosedPageIsLetGoOf()
    {
        string printed = await MacClosedPage.Run();
        await Assert.That(printed).Contains("round 1: shown True, page gone");
        await Assert.That(printed).Contains("round 2: shown True, page gone");
    }
}
