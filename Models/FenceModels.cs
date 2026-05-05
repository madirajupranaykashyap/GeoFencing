namespace GeoFencing.Models;

public sealed record FencePointDto(double Lat, double Lng);

public sealed record FenceDto(
    long Id,
    string Name,
    IReadOnlyList<FencePointDto> Points,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc
);

public sealed record CreateFenceRequest(string Name, IReadOnlyList<FencePointDto> Points);
