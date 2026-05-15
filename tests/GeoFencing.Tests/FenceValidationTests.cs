using GeoFencing.Models;
using GeoFencing.Services;

namespace GeoFencing.Tests;

public class FenceValidationTests
{
    [Fact]
    public void Validate_Throws_When_NameMissing()
    {
        var request = new CreateFenceRequest
        {
            Name = "  ",
            Points = BuildValidPoints()
        };

        Action action = () => _ = FenceValidation.Validate(request);

        var exception = Assert.Throws<FenceValidationException>(action);
        Assert.Contains("Fence name is required", exception.Message);
    }

    [Fact]
    public void Validate_Throws_When_PointOutsideLatitudeRange()
    {
        var request = new CreateFenceRequest
        {
            Name = "warehouse",
            Points =
            [
                new FencePointDto(91, 77),
                new FencePointDto(12, 78),
                new FencePointDto(13, 77)
            ]
        };

        Action action = () => _ = FenceValidation.Validate(request);

        var exception = Assert.Throws<FenceValidationException>(action);
        Assert.Contains("latitude", exception.Message);
    }

    [Fact]
    public void Validate_Throws_When_ConsecutivePointsAreIdentical()
    {
        var request = new CreateFenceRequest
        {
            Name = "warehouse",
            Points =
            [
                new FencePointDto(12, 77),
                new FencePointDto(12, 77),
                new FencePointDto(13, 78)
            ]
        };

        Action action = () => _ = FenceValidation.Validate(request);

        var exception = Assert.Throws<FenceValidationException>(action);
        Assert.Contains("Consecutive fence points", exception.Message);
    }

    [Fact]
    public void Validate_Returns_NormalizedData_When_RequestIsValid()
    {
        var request = new CreateFenceRequest
        {
            Name = "  warehouse  ",
            Points = BuildValidPoints()
        };

        var result = FenceValidation.Validate(request);

        Assert.Equal("warehouse", result.Name);
        Assert.Equal(3, result.Points.Count);
    }

    private static IReadOnlyList<FencePointDto> BuildValidPoints() =>
    [
        new FencePointDto(12, 77),
        new FencePointDto(12, 78),
        new FencePointDto(13, 77)
    ];
}
