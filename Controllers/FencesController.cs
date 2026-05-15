using GeoFencing.Models;
using GeoFencing.Services;
using Microsoft.AspNetCore.Mvc;

namespace GeoFencing.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class FencesController : ControllerBase
{
    private readonly IFenceRepository _repository;

    public FencesController(IFenceRepository repository)
    {
        _repository = repository;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FenceDto>>> GetAll(CancellationToken cancellationToken)
    {
        var fences = await _repository.GetAllAsync(cancellationToken);
        return Ok(fences);
    }

    [HttpGet("latest")]
    public async Task<ActionResult<FenceDto>> GetLatest(CancellationToken cancellationToken)
    {
        var fence = await _repository.GetLatestAsync(cancellationToken);

        if (fence is null)
        {
            return NotFound();
        }

        return Ok(fence);
    }

    [HttpPost]
    public async Task<ActionResult<FenceDto>> Save(
        [FromBody] CreateFenceRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return ValidationProblem(new ValidationProblemDetails
            {
                Title = "Invalid fence",
                Detail = "Request body is required.",
                Status = StatusCodes.Status400BadRequest
            });
        }

        try
        {
            var fence = await _repository.SaveAsync(request, cancellationToken);
            return Ok(fence);
        }
        catch (FenceValidationException exception)
        {
            return ValidationProblem(new ValidationProblemDetails
            {
                Title = "Invalid fence",
                Detail = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
    }
}
