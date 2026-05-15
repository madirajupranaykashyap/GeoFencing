using System.Text.Json;
using System.Globalization;
using GeoFencing.Models;
using Microsoft.Data.Sqlite;

namespace GeoFencing.Services;

public sealed class FenceRepository : IFenceRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _connectionString;
    private readonly ILogger<FenceRepository> _logger;
    private FenceDto[] _cache = [];
    private readonly SemaphoreSlim _writeGate = new(1, 1);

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
        await _writeGate.WaitAsync(cancellationToken);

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

            _cache = (await LoadAllInternalAsync(connection, cancellationToken))
                .OrderByDescending(fence => fence.UpdatedUtc)
                .ToArray();

            _logger.LogInformation("Loaded {FenceCount} fences from database.", _cache.Length);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public Task<IReadOnlyList<FenceDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<FenceDto>>(_cache.ToArray());
    }

    public Task<FenceDto?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_cache.FirstOrDefault());
    }

    public async Task<FenceDto> SaveAsync(CreateFenceRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (name, points) = FenceValidation.Validate(request);

        await _writeGate.WaitAsync(cancellationToken);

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
                ? ParseTimestamp(existingCreatedUtc)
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
            upsertCommand.Parameters.AddWithValue("$pointsJson", JsonSerializer.Serialize(points, JsonOptions));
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
            _cache = UpsertSnapshot(_cache, fence);

            return fence;
        }
        finally
        {
            _writeGate.Release();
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
            ParseTimestamp(reader.GetString(3)),
            ParseTimestamp(reader.GetString(4))
        );
    }

    private static DateTimeOffset ParseTimestamp(string value)
    {
        return DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    }

    private static FenceDto[] UpsertSnapshot(IReadOnlyList<FenceDto> existing, FenceDto updated)
    {
        var list = existing.ToList();
        var existingIndex = list.FindIndex(item => item.Id == updated.Id);

        if (existingIndex >= 0)
        {
            list[existingIndex] = updated;
        }
        else
        {
            list.Add(updated);
        }

        return list
            .OrderByDescending(item => item.UpdatedUtc)
            .ToArray();
    }
}
