using Microsoft.EntityFrameworkCore;
using SmartEnvironment.Api.Auth;
using SmartEnvironment.Api.Data;
using SmartEnvironment.Api.Users;
using SmartEnvironment.Api.Weather;
using SmartEnvironment.Api.Lokalen;
using SmartEnvironment.Api.Gebouwen;
using SmartEnvironment.Api.Sensors;
using SmartEnvironment.Api.Warnings;

var builder = WebApplication.CreateBuilder(args);

// 1. Send errors as standard JSON (ProblemDetails) instead of an HTML error page.
builder.Services.AddProblemDetails();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("OpenMeteo", client =>
{
    client.BaseAddress = new Uri("https://api.open-meteo.com/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<WeatherService>();
builder.Services.AddHttpClient<UrbanSenseService>();
builder.Services.AddHostedService<SensorHistorySyncService>();
builder.Services.AddScoped<IWarningMeasurementSource, ExistingSensorWarningSource>();
builder.Services.AddHostedService<WarningMonitor>();

// 2. Use Azure SQL when configured, otherwise use the local SQLite database.
var azureSqlConnection = builder.Configuration.GetConnectionString("AzureSql");
if (string.IsNullOrWhiteSpace(azureSqlConnection))
{
    builder.Services.AddDbContext<AuthDbContext>(options =>
        options.UseSqlite(builder.Configuration.GetConnectionString("Auth")));
}
else
{
    builder.Services.AddDbContext<AuthDbContext, AzureSqlAuthDbContext>(options =>
        options.UseAzureSql(azureSqlConnection));
}

// 3. Add the login system. Its settings are grouped in AuthSetup.cs.
AuthSetup.Configure(builder);

var app = builder.Build();

// 4. Create the database, roles and first account if needed.
await AuthDatabase.InitializeAsync(app.Services, app.Configuration, app.Environment);

// 5. Set up how incoming requests are handled.
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseDefaultFiles();          // Use index.html as the default page.
app.UseStaticFiles();           // Serve the React JavaScript and CSS.
app.UseRouting();               // Find the endpoint for this request.
app.UseAuthentication();        // Read the login cookie to identify the user.
app.UseAuthorization();         // Check whether the user can access the endpoint.
app.UseRateLimiter();           // Check the limit on login attempts.

// 6. Connect API URLs to Minimal API endpoints and page URLs to React.
app.MapAuthEndpoints();         // /api/auth/...  (see Auth/AuthEndpoints.cs)
app.MapUserEndpoints();         // /api/users/... (see Users/UserEndpoints.cs, Beheerder only)
app.MapWeatherEndpoints();
app.MapLokaalEndpoints();       // Bekijken en persoonlijk kiezen; alleen Beheerder beheert lokalen.
app.MapGebouwEndpoints();       // Bekijken voor beide rollen; alleen Beheerder beheert gebouwen.
app.MapSensorEndpoints();       // /api/sensors/... (Sensordata endpoints)
app.MapWarningEndpoints();
app.Map("/api/{**path}", () => Results.NotFound()).DisableCookieRedirect();
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
