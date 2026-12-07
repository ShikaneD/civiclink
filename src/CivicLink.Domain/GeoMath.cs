namespace CivicLink.Domain;

public static class GeoMath
{
    private const double EarthRadiusMetres = 6_371_000;

    /// <summary>Great-circle distance. In production, spatial queries use SQL Server geography + spatial index; this is the reference implementation and test oracle.</summary>
    public static double HaversineMetres(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLon = Rad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusMetres * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }
}
