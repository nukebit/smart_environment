using SmartEnvironment.Api.Sensors;

namespace SmartEnvironment.Api.Tests.Unit;

public class DashboardSensorTests
{
    [Theory]
    [InlineData("2.14", "urban-sense-rijswijk-01")]
    [InlineData("1.02", "urban-sense-rijswijk-02")]
    [InlineData("3.05", "urban-sense-rijswijk-03")]
    public void ResolveDeviceId_KnownRoom_ReturnsCorrectDevice(
        string room, string expectedDevice)
    {
        var result = SensorEndpoints.ResolveDeviceId(room);

        Assert.Equal(expectedDevice, result);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ResolveDeviceId_EmptyRoom_ReturnsDefaultDevice(string room)
    {
        var result = SensorEndpoints.ResolveDeviceId(room);

        Assert.Equal(SensorEndpoints.AvailableDevices[0], result);
    }

    [Fact]
    public void ResolveDeviceId_UnknownRoom_ReturnsAvailableDevice()
    {
        var result = SensorEndpoints.ResolveDeviceId("B.01");

        Assert.Contains(result, SensorEndpoints.AvailableDevices);
    }

    [Fact]
    public void ResolveDeviceId_SameRoom_ReturnsSameDevice()
    {
        var first = SensorEndpoints.ResolveDeviceId("B.05");
        var second = SensorEndpoints.ResolveDeviceId("B.05");

        Assert.Equal(first, second);
    }
}