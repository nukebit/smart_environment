using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace SmartEnvironment.Api.Data;

// Herkent databasefouten voor SQLite (lokaal en testen) en SQL Server (Azure).
public static class DatabaseErrors
{
    // Een waarde bestaat al (unieke index), bijvoorbeeld een gebouw met dezelfde naam.
    public static bool IsUniqueViolation(Exception exception) => Find(exception) switch
    {
        SqliteException sqlite => sqlite.SqliteExtendedErrorCode == 2067,
        SqlException sql => sql.Number is 2601 or 2627,
        _ => false,
    };

    // Een verwijzing klopt niet (foreign key), bijvoorbeeld een lokaal dat niet bestaat.
    public static bool IsForeignKeyViolation(Exception exception) => Find(exception) switch
    {
        SqliteException sqlite => sqlite.SqliteExtendedErrorCode == 787,
        SqlException sql => sql.Number == 547,
        _ => false,
    };

    private static Exception? Find(Exception exception) =>
        exception is SqliteException or SqlException ? exception : exception.InnerException;
}
