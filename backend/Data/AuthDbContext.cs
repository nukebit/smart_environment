using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace SmartEnvironment.Api.Data;

// Gives Identity access to the user AND role tables in SQLite.
// IdentityDbContext (instead of IdentityUserContext) adds AspNetRoles and AspNetUserRoles.
public class AuthDbContext : IdentityDbContext<AppUser>
{
    // Receives the database settings from Program.cs and passes them to Identity.
    public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options)
    {
    }

    public DbSet<Lokaal> Lokalen => Set<Lokaal>();
    public DbSet<Gebouw> Gebouwen => Set<Gebouw>();
    public DbSet<LokaalKeuze> LokaalKeuzes => Set<LokaalKeuze>();
    public DbSet<Warnings.MeasurementLimit> MeasurementLimits => Set<Warnings.MeasurementLimit>();
    public DbSet<Warnings.SensorWarning> SensorWarnings => Set<Warnings.SensorWarning>();
    public DbSet<Warnings.WarningRead> WarningReads => Set<Warnings.WarningRead>();
    public DbSet<Warnings.WarningMonitorStatus> WarningMonitorStatuses => Set<Warnings.WarningMonitorStatus>();
    public DbSet<Sensors.SensorReading> SensorReadings => Set<Sensors.SensorReading>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        // SQL Server kan geen tekstkolommen zonder maximale lengte in een sleutel of index gebruiken.
        // Alleen voor Azure SQL; het SQLite-model en de migraties blijven precies hetzelfde.
        bool sqlServer = Database.IsSqlServer();
        if (sqlServer)
        {
            builder.Entity<Warnings.MeasurementLimit>().Property(m => m.Id).HasMaxLength(50);
            builder.Entity<Warnings.SensorWarning>().Property(w => w.Kind).HasMaxLength(50);
            builder.Entity<Warnings.WarningRead>().Property(r => r.UserId).HasMaxLength(450);
            builder.Entity<Sensors.SensorReading>().Property(r => r.DeviceId).HasMaxLength(200);
            builder.Entity<LokaalKeuze>().Property(k => k.UserId).HasMaxLength(450);
        }
        builder.Entity<Warnings.MeasurementLimit>().HasData(
            new Warnings.MeasurementLimit { Id = "temperature", Minimum = 19, Maximum = 23.5 },
            new Warnings.MeasurementLimit { Id = "humidity", Minimum = 40, Maximum = 70 },
            new Warnings.MeasurementLimit { Id = "pressure", Minimum = 1008, Maximum = 1028 });
        builder.Entity<Warnings.WarningMonitorStatus>().HasData(new Warnings.WarningMonitorStatus { Id = 1 });
        builder.Entity<Warnings.SensorWarning>().HasIndex(w => new { w.LokaalId, w.Kind }).IsUnique().HasFilter("IsOpen = 1");
        builder.Entity<Warnings.WarningRead>().HasKey(r => new { r.WarningId, r.UserId });
        builder.Entity<Warnings.WarningRead>().HasOne<Warnings.SensorWarning>().WithMany().HasForeignKey(r => r.WarningId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Warnings.WarningRead>().HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Sensors.SensorReading>().HasIndex(r => new { r.DeviceId, r.Timestamp }).IsUnique();

        var gebouw = builder.Entity<Gebouw>();
        // NOCASE bestaat alleen in SQLite; SQL Server vergelijkt standaard al zonder hoofdletters.
        if (!sqlServer) gebouw.Property(item => item.Naam).UseCollation("NOCASE");
        gebouw.HasIndex(item => item.Naam).IsUnique();

        var lokaal = builder.Entity<Lokaal>();
        if (!sqlServer) lokaal.Property(item => item.Naam).UseCollation("NOCASE");
        lokaal.HasOne(item => item.Gebouw).WithMany()
            .HasForeignKey(item => item.GebouwId).OnDelete(DeleteBehavior.Restrict);
        // Een lokaalnaam mag maar een keer voorkomen binnen hetzelfde gebouw.
        lokaal.HasIndex(item => new { item.GebouwId, item.Naam }).IsUnique();

        var keuze = builder.Entity<LokaalKeuze>();
        keuze.HasKey(item => item.UserId);
        keuze.HasOne(item => item.User).WithMany()
            .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
        keuze.HasOne(item => item.Lokaal).WithMany()
            .HasForeignKey(item => item.LokaalId).OnDelete(DeleteBehavior.Cascade);
    }
}
