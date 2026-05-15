using GeoFencing.Models;

namespace GeoFencing.Services;

public sealed class FenceValidationException : Exception
{
    public FenceValidationException(string message)
        : base(message)
    {
    }
}

public static class FenceValidation
{
    public const int MaxPointCount = 500;

    public static (string Name, IReadOnlyList<FencePointDto> Points) Validate(CreateFenceRequest request)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        var points = request.Points;

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new FenceValidationException("Fence name is required.");
        }

        if (points is null)
        {
            throw new FenceValidationException("Fence points are required.");
        }

        if (points.Count < 3)
        {
            throw new FenceValidationException("A fence needs at least three points.");
        }

        if (points.Count > MaxPointCount)
        {
            throw new FenceValidationException($"A fence can contain at most {MaxPointCount} points.");
        }

        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (point.Lat < -90 || point.Lat > 90)
            {
                throw new FenceValidationException($"Point {i + 1} latitude must be between -90 and 90.");
            }

            if (point.Lng < -180 || point.Lng > 180)
            {
                throw new FenceValidationException($"Point {i + 1} longitude must be between -180 and 180.");
            }

            if (i > 0)
            {
                var previous = points[i - 1];
                if (previous.Lat == point.Lat && previous.Lng == point.Lng)
                {
                    throw new FenceValidationException("Consecutive fence points cannot be identical.");
                }
            }
        }

        return (name, points);
    }
}
