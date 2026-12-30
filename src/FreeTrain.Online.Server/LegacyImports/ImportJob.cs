using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Server;

// A legacy import is one job: the save is uploaded once, converted outside the live world's memory, and
// confirmed by loading the converted save. doc/developer/save-content-compatibility.md describes the flow.

/// <summary>Configuration section <c>FreeTrainOnline:LegacyImport</c>.</summary>
public sealed record LegacyImportOptions
{
    public const string Section = "FreeTrainOnline:LegacyImport";
    public const string Subprocess = "subprocess", InProcess = "in-process";
    /// <summary>Where jobs are staged; by default <c>imports</c> in the save directory, the only
    /// persistent path a deployed server can write.</summary>
    public string? Directory { get; init; }
    /// <summary><c>subprocess</c> returns the conversion's memory to the system. <c>in-process</c> is for
    /// platforms that cannot start a process.</summary>
    public string Runner { get; init; } = Subprocess;
    /// <summary>The largest legacy save converted. SOAP saves of 1000 × 1000 maps exceed 300 MiB, so they
    /// must arrive in a zip archive: no upload may exceed <see cref="SaveCodec.MaximumBytes"/>.</summary>
    public long MaximumBytes { get; init; } = 512L * 1024 * 1024;
    /// <summary>Managed heap limit of the subprocess; 0 leaves it to the runtime. The 315 MiB SOAP
    /// save of a 1000 × 1000 map needs 1.6 GiB, and the process itself about 150 MiB more.</summary>
    public long WorkerMemoryBytes { get; init; }
    /// <summary>A job is deleted this long after it was created.</summary>
    public TimeSpan Retention { get; init; } = TimeSpan.FromHours(24);
    /// <summary>How long the stopped game waits for the Owner to confirm a converted map. After that it
    /// continues; the map can still be confirmed.</summary>
    public TimeSpan ReviewTime { get; init; } = TimeSpan.FromMinutes(10);

    public void Validate()
    {
        if (Runner is not (Subprocess or InProcess)) throw new InvalidOperationException($"{Section}:Runner must be {Subprocess} or {InProcess}.");
        if (MaximumBytes < 1) throw new InvalidOperationException($"{Section}:MaximumBytes must be positive.");
        if (WorkerMemoryBytes < 0) throw new InvalidOperationException($"{Section}:WorkerMemoryBytes cannot be negative.");
        if (Retention < TimeSpan.FromMinutes(1)) throw new InvalidOperationException($"{Section}:Retention must be at least one minute.");
        if (ReviewTime < TimeSpan.Zero) throw new InvalidOperationException($"{Section}:ReviewTime cannot be negative.");
    }
}

[JsonConverter(typeof(ImportJobStateConverter))]
public enum ImportJobState { Created, Uploaded, Queued, Running, Ready, Failed }
internal sealed class ImportJobStateConverter() : JsonStringEnumConverter<ImportJobState>(JsonNamingPolicy.CamelCase);

/// <summary>What a worker needs besides the input. The limits travel with the job, so a worker needs no
/// server configuration.</summary>
public sealed record ImportJobMeta(string JobId, string FileName, long SizeBytes, string Locale, long MaximumBytes, int MaximumMapCells,
    DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt)
{
    /// <summary>What the Owner allowed to be replaced by something similar.</summary>
    public LegacySubstitutionOptions Substitute { get; init; } = LegacySubstitutionOptions.None;
}

/// <summary>The one mutable part of a job. The server writes it until the job is queued, then the worker.</summary>
public sealed record ImportJobStatus(ImportJobState State, string? SourceSha256 = null, string? Phase = null, int Step = 0, int Steps = 0,
    double Fraction = 0, string? ErrorCode = null, string? ErrorDetail = null);

/// <summary>The outcome shown before confirmation. <see cref="ServerBuild"/> and <see cref="CatalogHash"/> are the
/// worker's own; a server with other code or content must not load the save.</summary>
public sealed record ImportJobResult(string Digest, JsonElement Report, string Text, IReadOnlyList<LegacyReportCount> Kept,
    IReadOnlyList<LegacyReportCount> Removed, bool Importable, long SaveBytes, string SaveSha256, string ServerBuild, string CatalogHash,
    JsonElement Notes)
{
    /// <summary>Objects replaced by similar ones, by kind; empty unless the Owner allowed it.</summary>
    public IReadOnlyList<LegacyReportCount> Substituted { get; init; } = [];
}

public static class ImportJobIdentity
{
    /// <summary>Module version IDs are derived from the compiled code, so they change with any rebuild of changed source.</summary>
    public static string ServerBuild { get; } = Hash(new[] { typeof(ImportJobIdentity), typeof(LegacyImport), typeof(SaveCodec), typeof(OptionalPluginRegistry), typeof(RailwayProfile) }
        .Select(t => t.Assembly).Distinct().Select(a => a.ManifestModule.ModuleVersionId.ToString("N")));
    public static string CatalogHash(OptionalPluginRegistry registry) =>
        Hash([PreparedContentCatalog.BundledPack.PreparedPackHash, registry.Content.SetHash]);
    private static string Hash(IEnumerable<string> parts) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));
}
