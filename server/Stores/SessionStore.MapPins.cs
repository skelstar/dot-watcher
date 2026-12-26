using Npgsql;

namespace DotWatcher.Server;

// Message pins (see .ai/plans/session-map-pins.md and MapPinModels.cs). Named-session pins live in
// session_pins: any runner in the session can drop one, everyone in it sees them, and the author or the
// session's owner can delete one. Casual pins live in casual_pins and belong to the person, not the run:
// they outlast it, and are gone once neither that person nor anyone in their crew or active groups has
// been tracking for CasualPinLinger. One dropped while its owner was in a group belongs to that group (the
// one joined most recently): only people in it now see it, the owner included. One dropped outside any
// group is hidden from anyone who is in a group now. (The older casual_run_pins table is left to older
// servers, which delete from it on stop.)
public partial class SessionStore
{
    // ---- Named sessions ------------------------------------------------------------------------

    /// <summary>
    /// The session's pins for a member, oldest first, leaving out anyone the viewer has blocked or been
    /// blocked by. <paramref name="viewerId"/> null is the tokenless web viewer: no blocks, nothing is theirs.
    /// </summary>
    public IReadOnlyList<MapMessagePin> GetSessionPins(string sessionId, string? viewerId)
    {
        using var conn = Connect();
        IReadOnlySet<string> blocked = viewerId is null ? new HashSet<string>() : GetBlockedPartyIds(conn, viewerId);
        var ownerId = GetSessionOwnerId(conn, sessionId);
        var isOwner = viewerId is not null && ownerId == viewerId;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.id, p.user_id, p.display_name, p.lat, p.lon, p.message, p.created_at,
                   (SELECT m.race_number FROM session_members m JOIN app_sessions s ON s.id = m.session_id
                    WHERE m.session_id = p.session_id AND m.user_id = p.user_id AND s.shown_by = @number)
            FROM session_pins p
            WHERE p.session_id = @sessionId
            ORDER BY p.created_at, p.id
            """;
        cmd.Parameters.AddWithValue("@number", GroupShownBy.Number);
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        using var reader = cmd.ExecuteReader();
        var pins = new List<MapMessagePin>();
        while (reader.Read())
        {
            var authorId = reader.GetString(1);
            if (blocked.Contains(authorId))
                continue;
            var isMine = viewerId is not null && authorId == viewerId;
            pins.Add(new MapMessagePin(
                reader.GetString(0),
                reader.GetString(2),
                reader.GetDouble(3),
                reader.GetDouble(4),
                reader.GetString(5),
                DateTimeOffset.Parse(reader.GetString(6)),
                IsMine: isMine,
                CanDelete: isMine || isOwner,
                IsOrganiser: authorId == ownerId,
                RaceNumber: reader.IsDBNull(7) ? null : reader.GetString(7)));
        }
        return pins;
    }

    /// <summary>Drops a pin in a session the caller is a runner in (the controller checks that), as their session name.</summary>
    public MapPinCreateResult CreateSessionPin(string sessionId, string userId, double latitude, double longitude, string message, DateTimeOffset now)
    {
        using var conn = Connect();
        var membership = GetMembership(conn, sessionId, userId);
        if (membership is null)
            return new MapPinCreateResult(MapPinCreateOutcome.NoRun);

        using var tx = conn.BeginTransaction();
        // Serialise creates per session so two at once can't both slip under the cap.
        using (var lockCmd = conn.CreateCommand())
        {
            lockCmd.Transaction = tx;
            lockCmd.CommandText = "SELECT pg_advisory_xact_lock(hashtext('session_pins:' || @sessionId))";
            lockCmd.Parameters.AddWithValue("@sessionId", sessionId);
            lockCmd.ExecuteNonQuery();
        }

        var isOrganiser = GetSessionOwnerId(conn, sessionId) == userId;
        var allowance = isOrganiser ? MapPinRules.MaxPinsPerOrganiser : MapPinRules.MaxPinsPerMember;
        if (CountRows(conn, tx, "SELECT COUNT(1) FROM session_pins WHERE session_id = @id AND user_id = @userId", sessionId, userId) >= allowance)
            return new MapPinCreateResult(MapPinCreateOutcome.OutOfPins);
        if (CountRows(conn, tx, "SELECT COUNT(1) FROM session_pins WHERE session_id = @id", sessionId) >= MapPinRules.MaxPinsPerSession)
            return new MapPinCreateResult(MapPinCreateOutcome.Full);

        var pin = new MapMessagePin(Guid.NewGuid().ToString(), membership.DisplayName, latitude, longitude, message, now, IsMine: true, CanDelete: true, IsOrganiser: isOrganiser,
            RaceNumber: GetRaceNumber(conn, sessionId, userId));
        using (var insert = conn.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO session_pins (id, session_id, user_id, display_name, lat, lon, message, created_at)
                VALUES (@id, @sessionId, @userId, @displayName, @lat, @lon, @message, @createdAt)
                """;
            insert.Parameters.AddWithValue("@id", pin.Id);
            insert.Parameters.AddWithValue("@sessionId", sessionId);
            insert.Parameters.AddWithValue("@userId", userId);
            insert.Parameters.AddWithValue("@displayName", pin.Author);
            insert.Parameters.AddWithValue("@lat", latitude);
            insert.Parameters.AddWithValue("@lon", longitude);
            insert.Parameters.AddWithValue("@message", message);
            insert.Parameters.AddWithValue("@createdAt", ToIso(now));
            insert.ExecuteNonQuery();
        }
        tx.Commit();
        return new MapPinCreateResult(MapPinCreateOutcome.Created, pin);
    }

    /// <summary>
    /// Deletes a session pin if the caller wrote it or owns the session. Null when there is no such pin
    /// in the session; false when it exists but the caller may not delete it.
    /// </summary>
    public bool? DeleteSessionPin(string sessionId, string pinId, string userId)
    {
        using var conn = Connect();
        using var lookup = conn.CreateCommand();
        lookup.CommandText = "SELECT user_id FROM session_pins WHERE id = @id AND session_id = @sessionId";
        lookup.Parameters.AddWithValue("@id", pinId);
        lookup.Parameters.AddWithValue("@sessionId", sessionId);
        if (lookup.ExecuteScalar() is not string authorId)
            return null;
        if (authorId != userId && GetSessionOwnerId(conn, sessionId) != userId)
            return false;

        using var delete = conn.CreateCommand();
        delete.CommandText = "DELETE FROM session_pins WHERE id = @id";
        delete.Parameters.AddWithValue("@id", pinId);
        delete.ExecuteNonQuery();
        return true;
    }

    private static string? GetSessionOwnerId(NpgsqlConnection conn, string sessionId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT owner_user_id FROM app_sessions WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", sessionId);
        return cmd.ExecuteScalar() as string;
    }

    private static long CountRows(NpgsqlConnection conn, NpgsqlTransaction tx, string sql, string id, string? userId = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("@id", id);
        if (userId is not null)
            cmd.Parameters.AddWithValue("@userId", userId);
        return (long)(cmd.ExecuteScalar() ?? 0L);
    }

    // ---- Casual runs ---------------------------------------------------------------------------

    /// <summary>How long a casual pin stays after its owner, crew and group members were last tracking.</summary>
    public static readonly TimeSpan CasualPinLinger = TimeSpan.FromMinutes(30);

    // True for a row `p` of casual_pins while its owner, or anyone in their crew or in a group with them
    // (@activeGroups), has been tracking since @since: a run that ended since then, or an open one that
    // started or was heard from since then.
    private const string CasualPinStillWanted = """
        EXISTS (
            SELECT 1 FROM casual_runs r
            WHERE (r.user_id = p.user_id OR r.user_id IN (
                      SELECT CASE WHEN l.user_low_id = p.user_id THEN l.user_high_id ELSE l.user_low_id END
                      FROM crew_links l
                      WHERE (l.user_low_id = p.user_id OR l.user_high_id = p.user_id)
                        AND NOT EXISTS (
                            SELECT 1 FROM blocked_users b
                            WHERE (b.blocker_user_id = l.user_low_id AND b.blocked_user_id = l.user_high_id)
                               OR (b.blocker_user_id = l.user_high_id AND b.blocked_user_id = l.user_low_id)))
                  OR r.user_id IN (
                      SELECT other.user_id
                      FROM session_members mine
                      JOIN session_members other
                        ON other.session_id = mine.session_id AND other.user_id <> mine.user_id AND other.left_at IS NULL
                      WHERE mine.user_id = p.user_id AND mine.left_at IS NULL AND mine.session_id = ANY(@activeGroups)
                        AND NOT EXISTS (
                            SELECT 1 FROM blocked_users b
                            WHERE (b.blocker_user_id = mine.user_id AND b.blocked_user_id = other.user_id)
                               OR (b.blocker_user_id = other.user_id AND b.blocked_user_id = mine.user_id))))
              AND (r.ended_at >= @since
                   OR (r.ended_at IS NULL AND (r.started_at >= @since OR EXISTS (
                       SELECT 1 FROM location_updates u
                       WHERE u.casual_run_id = r.id AND u.received_at >= @since))))
        )
        """;

    /// <summary>
    /// Drops a pin for the caller, who must be out: <see cref="MapPinCreateOutcome.NoRun"/> when they
    /// aren't.
    /// </summary>
    public MapPinCreateResult CreateCasualPin(string userId, double latitude, double longitude, string message, DateTimeOffset now)
    {
        if (GetOpenCasualRun(userId, now) is not { } run)
            return new MapPinCreateResult(MapPinCreateOutcome.NoRun);

        using var conn = Connect();
        // A pin goes to one group, the one joined most recently, or to none.
        var groupId = GetActiveGroupIds(conn, userId, now).FirstOrDefault();
        using var tx = conn.BeginTransaction();
        // Serialise creates so two at once can't both slip under a limit: per group for its pins, else per person.
        using (var lockCmd = conn.CreateCommand())
        {
            lockCmd.Transaction = tx;
            lockCmd.CommandText = "SELECT pg_advisory_xact_lock(hashtext('casual_pins:' || @key))";
            lockCmd.Parameters.AddWithValue("@key", groupId ?? userId);
            lockCmd.ExecuteNonQuery();
        }

        var room = GetCasualPinRoom(conn, tx, userId, groupId);
        if (room.Total <= 0)
            return new MapPinCreateResult(MapPinCreateOutcome.Full);
        if (room.Own <= 0)
            return new MapPinCreateResult(MapPinCreateOutcome.OutOfPins);

        var id = Guid.NewGuid().ToString();
        using (var insert = conn.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO casual_pins (id, user_id, lat, lon, message, created_at, group_ids)
                VALUES (@id, @userId, @lat, @lon, @message, @createdAt, @groupIds)
                """;
            insert.Parameters.AddWithValue("@id", id);
            insert.Parameters.AddWithValue("@userId", userId);
            insert.Parameters.AddWithValue("@lat", latitude);
            insert.Parameters.AddWithValue("@lon", longitude);
            insert.Parameters.AddWithValue("@message", message);
            insert.Parameters.AddWithValue("@createdAt", ToIso(now));
            insert.Parameters.AddWithValue("@groupIds", groupId is null ? DBNull.Value : new[] { groupId });
            insert.ExecuteNonQuery();
        }
        tx.Commit();

        var author = GetUserDisplayName(conn, userId) ?? "";
        var organises = groupId is not null && GetSessionOwnerId(conn, groupId) == userId;
        return new MapPinCreateResult(
            MapPinCreateOutcome.Created,
            new MapMessagePin(id, author, latitude, longitude, message, now, IsMine: true, CanDelete: true, IsOrganiser: organises,
                RaceNumber: groupId is null ? null : GetRaceNumber(conn, groupId, userId)),
            run.Id);
    }

    /// <summary>
    /// How many more Go pins fit, for this person (<c>Own</c>) and for everyone together (<c>Total</c>).
    /// In a group it is a named session's limits: the organiser's or a member's, and the session's overall.
    /// Outside one, the person's own Go limit.
    /// </summary>
    private (int Own, int Total) GetCasualPinRoom(NpgsqlConnection conn, NpgsqlTransaction? tx, string userId, string? groupId)
    {
        var allowance = groupId is null ? MapPinRules.MaxCasualPinsPerPerson
            : GetSessionOwnerId(conn, groupId) == userId ? MapPinRules.MaxPinsPerOrganiser
            : MapPinRules.MaxPinsPerMember;

        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = groupId is null
            ? "SELECT COUNT(1), COUNT(1) FROM casual_pins WHERE user_id = @userId AND group_ids IS NULL"
            : "SELECT COUNT(1) FILTER (WHERE user_id = @userId), COUNT(1) FROM casual_pins WHERE @groupId = ANY(group_ids)";
        cmd.Parameters.AddWithValue("@userId", userId);
        if (groupId is not null)
            cmd.Parameters.AddWithValue("@groupId", groupId);
        using var reader = cmd.ExecuteReader();
        reader.Read();
        var own = Math.Max(0, allowance - (int)reader.GetInt64(0));
        var total = groupId is null ? own : Math.Max(0, MapPinRules.MaxPinsPerSession - (int)reader.GetInt64(1));
        return (own, total);
    }

    /// <summary>
    /// How many more Go pins this person can drop now, and the name of the group one would belong to.
    /// </summary>
    private (int Left, string? Group) GetCasualPinStatus(NpgsqlConnection conn, string userId, DateTimeOffset now)
    {
        var groupId = GetActiveGroupIds(conn, userId, now).FirstOrDefault();
        var room = GetCasualPinRoom(conn, null, userId, groupId);
        var left = Math.Min(room.Own, room.Total);
        if (groupId is null)
            return (left, null);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT session_name FROM app_sessions WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", groupId);
        return (left, cmd.ExecuteScalar() as string);
    }

    /// <summary>Deletes one of the caller's pins, whether or not they are out. False when they have no such pin.</summary>
    public bool DeleteCasualPin(string userId, string pinId)
    {
        using var conn = Connect();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM casual_pins WHERE id = @id AND user_id = @userId";
        cmd.Parameters.AddWithValue("@id", pinId);
        cmd.Parameters.AddWithValue("@userId", userId);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>
    /// Deletes pins nobody has been tracking near in time for. Must run before anything that would make
    /// someone look recently active again (a new run, or ending a long-silent one), or an expired pin
    /// that hadn't been deleted yet would come back.
    /// </summary>
    private void DeleteExpiredCasualPins(NpgsqlConnection conn, DateTimeOffset now)
    {
        var activeGroups = GetActivePinOwnerGroups(conn, now);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"DELETE FROM casual_pins p WHERE NOT {CasualPinStillWanted}";
        cmd.Parameters.AddWithValue("@since", ToIso(now - CasualPinLinger));
        cmd.Parameters.AddWithValue("@activeGroups", activeGroups);
        cmd.ExecuteNonQuery();
    }

    /// <summary>The still-active groups that anyone with a casual pin is a member of.</summary>
    private string[] GetActivePinOwnerGroups(NpgsqlConnection conn, DateTimeOffset now)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT s.id, s.created_at, s.max_length_hours
            FROM app_sessions s
            WHERE s.archived_at IS NULL
              AND s.id <> @casualSessionId
              AND s.id <> @demoSessionId
              AND s.id IN (
                  SELECT m.session_id FROM session_members m
                  WHERE m.left_at IS NULL AND m.user_id IN (SELECT user_id FROM casual_pins))
            """;
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
        cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");
        using var reader = cmd.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read())
        {
            int? maxLengthHours = reader.IsDBNull(2) ? null : reader.GetInt16(2);
            if (IsGroupActive(DateTimeOffset.Parse(reader.GetString(1)), maxLengthHours, now))
                ids.Add(reader.GetString(0));
        }
        return ids.ToArray();
    }

    /// <summary>The active groups this person is in now, the one joined most recently first.</summary>
    private string[] GetActiveGroupIds(NpgsqlConnection conn, string userId, DateTimeOffset now)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT s.id, s.created_at, s.max_length_hours
            FROM session_members m
            JOIN app_sessions s ON s.id = m.session_id
            WHERE m.user_id = @userId AND m.left_at IS NULL AND s.archived_at IS NULL
              AND s.id <> @casualSessionId
              AND s.id <> @demoSessionId
            ORDER BY m.joined_at DESC, s.created_at DESC
            """;
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@casualSessionId", CasualSessionId);
        cmd.Parameters.AddWithValue("@demoSessionId", DemoSessionId ?? "");
        using var reader = cmd.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read())
        {
            int? maxLengthHours = reader.IsDBNull(2) ? null : reader.GetInt16(2);
            if (IsGroupActive(DateTimeOffset.Parse(reader.GetString(1)), maxLengthHours, now))
                ids.Add(reader.GetString(0));
        }
        return ids.ToArray();
    }

    /// <summary>
    /// The unexpired pins of these people that the viewer may be sent, grouped by owner, oldest first. A null
    /// <paramref name="viewerId"/> is a watch link, which is in no group. <see cref="CasualVisibility.ForViewer"/>
    /// applies the crew, block and group rules on top.
    /// </summary>
    private Dictionary<string, List<StoredCasualPin>> GetCasualPins(
        NpgsqlConnection conn, string? viewerId, IReadOnlyCollection<string> userIds, DateTimeOffset now)
    {
        var pins = new Dictionary<string, List<StoredCasualPin>>();
        if (userIds.Count == 0)
            return pins;

        var activeGroups = GetActivePinOwnerGroups(conn, now);
        var viewerGroups = viewerId is null ? [] : GetActiveGroupIds(conn, viewerId, now);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT p.id, p.user_id, p.lat, p.lon, p.message, p.created_at, o.display_name, o.casual_visible_to_crew,
                   EXISTS (SELECT 1 FROM app_sessions s WHERE s.id = ANY(p.group_ids) AND s.owner_user_id = p.user_id),
                   (SELECT m.race_number FROM session_members m JOIN app_sessions s ON s.id = m.session_id
                    WHERE m.session_id = ANY(p.group_ids) AND m.user_id = p.user_id AND s.shown_by = @number
                    LIMIT 1)
            FROM casual_pins p
            JOIN users o ON o.id = p.user_id
            WHERE p.user_id = ANY(@userIds) AND {CasualPinStillWanted}
              AND CASE WHEN cardinality(@viewerGroups) = 0 THEN p.group_ids IS NULL
                       ELSE COALESCE(p.group_ids && @viewerGroups, FALSE) END
            ORDER BY p.created_at, p.id
            """;
        cmd.Parameters.AddWithValue("@userIds", userIds.ToArray());
        cmd.Parameters.AddWithValue("@since", ToIso(now - CasualPinLinger));
        cmd.Parameters.AddWithValue("@activeGroups", activeGroups);
        cmd.Parameters.AddWithValue("@viewerGroups", viewerGroups);
        cmd.Parameters.AddWithValue("@number", GroupShownBy.Number);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var pin = new StoredCasualPin(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetDouble(2),
                reader.GetDouble(3),
                reader.GetString(4),
                DateTimeOffset.Parse(reader.GetString(5)),
                reader.GetString(6),
                reader.GetBoolean(7),
                reader.GetBoolean(8),
                reader.IsDBNull(9) ? null : reader.GetString(9));
            if (!pins.TryGetValue(pin.UserId, out var list))
                pins[pin.UserId] = list = [];
            list.Add(pin);
        }
        return pins;
    }

    /// <summary>
    /// The pins on a watch link: those the runner dropped during that run, outside any group, labelled with their initials.
    /// The link ends with the run, so it never shows a pin after the runner has stopped.
    /// </summary>
    private IReadOnlyList<MapMessagePin> GetCasualWatchPins(
        NpgsqlConnection conn, string userId, DateTimeOffset runStartedAt, string label, DateTimeOffset now) =>
        GetCasualPins(conn, viewerId: null, [userId], now).TryGetValue(userId, out var pins)
            ? pins.Where(p => p.CreatedAt >= runStartedAt)
                .Select(p => new MapMessagePin(p.Id, label, p.Latitude, p.Longitude, p.Message, p.CreatedAt))
                .ToList()
            : [];

    /// <summary>The person's number in a group shown by number; null in any other group, or when they have none.</summary>
    private static string? GetRaceNumber(NpgsqlConnection conn, string sessionId, string userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT m.race_number FROM session_members m JOIN app_sessions s ON s.id = m.session_id
            WHERE m.session_id = @sessionId AND m.user_id = @userId AND s.shown_by = @number
            """;
        cmd.Parameters.AddWithValue("@sessionId", sessionId);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@number", GroupShownBy.Number);
        return cmd.ExecuteScalar() as string;
    }

    private static string? GetUserDisplayName(NpgsqlConnection conn, string userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT display_name FROM users WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", userId);
        return cmd.ExecuteScalar() as string;
    }
}
