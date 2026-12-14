using RegionManager.Core;

namespace RegionManager.Tests;

public class WindowIdentityTests
{
    [Fact]
    public void WindowSpecificIdIsUsedWithoutReplacingExistingProcessHistory()
    {
        Assert.Equal("app:window", WindowIdentity.SelectApplicationId("exe:host", "window", false, false));
        Assert.Equal("exe:host", WindowIdentity.SelectApplicationId("exe:host", "window", true, false));
        Assert.Equal("app:window", WindowIdentity.SelectApplicationId("exe:host", "window", true, true));
        Assert.Equal("exe:host", WindowIdentity.SelectApplicationId("exe:host", null, true, false));
        Assert.Equal("app:window", WindowIdentity.SelectApplicationId(null, "window", false, false));
    }
    [Fact]
    public void RemovesCommonVersionDirectoriesWithoutDiscardingApplicationPath()
    {
        Assert.Equal(@"C:\Users\User\AppData\Example\Example.exe", WindowIdentity.NormalizeExecutablePath(@"C:\Users\User\AppData\Example\app-1.2.3\Example.exe"));
        Assert.Equal(@"C:\Apps\Product 2\example.exe", WindowIdentity.NormalizeExecutablePath(@"C:\Apps\Product 2\v3.4.5\example.exe"));
    }
}
