using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace DotWatcher.Server.Tests;

public sealed class DotWatcherApiFactory : WebApplicationFactory<global::Program>
{
    // Matches the local Postgres started by `docker compose up -d` at the repo root (see
    // server/README.md's "Local Postgres" section) — dev-only credentials, not used anywhere else.
    private const string BaseConnectionString =
        "Host=localhost;Port=5432;Database=dotwatcher;Username=dotwatcher;Password=dotwatcher-dev";

    private readonly string _schema;
    private readonly bool _ownsSchema;

    private readonly string _recordingsPath = Path.Combine(
        Path.GetTempPath(),
        $"dotwatcher-recordings-{Guid.NewGuid():N}");

    /// <summary>Schema backing this factory's database, so a second factory can be pointed at it.</summary>
    public string Schema => _schema;

    public DotWatcherApiFactory() : this($"test_{Guid.NewGuid():N}", ownsSchema: true)
    {
    }

    /// <summary>
    /// Points at a schema already created by another <see cref="DotWatcherApiFactory"/> (pass its
    /// <see cref="Schema"/>) instead of creating a new one. Lets two factories simulate two
    /// separate server processes sharing one database - e.g. Staging and Production after the
    /// shared-Postgres cutover, where a phone's POST can land on one pod while a viewer polls the
    /// other. This instance doesn't create or drop the schema; the owning factory does both.
    /// </summary>
    public DotWatcherApiFactory(string schema) : this(schema, ownsSchema: false)
    {
    }

    private DotWatcherApiFactory(string schema, bool ownsSchema)
    {
        _schema = schema;
        _ownsSchema = ownsSchema;
        if (!ownsSchema)
            return;

        using var conn = new NpgsqlConnection(BaseConnectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"CREATE SCHEMA IF NOT EXISTS \"{_schema}\"";
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Features switched on for every account (the <c>Features:EnabledForAll</c> config). Crew is on
    /// by default so tests of the crew endpoints need no setup; feature-flag tests set this to empty.
    /// </summary>
    public string[] EnabledForAll { get; init; } = [Features.Crew];

    /// <summary>The <c>Bots:ServiceSecret</c> config. Empty by default: no bot is accepted.</summary>
    public string BotServiceSecret { get; init; } = "";

    /// <summary>Any other config entries (e.g. <c>Bots:ServiceUrl</c>).</summary>
    public Dictionary<string, string> Settings { get; init; } = [];

    /// <summary>The <c>Palette:*</c> config entries (e.g. <c>GoBg</c>). Empty by default: no palette is served.</summary>
    public Dictionary<string, string> Palette { get; init; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, config) =>
        {
            var settings = new Dictionary<string, string?>
            {
                ["BearerToken"] = "test-token",
                ["JwtSigningKey"] = "test-jwt-signing-key-change-me-32-bytes",
                ["ConnectionString"] = $"{BaseConnectionString};SearchPath={_schema}",
                ["RecordingsPath"] = _recordingsPath,
                // Reads of the casual session are normally reused for a few seconds; tests post and
                // read straight back, so they must always see the latest.
                ["Casual:SnapshotSeconds"] = "0",
                // Activity events are normally queued and written in the background; tests read them back.
                ["Activity:WriteImmediately"] = "true",
            };
            if (BotServiceSecret.Length > 0)
                settings["Bots:ServiceSecret"] = BotServiceSecret;
            foreach (var (key, value) in Settings)
                settings[key] = value;
            for (var i = 0; i < EnabledForAll.Length; i++)
                settings[$"Features:EnabledForAll:{i}"] = EnabledForAll[i];
            foreach (var (key, value) in Palette)
                settings[$"Palette:{key}"] = value;
            config.AddInMemoryCollection(settings);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (_ownsSchema)
            TryDropSchema(_schema);
        TryDeleteDirectory(_recordingsPath);
    }

    private static void TryDropSchema(string schema)
    {
        try
        {
            using var conn = new NpgsqlConnection(BaseConnectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE";
            cmd.ExecuteNonQuery();
        }
        catch (NpgsqlException)
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
