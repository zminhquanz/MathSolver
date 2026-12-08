using SQLite;
using System.Globalization;
using System.Text;

namespace MathSolver.Services;

internal sealed record Player(Guid Id, string Name);
internal sealed record PlayerSelection(IReadOnlyList<Player> Players, Player? Active);
internal sealed record PlayerQuizAttempt(Guid Id, string Topic, string Subtype, string Mode, int Stars,
    bool IsWordProblem, bool IsFraction, bool IsMixedNumber, bool IsCorrect, DateTimeOffset? SubmittedAt = null);
internal sealed record PlayerProgress(long Correct, long Incorrect, IReadOnlyList<BadgeProgress> Badges);
internal sealed record BadgeProgress(string Key, int Target, int Current, DateTimeOffset? UnlockedAt, bool IsAdvanced);

internal sealed class PlayerProgressStore(string databasePath)
{
    internal const int MaxNameLength = 32;
    private const int AdvancedStreak = 20;
    private const int StudyDayTarget = 7;

    private static readonly (string Key, int Target, bool IsAdvanced, Func<AttemptTotals, long> Count)[] BadgeDefinitions =
    [
        ("FirstCorrect", 1, false, totals => totals.Correct),
        ("Fractions", 20, false, totals => totals.Fractions),
        ("MixedNumbers", 15, false, totals => totals.MixedNumbers),
        ("WordProblems", 10, false, totals => totals.WordProblems),
        ("Streak", 5, false, totals => totals.Streak),
        ("Challenge", 10, false, totals => totals.Challenge),
        ("Century", 100, true, totals => totals.Correct),
        ("FiveHundred", 500, true, totals => totals.Correct),
        ("StreakTwenty", AdvancedStreak, true, totals => totals.Streak),
        ("FiveStarMaster", 30, true, totals => totals.FiveStar),
        ("EssayMaster", 25, true, totals => totals.Essays),
        ("Explorer", 5, true, totals => totals.Topics),
        ("StudyDays", StudyDayTarget, true, totals => totals.StudyDays)
    ];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _schemaReady;

    internal Task<PlayerSelection> GetPlayersAsync() => WithDatabaseAsync(db =>
    {
        var players = db.Query<PlayerRow>("SELECT Id, Name FROM Players ORDER BY NameKey, Id")
            .Select(row => new Player(Guid.Parse(row.Id), row.Name)).ToArray();
        string? selectedId = db.ExecuteScalar<string>("SELECT PlayerId FROM ActivePlayer WHERE Slot = 1");
        var active = players.FirstOrDefault(player => Key(player.Id) == selectedId) ?? players.FirstOrDefault();
        return new PlayerSelection(players, active);
    });

    internal Task<Player?> CreatePlayerAsync(string name)
    {
        string? normalized = NormalizeName(name);
        if (normalized is null) return Task.FromResult<Player?>(null);

        return WithDatabaseAsync<Player?>(db =>
        {
            var player = new Player(Guid.NewGuid(), normalized);
            bool inserted = false;
            db.RunInTransaction(() =>
            {
                inserted = db.Execute("INSERT OR IGNORE INTO Players (Id, Name, NameKey) VALUES (?, ?, ?)",
                    Key(player.Id), normalized, normalized.ToUpperInvariant()) == 1;
                if (inserted) SetActive(db, player.Id);
            });
            return inserted ? player : null;
        });
    }

    internal Task<bool> RenamePlayerAsync(Guid id, string name)
    {
        string? normalized = NormalizeName(name);
        return normalized is null ? Task.FromResult(false) : WithDatabaseAsync(db =>
            db.Execute("UPDATE OR IGNORE Players SET Name = ?, NameKey = ? WHERE Id = ?",
                normalized, normalized.ToUpperInvariant(), Key(id)) == 1);
    }

    internal Task<bool> SelectPlayerAsync(Guid id) => WithDatabaseAsync(db =>
    {
        bool selected = false;
        db.RunInTransaction(() =>
        {
            selected = db.ExecuteScalar<int>("SELECT COUNT(*) FROM Players WHERE Id = ?", Key(id)) != 0;
            if (selected) SetActive(db, id);
        });
        return selected;
    });

