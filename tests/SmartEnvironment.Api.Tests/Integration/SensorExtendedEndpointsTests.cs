using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartEnvironment.Api.Sensors;

namespace SmartEnvironment.Api.Tests.Integration;

public class SensorExtendedEndpointsTests(TestApp app) : IClassFixture<TestApp>
{
    [Theory]
    [InlineData("/api/sensors/room-data?room=2.14&period=24u")]
    [InlineData("/api/sensors/rooms")]
    [InlineData("/api/sensors/devices")]
    [InlineData("/api/sensors/devices/urban-sense-rijswijk-01/latest")]
    [InlineData("/api/sensors/devices/urban-sense-rijswijk-01/telemetry")]
    public async Task SensorEndpoints_NietIngelogd_Geven401(string url)
    {
        var client = app.CreateClient();
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("Docent")]
    [InlineData("Beheerder")]
    public async Task Rooms_Ingelogd_GeeftLokalenMetDeviceId(string rol)
    {
        var client = rol == "Beheerder" ? app.BeheerderClient : app.DocentClient;

        var response = await client.GetAsync("/api/sensors/rooms");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var rooms = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, rooms.ValueKind);
        Assert.True(rooms.GetArrayLength() >= 3);
        var first = rooms[0];
        Assert.True(first.TryGetProperty("naam", out _));
        Assert.True(first.TryGetProperty("gebouw", out _));
        Assert.True(first.TryGetProperty("deviceId", out _));
    }

    [Theory]
    [InlineData("24u", 1)]
    [InlineData("7d", 2)]
    [InlineData("30d", 3)]
    [InlineData("3m", 4)]
    [InlineData("onbekend", 1)]
    public async Task RoomData_PeriodeFilter_RetourneertAlleenMetingenBinnenGekozenPeriode(string period, int expectedCount)
    {
        var now = DateTime.UtcNow;
        await using var stubApp = new TestApp(services =>
        {
            services.AddHttpClient<UrbanSenseService>()
                .ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(_ =>
                    new HttpResponseMessage(HttpStatusCode.NotFound)));
        });
        await stubApp.InitializeAsync();

        var deviceId = SensorEndpoints.ResolveDeviceId("2.14");
        await stubApp.WithDatabaseAsync(async db =>
        {
            db.SensorReadings.AddRange(
                new SensorReading { DeviceId = deviceId, Timestamp = now.AddHours(-2), Temperature = 21.0, Humidity = 50, Pressure = 1015 },
                new SensorReading { DeviceId = deviceId, Timestamp = now.AddDays(-3), Temperature = 20.5, Humidity = 51, Pressure = 1014 },
                new SensorReading { DeviceId = deviceId, Timestamp = now.AddDays(-15), Temperature = 19.8, Humidity = 52, Pressure = 1013 },
                new SensorReading { DeviceId = deviceId, Timestamp = now.AddDays(-60), Temperature = 18.9, Humidity = 55, Pressure = 1012 },
                new SensorReading { DeviceId = deviceId, Timestamp = now.AddMonths(-4), Temperature = 17.5, Humidity = 60, Pressure = 1010 }
            );
            await db.SaveChangesAsync();
            return 0;
        });

        var response = await stubApp.DocentClient.GetAsync($"/api/sensors/room-data?room=2.14&period={period}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var telemetry = body.GetProperty("telemetry");
        Assert.Equal(expectedCount, telemetry.GetArrayLength());
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(-4, true)]
    [InlineData(-6, false)]
    [InlineData(-120, false)]
    public async Task RoomData_IsOnlineStatus_Volgt5MinutenGrens(int offsetMinutes, bool expectedOnline)
    {
        var measuredAt = DateTime.UtcNow.AddMinutes(offsetMinutes);
        await using var stubApp = new TestApp(services =>
        {
            services.AddHttpClient<UrbanSenseService>()
                .ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(req =>
                {
                    if (req.RequestUri!.AbsolutePath.EndsWith("/latest"))
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent(JsonSerializer.Serialize(new
                            {
                                deviceId = "urban-sense-rijswijk-03",
                                timestamp = measuredAt.ToString("O"),
                                temperature = 21.4,
                                humidity = 48.0,
                                pressure = 1018.0
                            }))
                        };
                    }

                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new
                        {
                            deviceId = "urban-sense-rijswijk-03",
                            count = 0,
                            measurements = Array.Empty<object>()
                        }))
                    };
                }));
        });
        await stubApp.InitializeAsync();

        var response = await stubApp.DocentClient.GetAsync("/api/sensors/room-data?room=3.05&period=24u");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(expectedOnline, body.GetProperty("isOnline").GetBoolean());
        Assert.Equal("urban-sense-rijswijk-03", body.GetProperty("deviceId").GetString());
        Assert.True(body.GetProperty("telemetry").GetArrayLength() >= 1);
    }

    [Fact]
    public async Task RoomData_GeenMetingenBeschikbaar_GeeftIsOnlineFalseEnLegeTelemetry()
    {
        await using var stubApp = new TestApp(services =>
        {
            services.AddHttpClient<UrbanSenseService>()
                .ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(_ =>
                    new HttpResponseMessage(HttpStatusCode.NotFound)));
        });
        await stubApp.InitializeAsync();

        var response = await stubApp.DocentClient.GetAsync("/api/sensors/room-data?room=1.02&period=24u");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.GetProperty("isOnline").GetBoolean());
        Assert.Equal(0, body.GetProperty("telemetry").GetArrayLength());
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

