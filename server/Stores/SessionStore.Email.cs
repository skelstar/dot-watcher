using Npgsql;

namespace DotWatcher.Server;

// A note of every email the server tries to send (see Email/Email.cs), for the admin page's counts and last failure.
// What kind it was and whether it went: never who it went to.
public partial class SessionStore
{
    /// <summary>Notes older than this are deleted when a new one is written.</summary>
    public static readonly TimeSpan EmailSendRetention = TimeSpan.FromDays(400);

    private static void InitializeEmail(NpgsqlConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS email_sends (
                id      BIGSERIAL PRIMARY KEY,
                kind    TEXT NOT NULL,
                -- "ses", or "log" when the server has no AWS key.
                sender  TEXT NOT NULL,
                sent_at TEXT NOT NULL,
                -- Null when it went.
                error   TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_email_sends_sent_at ON email_sends(sent_at);
            """;
        cmd.ExecuteNonQuery();
    }

    public void RecordEmailSend(string kind, string sender, string? error, DateTimeOffset at)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO email_sends (kind, sender, sent_at, error) VALUES (@kind, @sender, @at, @error);
            DELETE FROM email_sends WHERE sent_at < @cutoff;
            """;
        cmd.Parameters.AddWithValue("@kind", kind);
        cmd.Parameters.AddWithValue("@sender", sender);
        cmd.Parameters.AddWithValue("@at", ToIso(at));
        cmd.Parameters.AddWithValue("@error", (object?)error ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@cutoff", ToIso(at - EmailSendRetention));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Emails sent and failed since <paramref name="since"/>, and the latest failure ever noted.</summary>
    public EmailSendStats GetEmailSendStats(DateTimeOffset since)
    {
        using var conn = Connect();
        int sent, failed;
        using (var counts = conn.CreateCommand())
        {
            counts.CommandText = """
                SELECT COUNT(*) FILTER (WHERE error IS NULL), COUNT(*) FILTER (WHERE error IS NOT NULL)
                FROM email_sends WHERE sent_at >= @since
                """;
            counts.Parameters.AddWithValue("@since", ToIso(since));
            using var reader = counts.ExecuteReader();
            reader.Read();
            sent = Convert.ToInt32(reader.GetInt64(0));
            failed = Convert.ToInt32(reader.GetInt64(1));
        }

        using var last = conn.CreateCommand();
        last.CommandText = "SELECT sent_at, kind, error FROM email_sends WHERE error IS NOT NULL ORDER BY sent_at DESC LIMIT 1";
        using var lastReader = last.ExecuteReader();
        var lastFailure = lastReader.Read()
            ? new EmailFailure(lastReader.GetString(0), lastReader.GetString(1), lastReader.GetString(2))
            : null;

        return new EmailSendStats(sent, failed, lastFailure);
    }
}

public sealed record EmailFailure(string At, string Kind, string Error);

public sealed record EmailSendStats(int Sent, int Failed, EmailFailure? LastFailure);
