namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>A place on the map.</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude)
{
    const double EarthRadius = 6_371_000;

    /// <summary>Straight-line distance in meters (the haversine formula).</summary>
    public double MetersTo(GeoPoint other)
    {
        static double Half(double from, double to) => Math.Pow(Math.Sin(double.DegreesToRadians(to - from) / 2), 2);
        var a = Half(Latitude, other.Latitude)
            + Math.Cos(double.DegreesToRadians(Latitude)) * Math.Cos(double.DegreesToRadians(other.Latitude))
            * Half(Longitude, other.Longitude);
        return 2 * EarthRadius * Math.Asin(Math.Sqrt(a));
    }
}
