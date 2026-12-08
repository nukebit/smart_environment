using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SmartEnvironment.Api.Auth;
using SmartEnvironment.Api.Common;
using SmartEnvironment.Api.Data;

namespace SmartEnvironment.Api.Warnings;

public static class WarningEndpoints
{
    public record ReadRequest(bool IsRead);

    public static void MapWarningEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/warnings").RequireAuthorization()
            .DisableCookieRedirect().AddEndpointFilter(ApiFilters.NoCacheFilter);
        group.MapGet("/", async (AuthDbContext db, ClaimsPrincipal user) =>
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var items = await db.SensorWarnings.AsNoTracking().Where(w => w.Confirmed)
                .OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id)
                .Select(w => new { w.Id, w.LokaalId, w.Room, w.Building, w.Kind, w.Title,
                    w.Advice, w.Unit, w.FirstValue,
                    // Oude ongeldige waarden werden niet op de melding opgeslagen.
                    // Gebruik uitsluitend de historische meting van hetzelfde device en tijdstip.
                    Value = w.Value ?? (w.Kind == "temperature-invalid" || w.Kind == "humidity-invalid" || w.Kind == "pressure-invalid"
                        ? db.SensorReadings.Where(r => r.DeviceId == w.DeviceId && r.Timestamp == w.MeasuredAt)
                            .Select(r => w.Kind == "temperature-invalid" ? r.Temperature
                                : w.Kind == "humidity-invalid" ? r.Humidity : r.Pressure).FirstOrDefault()
                        : null),
                    w.Limit, w.CreatedAt, w.MeasuredAt,
                    isRead = db.WarningReads.Any(r => r.WarningId == w.Id && r.UserId == userId) })
                .ToListAsync();
            var monitor = await db.WarningMonitorStatuses.AsNoTracking().SingleOrDefaultAsync();
            return Results.Ok(new { items, monitor?.LastSuccessAt, monitor?.Error });
        });
        group.MapPut("/{id:int}/read", async (int id, ReadRequest request, AuthDbContext db, ClaimsPrincipal user) =>
        {
            if (!await db.SensorWarnings.AnyAsync(w => w.Id == id && w.Confirmed)) return Results.NotFound();
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (request.IsRead)
            {
                db.WarningReads.Add(new WarningRead { WarningId = id, UserId = userId, ReadAt = DateTime.UtcNow });
                try
                {
                    await db.SaveChangesAsync();
                }
                catch (DbUpdateException exception) when (DatabaseErrors.IsDuplicateKey(exception.InnerException))
                {
                    // The composite key makes marking a warning as read idempotent.
                }
                catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyConflict(exception.InnerException))
                {
                    return Results.NotFound();
                }
            }
            else await db.WarningReads.Where(r => r.WarningId == id && r.UserId == userId).ExecuteDeleteAsync();
            return Results.NoContent();
        }).AddEndpointFilter(ApiFilters.CsrfFilter);

        // Alleen een beheerder mag een melding verwijderen, en alleen een melding die hij zelf al heeft gelezen.
        // De melding verdwijnt uit de database, inclusief de leesstatus van alle gebruikers.
        group.MapDelete("/{id:int}", async (int id, AuthDbContext db, ClaimsPrincipal user) =>
        {
            if (!await db.SensorWarnings.AnyAsync(w => w.Id == id && w.Confirmed)) return Results.NotFound();
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (!await db.WarningReads.AnyAsync(r => r.WarningId == id && r.UserId == userId)) return Results.Conflict();

            // The database cascades the delete to all read statuses.
            var deleted = await db.SensorWarnings
                .Where(w => w.Id == id && w.Confirmed && db.WarningReads.Any(r => r.WarningId == w.Id && r.UserId == userId))
                .ExecuteDeleteAsync();
            if (deleted == 0) return Results.Conflict();
            return Results.NoContent();
        }).RequireAuthorization(policy => policy.RequireRole("Beheerder"))
          .AddEndpointFilter(ApiFilters.CsrfFilter);
    }
}
