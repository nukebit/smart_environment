using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;

namespace SmartEnvironment.Api.Data;

internal static class DatabaseErrors
{
    public static bool IsDuplicateKey(Exception? exception) => exception is
        SqliteException { SqliteExtendedErrorCode: 1555 or 2067 } or SqlException { Number: 2601 or 2627 };

    public static bool IsForeignKeyConflict(Exception? exception) => exception is
        SqliteException { SqliteExtendedErrorCode: 787 } or SqlException { Number: 547 };
}
