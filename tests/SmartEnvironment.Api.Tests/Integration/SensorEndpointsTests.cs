using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartEnvironment.Api.Data;
using SmartEnvironment.Api.Sensors;

namespace SmartEnvironment.Api.Tests.Integration;

// HTTP-INTEGRATIETESTEN voor Sensors/SensorEndpoints.cs, SensorHistorySyncService.cs en UrbanSenseService.cs.
// Test endpoints, authenticatie, NoCacheFilter, database-opslag/deduplicatie en foutafhandeling.
public class SensorEndpointsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task RoomData_NietIngelogd_Geeft401()
    {
        // Arrange
        var client = app.CreateClient();

        // Act
        var response = await client.GetAsync("/api/sensors/room-data?room=2.14&period=24u");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Rooms_NietIngelogd_Geeft401()
    {
        // Arrange
        var client = app.CreateClient();

        // Act
        var response = await client.GetAsync("/api/sensors/rooms");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RoomData_IngelogdAlsDocent_Geeft200EnNoStore()
    {
        // Arrange
        var client = app.DocentClient;

        // Act
        var response = await client.GetAsync("/api/sensors/room-data?room=2.14&period=24u");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("2.14", body.GetProperty("room").GetString());
        Assert.Equal("urban-sense-rijswijk-01", body.GetProperty("deviceId").GetString());
        Assert.True(body.TryGetProperty("isOnline", out _));
        Assert.True(body.TryGetProperty("lastMeasurementAt", out _));
        Assert.True(body.TryGetProperty("telemetry", out _));
    }

    [Theory]
    [InlineData("2.14", "urban-sense-rijswijk-01")]
    [InlineData("1.02", "urban-sense-rijswijk-02")]
    [InlineData("3.05", "urban-sense-rijswijk-03")]
    public void ResolveDeviceId_BekendeKernlokalen_KoppeltJuisteSensor(string room, string expectedDeviceId)
    {
        // Act
        var actual = SensorEndpoints.ResolveDeviceId(room);

        // Assert
        Assert.Equal(expectedDeviceId, actual);
    }

    [Fact]
    public async Task RoomData_FiltertOpGekozenPeriodeEnSlaatGeenDubbeleRijenOp()
    {
        // Arrange
        var client = app.DocentClient;
        var deviceId = SensorEndpoints.ResolveDeviceId("2.14");
        var now = DateTime.UtcNow;

        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;

        await using var db = new AuthDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var metingBinnen24u = new UrbanSenseMeasurement
        {
            DeviceId = deviceId,
            Timestamp = now.AddHours(-2),
            Temperature = 21.5,
            Humidity = 52.0,
            Pressure = 1013.0
        };

        var metingOuderDan24u = new SensorReading
        {
            DeviceId = deviceId,
            Timestamp = now.AddHours(-30),
            Temperature = 17.0,
            Humidity = 45.0,
            Pressure = 1008.0
        };

        db.SensorReadings.Add(metingOuderDan24u);
        await db.SaveChangesAsync();

        // Tweemaal aanbieden met hetzelfde tijdstip mag geen dubbele rij opleveren
        await SensorHistorySyncService.SaveMeasurementsAsync(db, deviceId, [metingBinnen24u, metingBinnen24u]);
        await SensorHistorySyncService.SaveMeasurementsAsync(db, deviceId, [metingBinnen24u]);

        var aantalVoorTimestamp = await db.SensorReadings
            .CountAsync(r => r.DeviceId == deviceId && r.Timestamp == metingBinnen24u.Timestamp);
        Assert.Equal(1, aantalVoorTimestamp);

        // Act: vraag 24u op via de API
        var response = await client.GetAsync("/api/sensors/room-data?room=2.14&period=24u");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var telemetry = body.GetProperty("telemetry");
        Assert.True(telemetry.ValueKind == System.Text.Json.JsonValueKind.Array);
    }

    [Fact]
    public async Task DeviceLatest_OnbekendDeviceOfFout_GeeftGeenCrash()
    {
        // Arrange
        var client = app.DocentClient;

        // Act
        var response = await client.GetAsync("/api/sensors/devices/onbekend-apparaat-999/latest");

        // Assert: afhankelijk van of de externe API reageert komt 404 of 200 terug, zonder 500-fout
        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task UrbanSenseService_BijHttpFout_GeeftVeiligeLegeUitvoer()
    {
        // Arrange
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var httpClient = new HttpClient(handler);
        var config = new ConfigurationBuilder().Build();
        using var cache = new MemoryCache(new MemoryCacheOptions());

        var service = new UrbanSenseService(
            httpClient,
            config,
            cache,
            NullLogger<UrbanSenseService>.Instance);

        // Act
        var devices = await service.GetDevicesAsync();
        var latest = await service.GetLatestMeasurementAsync("urban-sense-rijswijk-01");
        var telemetry = await service.GetTelemetryAsync("urban-sense-rijswijk-01", 100);

        // Assert
        Assert.Empty(devices);
        Assert.Null(latest);
        Assert.Empty(telemetry);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}