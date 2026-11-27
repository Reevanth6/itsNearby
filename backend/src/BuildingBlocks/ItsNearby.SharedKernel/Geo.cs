namespace ItsNearby.SharedKernel;

public readonly record struct GeoPoint(double Lat, double Lon)
{
    /// <summary>Loose Bengaluru bounding box (OD-02 build default; boundary polygon lives in DB).</summary>
    public bool IsInBengaluruBox => Lat is >= 12.7 and <= 13.25 && Lon is >= 77.3 and <= 77.9;
}

/// <summary>Adaptive search radius ladder (D003, LOC-03).</summary>
public static class SearchRadius
{
    public static readonly int[] LadderKm = [5, 10, 20, 50];
}
