using MicMate.Core;
using Xunit;

namespace MicMate.Tests;

public class AdbTests
{
    [Theory]
    [InlineData("List of devices attached\r\n\r\n", PhoneState.None, "")]
    [InlineData("* daemon started successfully\nList of devices attached\nR58\tunauthorized\n", PhoneState.Unauthorized, "R58")]
    [InlineData("List of devices attached\r\nR58\tdevice\r\n", PhoneState.Ready, "R58")]
    [InlineData("List of devices attached\nOLD\toffline\nR58\tdevice\n", PhoneState.Ready, "R58")]
    public void ParsesDevices(string output, PhoneState state, string serial) =>
        Assert.Equal(new Phone(state, serial), Adb.ParseDevices(output));

    [Fact]
    public void ParsesInstalledVersion()
    {
        Assert.Equal(12, Adb.ParseVersion("  Packages:\n    versionCode=12 minSdk=26 targetSdk=36\n"));
        Assert.Null(Adb.ParseVersion("Unable to find package"));
    }

    [Theory]
    [InlineData(0, "Success", InstallResult.Ok)]
    [InlineData(1, "Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]", InstallResult.BlockedByPhone)]
    [InlineData(1, "Failure [INSTALL_FAILED_INSUFFICIENT_STORAGE]", InstallResult.Failed)]
    public void ClassifiesInstalls(int code, string output, InstallResult expected) =>
        Assert.Equal(expected, Adb.Classify(code, output));
}
