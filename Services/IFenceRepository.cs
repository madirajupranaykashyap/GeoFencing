using GeoFencing.Models;

namespace GeoFencing.Services;

public interface IFenceRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FenceDto>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<FenceDto?> GetLatestAsync(CancellationToken cancellationToken = default);

    Task<FenceDto> SaveAsync(CreateFenceRequest request, CancellationToken cancellationToken = default);
}
