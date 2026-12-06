using Xunit;

namespace RoundsModLoader.Tests;

public class SmokeTestTests
{
    // The same check the build runs inside the finished app; here it runs in the unpacked build.
    [Fact]
    public void The_smoke_test_makes_drops_and_puts_in_a_zip_of_mods() =>
        Assert.Null(SmokeTest.CheckModFiles());
}
