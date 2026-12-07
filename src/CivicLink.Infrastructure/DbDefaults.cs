namespace CivicLink.Infrastructure;

public static class DbDefaults
{
    /// <summary>Connection string for a database on SQL Server LocalDB (development and tests only).</summary>
    public static string LocalDb(string database) =>
        $@"Server=(localdb)\MSSQLLocalDB;Database={database};Trusted_Connection=True;TrustServerCertificate=True";
}
