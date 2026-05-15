using System.ComponentModel.DataAnnotations;

namespace GeoFencing.Models;

public sealed record FencePointDto(double Lat, double Lng);

public sealed record FenceDto(
    long Id,
    string Name,
    IReadOnlyList<FencePointDto> Points,
    DateTimeOffset CreatedUtc,
    DateTimeOffset UpdatedUtc
);

public sealed class CreateFenceRequest
{
    [Required]
    [StringLength(100, MinimumLength = 1)]
    public string? Name { get; init; }

    [Required]
    [MinLength(3)]
    public IReadOnlyList<FencePointDto>? Points { get; init; }
}
