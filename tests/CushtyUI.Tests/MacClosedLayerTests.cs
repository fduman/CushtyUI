using System.Runtime.Versioning;

namespace CushtyUI.Tests;

// The second Metal layer, which the window draws over its pages, goes with the last of them, and its drawables of the
// window's size with it; the next page has one made again.
[NotInParallel("windows")]
[SupportedOSPlatform("macos")]
public sealed class MacClosedLayerTests
{
    [Test]
    public async Task TheLayerOverThePagesGoesWithTheLast()
    {
        string printed = await MacClosedPage.Run();
        await Assert.That(printed).Matches("round 1: shown True, .*layer over it gone");
        await Assert.That(printed).Matches("round 2: shown True, .*layer over it gone");
    }
}
