using System.Text.Json;
using System.Text.Json.Serialization;

namespace JxrHdr.Core;

/// <summary>Stores reusable job presets in per-user application data.</summary>
public sealed class HistoryStore
{
    private const int MaximumEntries = 20;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public HistoryStore(string? path = null)
    {
        FilePath = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JxrHdr",
            "history.json");
    }

    public string FilePath { get; }

    public async Task<IReadOnlyList<JobHistoryEntry>> LoadAsync(CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(FilePath))
            {
                return Array.Empty<JobHistoryEntry>();
            }

            await using var stream = File.OpenRead(FilePath);
            var entries = await JsonSerializer.DeserializeAsync<List<JobHistoryEntry>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return (entries ?? [])
                .OrderByDescending(entry => entry.CompletedAt)
                .Take(MaximumEntries)
                .ToArray();
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task AddAsync(JobHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var existing = File.Exists(FilePath)
                ? await ReadUnsafeAsync(cancellationToken).ConfigureAwait(false)
                : [];
            var entries = existing
                .Where(item => item.Id != entry.Id)
                .Prepend(entry)
                .OrderByDescending(item => item.CompletedAt)
                .Take(MaximumEntries)
                .ToArray();

            var directory = Path.GetDirectoryName(FilePath)!;
            Directory.CreateDirectory(directory);
            var temporaryPath = $"{FilePath}.{Guid.NewGuid():N}.tmp";
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, entries, JsonOptions, cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<List<JobHistoryEntry>> ReadUnsafeAsync(CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(FilePath);
        return await JsonSerializer.DeserializeAsync<List<JobHistoryEntry>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false) ?? [];
    }
}
