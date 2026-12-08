using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SmartEnvironment.Api.Data;

// Gives Azure SQL its own migration history and model snapshot.
public sealed class AzureSqlAuthDbContext(DbContextOptions<AzureSqlAuthDbContext> options) : AuthDbContext(options);

public sealed class AzureSqlAuthDbContextFactory : IDesignTimeDbContextFactory<AzureSqlAuthDbContext>
{
    public AzureSqlAuthDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AzureSqlAuthDbContext>()
            .UseAzureSql(AuthDbContextFactory.ReadConfiguration(args).GetConnectionString("AzureSql"))
            .Options;
        return new AzureSqlAuthDbContext(options);
    }
}