    internal Task<bool> DeletePlayerAsync(Guid id) => WithDatabaseAsync(db =>
    {
        bool deleted = false;
        db.RunInTransaction(() =>
        {
            string? replacement = db.ExecuteScalar<string>(
                "SELECT Id FROM Players WHERE Id <> ? ORDER BY NameKey, Id LIMIT 1", Key(id));
            if (replacement is null) return;

            if (db.ExecuteScalar<string>("SELECT PlayerId FROM ActivePlayer WHERE Slot = 1") == Key(id))
                SetActive(db, Guid.Parse(replacement));
            deleted = db.Execute("DELETE FROM Players WHERE Id = ?", Key(id)) == 1;
        });
        return deleted;
    });

    internal Task<IReadOnlyList<string>> RecordAsync(Guid playerId, PlayerQuizAttempt attempt) =>
        WithDatabaseAsync<IReadOnlyList<string>>(db =>
    {
        IReadOnlyList<string> unlocked = [];
        db.RunInTransaction(() =>
        {
            string id = Key(playerId);
            int inserted = db.Execute("""
                INSERT OR IGNORE INTO QuizAttempts
                (PlayerId, InstanceId, Topic, Subtype, Mode, Stars, IsWordProblem, IsFraction, IsMixedNumber,
                 IsCorrect, SubmittedAt)
                SELECT ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ? WHERE EXISTS (SELECT 1 FROM Players WHERE Id = ?)
                """, id, Key(attempt.Id), attempt.Topic, attempt.Subtype, attempt.Mode, attempt.Stars,
                attempt.IsWordProblem, attempt.IsFraction, attempt.IsMixedNumber, attempt.IsCorrect,
                (attempt.SubmittedAt ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds(), id);
            if (inserted == 0 || !attempt.IsCorrect) return;
            if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM PlayerBadges WHERE PlayerId = ?", id) == BadgeDefinitions.Length)
                return;

            unlocked = UnlockBadges(db, id, ReadProgress(db, id).Badges, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        });
        return unlocked;
    });

    internal Task<PlayerProgress> GetProgressAsync(Guid playerId) => WithDatabaseAsync(db =>
    {
        string id = Key(playerId);
        PlayerProgress? progress = null;
        db.RunInTransaction(() =>
        {
            var current = ReadProgress(db, id);
            // On upgrade, a player's qualifying streak may have ended before the new badge existed.
            int bestStreak = current.Badges.Any(badge => badge.UnlockedAt is null && IsStreakBadge(badge.Key) &&
                badge.Current < badge.Target && current.Correct >= badge.Target) ? ReadLongestStreak(db, id) : 0;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var unlocked = UnlockBadges(db, id, current.Badges, now, bestStreak);
            progress = unlocked.Count == 0 ? current : current with
            {
                Badges = current.Badges.Select(badge => unlocked.Contains(badge.Key)
                    ? badge with { Current = badge.Target, UnlockedAt = DateTimeOffset.FromUnixTimeSeconds(now) }
                    : badge).ToArray()
            };
        });
        return progress!;
    });

    internal Task<int> SaveUsageAsync(Guid playerId, Guid runId, long elapsedMilliseconds) => WithDatabaseAsync(db =>
        db.Execute("""
            INSERT INTO PlayerUsage (PlayerId, RunId, ElapsedMilliseconds)
            SELECT ?, ?, ? WHERE EXISTS (SELECT 1 FROM Players WHERE Id = ?)
            ON CONFLICT (PlayerId, RunId) DO UPDATE SET
                ElapsedMilliseconds = MAX(PlayerUsage.ElapsedMilliseconds, excluded.ElapsedMilliseconds)
            """, Key(playerId), Key(runId), elapsedMilliseconds, Key(playerId)));

    internal Task<long> GetPriorUsageAsync(Guid playerId, Guid currentRun) => WithDatabaseAsync(db =>
        db.ExecuteScalar<long>("""
            SELECT COALESCE(SUM(ElapsedMilliseconds), 0) FROM PlayerUsage WHERE PlayerId = ? AND RunId <> ?
            """, Key(playerId), Key(currentRun)));

    private static List<string> UnlockBadges(SQLiteConnection db, string id, IReadOnlyList<BadgeProgress> badges,
        long unlockedAt, int pastStreak = 0)
    {
        var unlocked = new List<string>();
        foreach (var badge in badges)
        {
            if (badge.UnlockedAt is null &&
                (badge.Current >= badge.Target || (IsStreakBadge(badge.Key) && pastStreak >= badge.Target)) &&
                db.Execute("INSERT OR IGNORE INTO PlayerBadges (PlayerId, BadgeKey, UnlockedAt) VALUES (?, ?, ?)",
                    id, badge.Key, unlockedAt) == 1)
                unlocked.Add(badge.Key);
        }
        return unlocked;
    }

    private static bool IsStreakBadge(string key) => key is "Streak" or "StreakTwenty";

    private static PlayerProgress ReadProgress(SQLiteConnection db, string id)
    {
        var totals = db.Query<AttemptTotals>("""
            SELECT COUNT(*) AS Total,
                COUNT(CASE WHEN IsCorrect = 1 THEN 1 END) AS Correct,
                COUNT(CASE WHEN IsCorrect = 1 AND IsFraction = 1 THEN 1 END) AS Fractions,
                COUNT(CASE WHEN IsCorrect = 1 AND IsMixedNumber = 1 THEN 1 END) AS MixedNumbers,
                COUNT(CASE WHEN IsCorrect = 1 AND IsWordProblem = 1 THEN 1 END) AS WordProblems,
                COUNT(CASE WHEN IsCorrect = 1 AND Stars >= 4 THEN 1 END) AS Challenge,
                COUNT(CASE WHEN IsCorrect = 1 AND Stars = 5 THEN 1 END) AS FiveStar,
                COUNT(CASE WHEN IsCorrect = 1 AND Mode = 'Essay' THEN 1 END) AS Essays
            FROM QuizAttempts WHERE PlayerId = ?
            """, id)[0];
        var earned = db.Query<BadgeRow>("SELECT BadgeKey, UnlockedAt FROM PlayerBadges WHERE PlayerId = ?", id)
            .ToDictionary(row => row.BadgeKey, row => DateTimeOffset.FromUnixTimeSeconds(row.UnlockedAt));
        totals.Streak = db.QueryScalars<int>(
            "SELECT IsCorrect FROM QuizAttempts WHERE PlayerId = ? ORDER BY Sequence DESC LIMIT ?", id, AdvancedStreak)
            .TakeWhile(value => value == 1).Count();
        if (!earned.ContainsKey("Explorer"))
            totals.Topics = db.ExecuteScalar<long>("""
                SELECT COUNT(*) FROM (
                    SELECT Topic FROM QuizAttempts WHERE PlayerId = ? AND IsCorrect = 1 AND Topic <> ''
                    GROUP BY Topic HAVING COUNT(*) >= 3)
                """, id);
        if (!earned.ContainsKey("StudyDays"))
            totals.StudyDays = CountStudyDays(db, id);

        var badges = BadgeDefinitions.Select(badge =>
        {
            bool unlocked = earned.TryGetValue(badge.Key, out var date);
            return new BadgeProgress(badge.Key, badge.Target,
                unlocked ? badge.Target : (int)Math.Min(badge.Count(totals), badge.Target), unlocked ? date : null,
                badge.IsAdvanced);
        }).ToArray();
        return new PlayerProgress(totals.Correct, totals.Total - totals.Correct, badges);
    }

    private static int ReadLongestStreak(SQLiteConnection db, string id)
    {
        int best = 0;
        int current = 0;
        foreach (int correct in db.QueryScalars<int>("SELECT IsCorrect FROM QuizAttempts WHERE PlayerId = ? ORDER BY Sequence", id))
        {
            current = correct == 1 ? current + 1 : 0;
            best = Math.Max(best, current);
            if (best >= AdvancedStreak) break;
        }
        return best;
    }

    private static int CountStudyDays(SQLiteConnection db, string id)
    {
        var answersByDay = new Dictionary<DateOnly, int>();
        int qualifiedDays = 0;
        foreach (long submittedAt in db.QueryScalars<long>(
            "SELECT SubmittedAt FROM QuizAttempts WHERE PlayerId = ? AND IsCorrect = 1", id))
        {
            var day = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(submittedAt).LocalDateTime);
            int count = answersByDay.GetValueOrDefault(day) + 1;
            answersByDay[day] = count;
            if (count == 3 && ++qualifiedDays == StudyDayTarget) break;
        }
        return qualifiedDays;
    }

    private async Task<T> WithDatabaseAsync<T>(Func<SQLiteConnection, T> operation)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
                using var db = new SQLiteConnection(databasePath);
                db.BusyTimeout = TimeSpan.FromSeconds(3);
                db.Execute("PRAGMA foreign_keys = ON");
                if (!_schemaReady)
                {
                    InitializeSchema(db);
                    _schemaReady = true;
                }
                return operation(db);
            }).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void InitializeSchema(SQLiteConnection db) => db.RunInTransaction(() =>
    {
        db.Execute("""
            CREATE TABLE IF NOT EXISTS Players (
                Id TEXT PRIMARY KEY NOT NULL, Name TEXT NOT NULL, NameKey TEXT NOT NULL UNIQUE)
            """);
        db.Execute("""
            CREATE TABLE IF NOT EXISTS ActivePlayer (
                Slot INTEGER PRIMARY KEY CHECK (Slot = 1),
                PlayerId TEXT NOT NULL REFERENCES Players(Id) ON DELETE CASCADE)
            """);
        db.Execute("""
            CREATE TABLE IF NOT EXISTS QuizAttempts (
                Sequence INTEGER PRIMARY KEY, PlayerId TEXT NOT NULL REFERENCES Players(Id) ON DELETE CASCADE,
                InstanceId TEXT NOT NULL, Topic TEXT NOT NULL, Subtype TEXT NOT NULL, Mode TEXT NOT NULL,
                Stars INTEGER NOT NULL, IsWordProblem INTEGER NOT NULL, IsFraction INTEGER NOT NULL,
                IsMixedNumber INTEGER NOT NULL, IsCorrect INTEGER NOT NULL, SubmittedAt INTEGER NOT NULL,
                UNIQUE (PlayerId, InstanceId))
            """);
        db.Execute("CREATE INDEX IF NOT EXISTS QuizAttempts_PlayerSequence ON QuizAttempts (PlayerId, Sequence DESC)");
        db.Execute("""
            CREATE TABLE IF NOT EXISTS PlayerBadges (
                PlayerId TEXT NOT NULL REFERENCES Players(Id) ON DELETE CASCADE,
                BadgeKey TEXT NOT NULL, UnlockedAt INTEGER NOT NULL, PRIMARY KEY (PlayerId, BadgeKey))
            """);
        db.Execute("""
            CREATE TABLE IF NOT EXISTS PlayerUsage (
                PlayerId TEXT NOT NULL REFERENCES Players(Id) ON DELETE CASCADE,
                RunId TEXT NOT NULL, ElapsedMilliseconds INTEGER NOT NULL CHECK (ElapsedMilliseconds >= 0),
                PRIMARY KEY (PlayerId, RunId))
            """);
    });

    private static void SetActive(SQLiteConnection db, Guid id) =>
        db.Execute("INSERT OR REPLACE INTO ActivePlayer (Slot, PlayerId) VALUES (1, ?)", Key(id));

    internal static string? NormalizeName(string? name)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Any(char.IsControl)) return null;
        string normalized;
        try { normalized = name.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { return null; }
        return new StringInfo(normalized).LengthInTextElements <= MaxNameLength ? normalized : null;
    }

    private static string Key(Guid id) => id.ToString("N");

    private sealed class PlayerRow
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
    }

    private sealed class BadgeRow
    {
        public string BadgeKey { get; set; } = "";
        public long UnlockedAt { get; set; }
    }

    private sealed class AttemptTotals
    {
        public long Total { get; set; }
        public long Correct { get; set; }
        public long Fractions { get; set; }
        public long MixedNumbers { get; set; }
        public long WordProblems { get; set; }
        public long Challenge { get; set; }
        public long FiveStar { get; set; }
        public long Essays { get; set; }
        public int Streak { get; set; }
        public long Topics { get; set; }
        public int StudyDays { get; set; }
    }
}
