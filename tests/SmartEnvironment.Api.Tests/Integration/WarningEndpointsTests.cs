using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using SmartEnvironment.Api.Data;
using SmartEnvironment.Api.Warnings;

namespace SmartEnvironment.Api.Tests.Integration;

public class WarningEndpointsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task ListWarnings_ReturnsOnlyConfirmedIncludingHistory_NewestFirst()
    {
        var older = await CreateWarning(confirmed: true, open: false);
        var pending = await CreateWarning(confirmed: false);
        var newer = await CreateWarning(confirmed: true);
        await app.WithDatabaseAsync(async db =>
        {
            (await db.SensorWarnings.FindAsync(older.Id))!.CreatedAt = newer.CreatedAt.AddMinutes(-1);
            var monitor = await db.WarningMonitorStatuses.SingleAsync();
            monitor.LastSuccessAt = newer.CreatedAt;
            monitor.Error = "Test: sensordata niet beschikbaar";
            return await db.SaveChangesAsync();
        });

        var response = await app.DocentClient.GetFromJsonAsync<WarningResponse>("/api/warnings");

        Assert.NotNull(response);
        Assert.DoesNotContain(response.Items, w => w.Id == pending.Id);
        Assert.Contains(response.Items, w => w.Id == older.Id);
        Assert.True(response.Items.FindIndex(w => w.Id == newer.Id) < response.Items.FindIndex(w => w.Id == older.Id));
        var item = Assert.Single(response.Items, w => w.Id == newer.Id);
        Assert.Equal(newer.FirstValue, item.FirstValue);
        Assert.Equal(newer.Value, item.Value);
        Assert.Equal(newer.Limit, item.Limit);
        Assert.Equal(newer.Room, item.Room);
        Assert.Equal(newer.Building, item.Building);
        Assert.Equal(newer.Advice, item.Advice);
        Assert.Equal(newer.Unit, item.Unit);
        Assert.Equal(newer.MeasuredAt, item.MeasuredAt);
        Assert.Equal(newer.CreatedAt, response.LastSuccessAt);
        Assert.Equal("Test: sensordata niet beschikbaar", response.Error);
    }

    [Fact]
    public async Task MarkRead_IsPerUserIdempotentAndPersistsAcrossSessions()
    {
        var warning = await CreateWarning();

        for (var i = 0; i < 2; i++)
        {
            var response = await TestApp.SendAsync(app.DocentClient, HttpMethod.Put, $"/api/warnings/{warning.Id}/read", new { isRead = true });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using var newSession = await app.CreateLoggedInClientAsync(TestApp.DocentEmail);
        Assert.True((await GetWarning(newSession, warning.Id)).IsRead);
        Assert.False((await GetWarning(app.BeheerderClient, warning.Id)).IsRead);
        Assert.Equal(1, await app.WithDatabaseAsync(db => db.WarningReads.CountAsync(r => r.WarningId == warning.Id)));

        var unread = await TestApp.SendAsync(newSession, HttpMethod.Put, $"/api/warnings/{warning.Id}/read", new { isRead = false });
        Assert.Equal(HttpStatusCode.NoContent, unread.StatusCode);
        Assert.False((await GetWarning(newSession, warning.Id)).IsRead);
        Assert.Equal(0, await app.WithDatabaseAsync(db => db.WarningReads.CountAsync(r => r.WarningId == warning.Id)));
    }

    [Fact]
    public async Task DeleteWarning_AdminMustPersonallyReadThenDeletesAllReadStates()
    {
        var warning = await CreateWarning();
        var teacherRead = await TestApp.SendAsync(app.DocentClient, HttpMethod.Put, $"/api/warnings/{warning.Id}/read", new { isRead = true });
        Assert.Equal(HttpStatusCode.NoContent, teacherRead.StatusCode);

        var blocked = await TestApp.SendAsync(app.BeheerderClient, HttpMethod.Delete, $"/api/warnings/{warning.Id}");
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.True(await Exists(warning.Id));

        var adminRead = await TestApp.SendAsync(app.BeheerderClient, HttpMethod.Put, $"/api/warnings/{warning.Id}/read", new { isRead = true });
        Assert.Equal(HttpStatusCode.NoContent, adminRead.StatusCode);
        Assert.Equal(2, await app.WithDatabaseAsync(db => db.WarningReads.CountAsync(r => r.WarningId == warning.Id)));

        var deleted = await TestApp.SendAsync(app.BeheerderClient, HttpMethod.Delete, $"/api/warnings/{warning.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await Exists(warning.Id));
        Assert.Equal(0, await app.WithDatabaseAsync(db => db.WarningReads.CountAsync(r => r.WarningId == warning.Id)));
    }

    [Fact]
    public async Task DeleteWarning_AsTeacher_Returns403AndPreservesWarning()
    {
        var warning = await CreateWarning();
        var read = await TestApp.SendAsync(app.DocentClient, HttpMethod.Put, $"/api/warnings/{warning.Id}/read", new { isRead = true });
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);

        var response = await TestApp.SendAsync(app.DocentClient, HttpMethod.Delete, $"/api/warnings/{warning.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(await Exists(warning.Id));
        Assert.True((await GetWarning(app.DocentClient, warning.Id)).IsRead);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task AccessWarnings_WithoutLogin_Returns401(string method)
    {
        var warning = await CreateWarning();
        using var client = app.CreateClient();
        var path = method == "GET" ? "/api/warnings" : $"/api/warnings/{warning.Id}" + (method == "PUT" ? "/read" : "");

        var response = method == "GET" ? await client.GetAsync(path)
            : await TestApp.SendAsync(client, new HttpMethod(method), path, new { isRead = true });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.True(await Exists(warning.Id));
    }

    [Theory]
    [InlineData("PUT", false)]
    [InlineData("PUT", true)]
    [InlineData("DELETE", false)]
    [InlineData("DELETE", true)]
    public async Task ChangeWarning_UnknownOrUnconfirmed_Returns404(string method, bool unconfirmed)
    {
        var id = unconfirmed ? (await CreateWarning(confirmed: false)).Id : int.MaxValue;
        var path = $"/api/warnings/{id}" + (method == "PUT" ? "/read" : "");

        var response = await TestApp.SendAsync(app.BeheerderClient, new HttpMethod(method), path, new { isRead = true });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, await app.WithDatabaseAsync(db => db.WarningReads.CountAsync(r => r.WarningId == id)));
        if (unconfirmed) Assert.True(await Exists(id));
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task ChangeWarning_WithoutCsrf_Returns400WithoutChangingData(string method)
    {
        var warning = await CreateWarning();
        if (method == "DELETE")
        {
            var read = await TestApp.SendAsync(app.BeheerderClient, HttpMethod.Put, $"/api/warnings/{warning.Id}/read", new { isRead = true });
            Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        }
        var path = $"/api/warnings/{warning.Id}" + (method == "PUT" ? "/read" : "");
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { isRead = true }) };

        var response = await app.BeheerderClient.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(await Exists(warning.Id));
        Assert.Equal(method == "DELETE", (await GetWarning(app.BeheerderClient, warning.Id)).IsRead);
    }

    private Task<SensorWarning> CreateWarning(bool confirmed = true, bool open = true) => app.WithDatabaseAsync(async db =>
    {
        // Eigen lokaal voorkomt dat open meldingen uit verschillende tests elkaar raken.
        var room = new Lokaal { Naam = "Test-" + Guid.NewGuid().ToString("N"), Gebouw = new Gebouw { Naam = "Test-" + Guid.NewGuid().ToString("N") } };
        db.Lokalen.Add(room);
        await db.SaveChangesAsync();
        var warning = new SensorWarning
        {
            LokaalId = room.Id, Room = room.Naam, Building = room.Gebouw.Naam,
            DeviceId = Guid.NewGuid().ToString("N"), Kind = "temperature-high",
            Title = "Temperatuur te hoog", Advice = "Controleer de verwarming.", Unit = "°C",
            FirstValue = 25, Value = 26, Limit = 23.5, CreatedAt = DateTime.UtcNow,
            MeasuredAt = DateTime.UtcNow, Confirmed = confirmed, IsOpen = open
        };
        db.SensorWarnings.Add(warning);
        await db.SaveChangesAsync();
        return warning;
    });

    private Task<bool> Exists(int id) => app.WithDatabaseAsync(db => db.SensorWarnings.AnyAsync(w => w.Id == id));

    private static async Task<WarningItem> GetWarning(HttpClient client, int id)
    {
        var response = await client.GetFromJsonAsync<WarningResponse>("/api/warnings");
        return Assert.Single(response!.Items, w => w.Id == id);
    }

    private record WarningResponse(List<WarningItem> Items, DateTime? LastSuccessAt, string? Error);
    private record WarningItem(int Id, string Room, string Building, string Advice, string Unit,
        double? Value, double? FirstValue, double? Limit, DateTime MeasuredAt, bool IsRead);
}
