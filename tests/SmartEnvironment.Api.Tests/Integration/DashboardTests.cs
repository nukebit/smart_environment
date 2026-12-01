using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartEnvironment.Api.Sensors;

namespace SmartEnvironment.Api.Tests.Integration;

public class DashboardTests
{
    private static TestApp CreateTestApp()
    {
        return new TestApp(services =>
        {
            services.AddHttpClient<UrbanSenseService>()
                .ConfigurePrimaryHttpMessageHandler(
                    () => new FakeSensorHandler());
        });
    }

    [Fact]
    public async Task GetRoomData_AsTeacher_ReturnsCorrectMeasurement()
    {
        await using var app = new AsyncTestApp(CreateTestApp());
        await app.Instance.InitializeAsync();

        var response = await app.Instance.DocentClient.GetAsync(
            "/api/sensors/room-data?room=2.14&limit=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var data = await response.Content
            .ReadFromJsonAsync<RoomDataResponse>();

        Assert.NotNull(data);
        Assert.Equal("2.14", data.Room);
        Assert.Equal("urban-sense-rijswijk-01", data.DeviceId);
        Assert.NotNull(data.Latest);
        Assert.Equal(21.5, data.Latest.Temperature);
        Assert.Equal(55.0, data.Latest.Humidity);
        Assert.Equal(1013.0, data.Latest.Pressure);
        Assert.True(data.IsOnline);
    }

    [Fact]
    public async Task GetRoomData_DifferentRooms_ReturnsDifferentMeasurements()
    {
        await using var app = new AsyncTestApp(CreateTestApp());
        await app.Instance.InitializeAsync();

        var first = await app.Instance.DocentClient
            .GetFromJsonAsync<RoomDataResponse>(
                "/api/sensors/room-data?room=2.14&limit=1");

        var second = await app.Instance.DocentClient
            .GetFromJsonAsync<RoomDataResponse>(
                "/api/sensors/room-data?room=1.02&limit=1");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotNull(first.Latest);
        Assert.NotNull(second.Latest);

        Assert.Equal("urban-sense-rijswijk-01", first.DeviceId);
        Assert.Equal("urban-sense-rijswijk-02", second.DeviceId);

        Assert.Equal(21.5, first.Latest.Temperature);
        Assert.Equal(24.0, second.Latest.Temperature);
    }

    [Fact]
    public async Task GetRoomData_WithoutLogin_Returns401()
    {
        await using var app = new AsyncTestApp(CreateTestApp());
        await app.Instance.InitializeAsync();

        using var client = app.Instance.CreateClient();

        var response = await client.GetAsync(
            "/api/sensors/room-data?room=2.14&limit=1");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private record RoomDataResponse(
        string Room,
        string DeviceId,
        bool IsOnline,
        UrbanSenseMeasurement? Latest);

    private sealed class FakeSensorHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;

            var deviceId = path.Contains("rijswijk-02")
                ? "urban-sense-rijswijk-02"
                : "urban-sense-rijswijk-01";

            var measurement = new UrbanSenseMeasurement
            {
                DeviceId = deviceId,
                Timestamp = DateTime.UtcNow,
                Temperature = deviceId.EndsWith("02") ? 24.0 : 21.5,
                Humidity = 55.0,
                Pressure = 1013.0
            };

            return Task.FromResult(new HttpResponseMessage(
                HttpStatusCode.OK)
            {
                Content = JsonContent.Create(measurement)
            });
        }
    }

    private sealed class AsyncTestApp(TestApp instance)
        : IAsyncDisposable
    {
        public TestApp Instance { get; } = instance;

        public async ValueTask DisposeAsync()
        {
            await Instance.DisposeAsync();
        }
    }
}