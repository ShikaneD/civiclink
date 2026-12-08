namespace CivicLink.Domain;

public sealed record Municipality(Guid Id, string Code, string Name);

/// <summary>
/// Gauteng metros with fixed IDs. Codes follow the Municipal Demarcation Board abbreviations (verify against the MDB list).
/// Interim reference data: it moves to a database table with boundary geometry once boundary data licensing is confirmed.
/// </summary>
public static class KnownMunicipalities
{
    public static readonly Municipality Tshwane = new(Guid.Parse("6d1b1e0a-6a43-4b5c-9a3f-0c0f2a7d1001"), "TSH", "City of Tshwane");
    public static readonly Municipality Johannesburg = new(Guid.Parse("6d1b1e0a-6a43-4b5c-9a3f-0c0f2a7d1002"), "JHB", "City of Johannesburg");
    public static readonly Municipality Ekurhuleni = new(Guid.Parse("6d1b1e0a-6a43-4b5c-9a3f-0c0f2a7d1003"), "EKU", "City of Ekurhuleni");

    public static IReadOnlyList<Municipality> All { get; } = [Tshwane, Johannesburg, Ekurhuleni];

    public static Municipality? FindByCode(string? code) =>
        All.FirstOrDefault(m => string.Equals(m.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static Municipality? FindById(Guid id) => All.FirstOrDefault(m => m.Id == id);
}
