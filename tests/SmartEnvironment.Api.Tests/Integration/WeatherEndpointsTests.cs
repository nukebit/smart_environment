using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartEnvironment.Api.Weather;

namespace SmartEnvironment.Api.Tests.Integration;

// Echte endpoint en WeatherService, met een vaste Open-Meteo-testbron.
// Iedere test krijgt een eigen app en cache. Geen internet nodig.
public class WeatherEndpointsTests : IAsyncLifetime
{
    private readonly WeatherSource source = new();
    private readonly TestApp app;

    public WeatherEndpointsTests()
    {
        app = new TestApp(services => services.AddHttpClient("OpenMeteo")
            .ConfigurePrimaryHttpMessageHandler(() => source));
    }

    public Task InitializeAsync() => app.InitializeAsync();
    public Task DisposeAsync() => app.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetWeather_LoggedIn_ReturnsActualSourceValues(bool admin)
    {
        var client = admin ? app.BeheerderClient : app.DocentClient;

        var response = await client.GetAsync("/api/weather/current");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reading = await response.Content.ReadFromJsonAsync<WeatherReading>();
        Assert.NotNull(reading);
        Assert.Equal(20.5, reading.Temperature);
        Assert.Equal(65, reading.Humidity);
        Assert.Equal(1013.25, reading.Pressure);
        Assert.Equal(15.3, reading.WindSpeed);
        Assert.Equal(source.Time, reading.Time.ToUnixTimeSeconds());
        // De API belooft no-store, niet de afzonderlijke no-cache-directive.
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(1, source.Requests);
    }

    [Fact]
    public async Task GetWeather_WithoutLogin_Returns401WithoutCallingSource()
    {
        using var client = app.CreateClient();

        var response = await client.GetAsync("/api/weather/current");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, source.Requests);
    }

    [Fact]
    public async Task GetWeather_SourceUnavailable_Returns503WithExplanation()
    {
        source.Status = HttpStatusCode.ServiceUnavailable;

        var response = await app.DocentClient.GetAsync("/api/weather/current");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Weergegevens tijdelijk niet beschikbaar.", problem.RootElement.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData("value")]
    [InlineData("unit")]
    [InlineData("time")]
    public async Task GetWeather_InvalidSourceData_Returns503(string invalidPart)
    {
        if (invalidPart == "value") source.Humidity = 101;
        if (invalidPart == "unit") source.TemperatureUnit = "°F";
        if (invalidPart == "time") source.Time = DateTimeOffset.UtcNow.AddHours(-3).ToUnixTimeSeconds();

        var response = await app.DocentClient.GetAsync("/api/weather/current");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, source.Requests);
    }

    [Fact]
    public async Task GetWeather_RepeatedRequest_ReusesCachedReading()
    {
        var first = await app.DocentClient.GetFromJsonAsync<WeatherReading>("/api/weather/current");
        // Als de tweede aanvraag de bron raakt, zou hij 503 teruggeven.
        source.Status = HttpStatusCode.ServiceUnavailable;

        var second = await app.BeheerderClient.GetFromJsonAsync<WeatherReading>("/api/weather/current");

        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Equal(1, source.Requests);
    }

    private sealed class WeatherSource : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public double Humidity { get; set; } = 65;
        public string TemperatureUnit { get; set; } = "°C";
        public long Time { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            var json = JsonSerializer.Serialize(new
            {
                current = new { time = Time, temperature_2m = 20.5, relative_humidity_2m = Humidity,
                    surface_pressure = 1013.25, wind_speed_10m = 15.3 },
                current_units = new { time = "unixtime", temperature_2m = TemperatureUnit,
                    relative_humidity_2m = "%", surface_pressure = "hPa", wind_speed_10m = "km/h" }
            });
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
