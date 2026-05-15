using GeoFencing.Controllers;
using GeoFencing.Models;
using GeoFencing.Services;
using Microsoft.AspNetCore.Mvc;

namespace GeoFencing.Tests;

public class FencesControllerTests
{
    [Fact]
    public async Task Save_ReturnsValidationProblem_WhenRequestBodyMissing()
    {
        var controller = new FencesController(new FakeFenceRepository());

        var result = await controller.Save(null!, CancellationToken.None);

        var objectResult = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(400, objectResult.StatusCode);
        var details = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        Assert.Equal("Invalid fence", details.Title);
    }

    [Fact]
    public async Task Save_ReturnsValidationProblem_WhenValidationFails()
    {
        var repository = new FakeFenceRepository
        {
            SaveException = new FenceValidationException("Fence name is required.")
        };
        var controller = new FencesController(repository);

        var result = await controller.Save(new CreateFenceRequest(), CancellationToken.None);

        var objectResult = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(400, objectResult.StatusCode);
        var details = Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        Assert.Contains("Fence name is required", details.Detail);
    }

    [Fact]
    public async Task GetLatest_ReturnsNotFound_WhenRepositoryEmpty()
    {
        var controller = new FencesController(new FakeFenceRepository());

        var result = await controller.GetLatest(CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    private sealed class FakeFenceRepository : IFenceRepository
    {
        public Exception? SaveException { get; set; }

        public Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<FenceDto>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyList<FenceDto>>([]);
        }

        public Task<FenceDto?> GetLatestAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult<FenceDto?>(null);
        }

        public Task<FenceDto> SaveAsync(CreateFenceRequest request, CancellationToken cancellationToken = default)
        {
            if (SaveException is not null)
            {
                throw SaveException;
            }

            return Task.FromResult(new FenceDto(
                1,
                "test",
                [
                    new FencePointDto(12, 77),
                    new FencePointDto(12, 78),
                    new FencePointDto(13, 77)
                ],
                DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow));
        }
    }
}
