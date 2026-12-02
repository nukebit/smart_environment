using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SmartEnvironment.Api.Data;
using SmartEnvironment.Api.Sensors;

namespace SmartEnvironment.Api.Tests.Unit;

public class SensorUnitTests
{
    [Theory]
    [InlineData("2.14", "urban-sense-rijswijk-01")]
    [InlineData("Lokaal 2.14", "urban-sense-rijswijk-01")]
    [InlineData("1.02", "urban-sense-rijswijk-02")]
    [InlineData("Lokaal 1.02", "urban-sense-rijswijk-02")]
    [InlineData("3.05", "urban-sense-rijswijk-03")]
    [InlineData("Lokaal 3.05", "urban-sense-rijswijk-03")]
    [InlineData("", "urban-sense-rijswijk-01")]
    [InlineData("   ", "urban-sense-rijswijk-01")]
    public void ResolveDeviceId_BekendeEnLegeLokalen_KoppeltVerwachteSensor(string room, string expectedDeviceId)
    {
        var actual = SensorEndpoints.ResolveDeviceId(room);
        Assert.Equal(expectedDeviceId, actual);
    }

    [Theory]
    [InlineData("B.01")]
    [InlineData("C.04")]
    [InlineData("A.12")]
    [InlineData("Aula")]
    public void ResolveDeviceId_OverigeLokalen_GeeftDeterministischeGeldigeSensor(string room)
    {
        var first = SensorEndpoints.ResolveDeviceId(room);
        var second = SensorEndpoints.ResolveDeviceId(room);

        Assert.Equal(first, second);
        Assert.Contains(first, SensorEndpoints.AvailableDevices);
    }

    [Theory]
    [InlineData(-10, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(150, 150)]
    [InlineData(500, 500)]
    [InlineData(1200, 500)]
    public async Task GetTelemetryAsync_LimitClamping_BegrenztTussen1En500(int requestedLimit, int expectedQueryLimit)
    {
        string? capturedUrl = null;
        var handler = new StubHttpMessageHandler(req =>
        {
            capturedUrl = req.RequestUri?.ToString();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    deviceId = "urban-sense-rijswijk-01",
                    count = 0,
                    measurements = Array.Empty<object>()
                }))
            };
        });

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = CreateService(handler, cache);

        await service.GetTelemetryAsync("urban-sense-rijswijk-01", requestedLimit);

        Assert.NotNull(capturedUrl);
        Assert.Contains($"limit={expectedQueryLimit}", capturedUrl);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetLatestMeasurementAsync_BijFoutStatus_GeeftNullTerug(HttpStatusCode statusCode)
    {
        var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(statusCode));
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = CreateService(handler, cache);

        var result = await service.GetLatestMeasurementAsync("urban-sense-rijswijk-01");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetDevicesAsync_StuurtApiKeyHeaderEnCachetAntwoord()
    {
        int calls = 0;
        string? capturedApiKey = null;
        var handler = new StubHttpMessageHandler(req =>
        {
            calls++;
            if (req.Headers.TryGetValues("Ocp-Apim-Subscription-Key", out var values))
            {
                capturedApiKey = values.FirstOrDefault();
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    count = 2,
                    devices = new[]
                    {
                        new { deviceId = "urban-sense-rijswijk-01" },
                        new { deviceId = "urban-sense-rijswijk-02" }
                    }
                }))
            };
        });

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = CreateService(handler, cache, apiKey: "geheime-test-key");

        var first = await service.GetDevicesAsync();
        var second = await service.GetDevicesAsync();

        Assert.Equal("geheime-test-key", capturedApiKey);
        Assert.Equal(2, first.Count);
        Assert.Equal(first, second);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task GetLatestMeasurementAsync_CachetGeldigeMeting()
    {
        int calls = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    deviceId = "urban-sense-rijswijk-03",
                    timestamp = "2026-12-02T12:00:00Z",
                    temperature = 21.3,
                    humidity = 49.5,
                    pressure = 1016.2
                }))
            };
        });

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = CreateService(handler, cache);

        var first = await service.GetLatestMeasurementAsync("urban-sense-rijswijk-03");
        var second = await service.GetLatestMeasurementAsync("urban-sense-rijswijk-03");

        Assert.NotNull(first);
        Assert.Equal(21.3, first!.Temperature);
        Assert.Equal(first.Temperature, second!.Temperature);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task SaveMeasurementsAsync_LegeLijstOfDefaultTimestamp_VoegtNietsToe()
    {
        await using var db = await CreateInMemoryDbAsync();

        await SensorHistorySyncService.SaveMeasurementsAsync(db, "urban-sense-rijswijk-01", []);
        await SensorHistorySyncService.SaveMeasurementsAsync(db, "urban-sense-rijswijk-01",
        [
            new UrbanSenseMeasurement { DeviceId = "urban-sense-rijswijk-01", Timestamp = default, Temperature = 20.0 }
        ]);

        Assert.Empty(db.SensorReadings);
    }

    [Theory]
    [InlineData(21.5, 50.0, 1015.0)]
    [InlineData(null, 45.0, null)]
    [InlineData(19.0, null, 1020.0)]
    public async Task SaveMeasurementsAsync_NullableEnDeduplicatie_SlaatCorrectOp(
        double? temperature,
        double? humidity,
        double? pressure)
    {
        await using var db = await CreateInMemoryDbAsync();
        var ts = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var measurement = new UrbanSenseMeasurement
        {
            DeviceId = "urban-sense-rijswijk-01",
            Timestamp = ts,
            Temperature = temperature,
            Humidity = humidity,
            Pressure = pressure
        };

        await SensorHistorySyncService.SaveMeasurementsAsync(db, "urban-sense-rijswijk-01", [measurement, measurement]);
        await SensorHistorySyncService.SaveMeasurementsAsync(db, "urban-sense-rijswijk-01", [measurement]);

        var rows = await db.SensorReadings.ToListAsync();
        Assert.Single(rows);
        Assert.Equal(temperature, rows[0].Temperature);
        Assert.Equal(humidity, rows[0].Humidity);
        Assert.Equal(pressure, rows[0].Pressure);
    }

    private static UrbanSenseService CreateService(
        HttpMessageHandler handler,
        IMemoryCache cache,
        string apiKey = "test-key")
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["UrbanSense:BaseUrl"] = "https://example.test/urban-sense",
                ["UrbanSense:ApiKey"] = apiKey
            })
            .Build();

        return new UrbanSenseService(
            new HttpClient(handler),
            config,
            cache,
            NullLogger<UrbanSenseService>.Instance);
    }

    private static async Task<AuthDbContext> CreateInMemoryDbAsync()
    {
        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;

        var db = new AuthDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        return db;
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

