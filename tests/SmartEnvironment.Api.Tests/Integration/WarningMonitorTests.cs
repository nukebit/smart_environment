using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartEnvironment.Api.Data;
using SmartEnvironment.Api.Sensors;
using SmartEnvironment.Api.Warnings;

namespace SmartEnvironment.Api.Tests.Integration;

// Iedere test krijgt een eigen SQLite-database, sensorbron en klok.
public class WarningMonitorTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly ServiceProvider services;
    private readonly TestClock clock = new();
    private readonly TestSource source = new();
    private readonly WarningMonitor monitor;
    private readonly int roomId;

    public WarningMonitorTests()
    {
        connection.Open();
        var registrations = new ServiceCollection();
        registrations.AddDbContext<AuthDbContext>(options => options.UseSqlite(connection));
        registrations.AddSingleton<IWarningMeasurementSource>(source);
        services = registrations.BuildServiceProvider();
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        db.Database.EnsureCreated();
        var room = new Lokaal { Naam = "2.14", Gebouw = new Gebouw { Naam = "Testgebouw" } };
        db.Lokalen.Add(room);
        db.SaveChanges();
        roomId = room.Id;
        monitor = new WarningMonitor(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<WarningMonitor>.Instance, clock);
    }

    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    public async Task Check_SecondReadingAroundOneMinute_ConfirmsAtBoundary(int seconds, bool confirmed)
    {
        SetReading(25);
        await Check();
        var first = Assert.Single(await Warnings());
        Assert.False(first.Confirmed);

        clock.Advance(seconds);
        SetReading(26);
        await Check();

        var saved = Assert.Single(await Warnings());
        Assert.Equal(first.Id, saved.Id);
        Assert.Equal(confirmed, saved.Confirmed);
        Assert.Equal(25, saved.FirstValue);
        Assert.Equal(26, saved.Value);
        Assert.Equal(23.5, saved.Limit);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, saved.MeasuredAt);
    }

    [Fact]
    public async Task Check_CachedReadingAfterOneMinute_DoesNotConfirmOrDuplicate()
    {
        SetReading(25);
        await Check();
        clock.Advance(120);

        await Check();
        await Check();

        Assert.False(Assert.Single(await Warnings()).Confirmed);
    }

    [Fact]
    public async Task Check_RecoveryThenNewExceedance_KeepsHistoryAndStartsNewIncident()
    {
        await ConfirmWarning();
        var first = Assert.Single(await Warnings());
        clock.Advance(1);
        SetReading(21);
        await Check();
        var recovered = Assert.Single(await Warnings());
        Assert.False(recovered.IsOpen);
        Assert.True(recovered.Confirmed);

        clock.Advance(1);
        SetReading(27);
        await Check();

        var warnings = await Warnings();
        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, w => w.Id == first.Id && !w.IsOpen && w.Confirmed);
        var current = Assert.Single(warnings, w => w.IsOpen);
        Assert.False(current.Confirmed);
        Assert.Equal(27, current.FirstValue);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_FailedFetch_PreservesWarningAndLastSuccess(bool missingRoom)
    {
        await ConfirmWarning();
        var before = await Status();
        clock.Advance(30);
        if (missingRoom) source.Readings.Clear();
        else source.Readings[roomId] = new("device-1", null);

        await Check();

        var warning = Assert.Single(await Warnings());
        Assert.True(warning.IsOpen);
        Assert.True(warning.Confirmed);
        var failed = await Status();
        Assert.NotNull(failed.Error);
        Assert.Equal(before.LastSuccessAt, failed.LastSuccessAt);

        SetReading(26);
        await Check();
        var recovered = await Status();
        Assert.Null(recovered.Error);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, recovered.LastSuccessAt);
    }

    [Fact]
    public async Task Check_RoomSpecificAndChangedLimits_UsesCurrentRoomSettings()
    {
        int otherId;
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var original = await db.Lokalen.FindAsync(roomId);
            var other = new Lokaal { Naam = "2.15", GebouwId = original!.GebouwId, TemperatureMaximum = 30 };
            db.Lokalen.Add(other);
            await db.SaveChangesAsync();
            otherId = other.Id;
        }
        SetReading(25);
        source.Readings[otherId] = source.Readings[roomId];
        await Check();
        Assert.Equal(roomId, Assert.Single(await Warnings()).LokaalId);

        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            (await db.Lokalen.FindAsync(otherId))!.TemperatureMaximum = 24;
            await db.SaveChangesAsync();
        }
        clock.Advance(1);
        SetReading(25);
        source.Readings[otherId] = source.Readings[roomId];
        await Check();

        var warning = Assert.Single(await Warnings(), w => w.LokaalId == otherId);
        Assert.Equal(24, warning.Limit);
    }

    [Fact]
    public async Task Check_ContinuingExceedance_UpdatesConfirmedWarningWithoutDuplicating()
    {
        await ConfirmWarning();
        var original = Assert.Single(await Warnings());
        clock.Advance(30);
        SetReading(28);

        await Check();
        await Check();

        var saved = Assert.Single(await Warnings());
        Assert.Equal(original.Id, saved.Id);
        Assert.Equal(original.CreatedAt, saved.CreatedAt);
        Assert.Equal(25, saved.FirstValue);
        Assert.Equal(28, saved.Value);
        Assert.True(saved.Confirmed);
        Assert.True(saved.IsOpen);
    }

    [Fact]
    public async Task Check_BriefExceedanceThenRecovery_NeverConfirms()
    {
        SetReading(25);
        await Check();
        clock.Advance(30);
        SetReading(21);

        await Check();

        var saved = Assert.Single(await Warnings());
        Assert.False(saved.Confirmed);
        Assert.False(saved.IsOpen);
    }

    private async Task ConfirmWarning()
    {
        SetReading(25);
        await Check();
        clock.Advance(60);
        SetReading(26);
        await Check();
    }

    private void SetReading(double? temperature, string? device = "device-1", DateTime? timestamp = null)
    {
        source.Readings[roomId] = new(device, new UrbanSenseMeasurement
        {
            DeviceId = device ?? "", Timestamp = timestamp ?? clock.GetUtcNow().UtcDateTime,
            Temperature = temperature, Humidity = 55, Pressure = 1018
        });
    }

    private Task Check() => monitor.CheckAsync(CancellationToken.None);

    private async Task<List<SensorWarning>> Warnings()
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().SensorWarnings.AsNoTracking().OrderBy(w => w.Id).ToListAsync();
    }

    private async Task<WarningMonitorStatus> Status()
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AuthDbContext>().WarningMonitorStatuses.AsNoTracking().SingleAsync();
    }

    public void Dispose() { monitor.Dispose(); services.Dispose(); connection.Dispose(); }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(int seconds) => now = now.AddSeconds(seconds);
    }

    private sealed class TestSource : IWarningMeasurementSource
    {
        public Dictionary<int, WarningRoomReading> Readings { get; } = [];
        public Task<IReadOnlyDictionary<int, WarningRoomReading>> ReadAsync(IReadOnlyList<Lokaal> rooms, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<int, WarningRoomReading>>(Readings);
    }
}
