using System.Text.Json;
using GeoFencing.Models;
using Microsoft.Data.Sqlite;

namespace GeoFencing.Services;

public sealed class FenceRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _connectionString;
    private readonly ILogger<FenceRepository> _logger;
    private readonly List<FenceDto> _cache = [];
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FenceRepository(IWebHostEnvironment environment, ILogger<FenceRepository> logger)
    {
        _logger = logger;

        var dataDirectory = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDirectory);

        var databasePath = Path.Combine(dataDirectory, "geofencing.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            var createCommand = connection.CreateCommand();
            createCommand.CommandText =
                """
                CREATE TABLE IF NOT EXISTS fences (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT NOT NULL UNIQUE,
                    points_json TEXT NOT NULL,
                    created_utc TEXT NOT NULL,
                    updated_utc TEXT NOT NULL
                );
                """;

            await createCommand.ExecuteNonQueryAsync(cancellationToken);

            _cache.Clear();
            _cache.AddRange(await LoadAllInternalAsync(connection, cancellationToken));

            _logger.LogInformation("Loaded {FenceCount} fences from database.", _cache.Count);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<FenceDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            return _cache
                .OrderByDescending(fence => fence.UpdatedUtc)
                .ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<FenceDto?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            return _cache
                .OrderByDescending(fence => fence.UpdatedUtc)
                .FirstOrDefault();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<FenceDto> SaveAsync(CreateFenceRequest request, CancellationToken cancellationToken = default)
    {
        var name = request.Name.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Fence name is required.", nameof(request));
        }

        if (request.Points.Count < 3)
        {
            throw new ArgumentException("A fence needs at least three points.", nameof(request));
        }

        await _gate.WaitAsync(cancellationToken);

        try
        {
            var now = DateTimeOffset.UtcNow;

            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            var findCreatedCommand = connection.CreateCommand();
            findCreatedCommand.CommandText = "SELECT created_utc FROM fences WHERE name = $name;";
            findCreatedCommand.Parameters.AddWithValue("$name", name);

            var existingCreatedUtcValue = await findCreatedCommand.ExecuteScalarAsync(cancellationToken);
            var createdUtc = existingCreatedUtcValue is string existingCreatedUtc
                ? DateTimeOffset.Parse(existingCreatedUtc)
                : now;

            var upsertCommand = connection.CreateCommand();
            upsertCommand.CommandText =
                """
                INSERT INTO fences (name, points_json, created_utc, updated_utc)
                VALUES ($name, $pointsJson, $createdUtc, $updatedUtc)
                ON CONFLICT(name) DO UPDATE SET
                    points_json = excluded.points_json,
                    updated_utc = excluded.updated_utc;
                """;
            upsertCommand.Parameters.AddWithValue("$name", name);
            upsertCommand.Parameters.AddWithValue("$pointsJson", JsonSerializer.Serialize(request.Points, JsonOptions));
            upsertCommand.Parameters.AddWithValue("$createdUtc", createdUtc.ToString("O"));
            upsertCommand.Parameters.AddWithValue("$updatedUtc", now.ToString("O"));

            await upsertCommand.ExecuteNonQueryAsync(cancellationToken);

            var getCommand = connection.CreateCommand();
            getCommand.CommandText =
                """
                SELECT id, name, points_json, created_utc, updated_utc
                FROM fences
                WHERE name = $name
                LIMIT 1;
                """;
            getCommand.Parameters.AddWithValue("$name", name);

            await using var reader = await getCommand.ExecuteReaderAsync(cancellationToken);

            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("Fence save completed but the record could not be reloaded.");
            }

            var fence = ReadFence(reader);
            var existingIndex = _cache.FindIndex(item => item.Id == fence.Id);

            if (existingIndex >= 0)
            {
                _cache[existingIndex] = fence;
            }
            else
            {
                _cache.Add(fence);
            }

            return fence;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<IReadOnlyList<FenceDto>> LoadAllInternalAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, name, points_json, created_utc, updated_utc
            FROM fences
            ORDER BY updated_utc DESC;
            """;

        var items = new List<FenceDto>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadFence(reader));
        }

        return items;
    }

    private static FenceDto ReadFence(SqliteDataReader reader)
    {
        var pointsJson = reader.GetString(2);
        var points = JsonSerializer.Deserialize<List<FencePointDto>>(pointsJson, JsonOptions) ?? [];

        return new FenceDto(
            reader.GetInt64(0),
            reader.GetString(1),
            points,
            DateTimeOffset.Parse(reader.GetString(3)),
            DateTimeOffset.Parse(reader.GetString(4))
        );
    }
}
