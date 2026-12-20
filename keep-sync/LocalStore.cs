using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace KeepSync;

public class NoteRec
{
    public string Id = "";
    public string Title = "";
    public string Content = "";
    public string Type = "text";
    public string ItemsJson = "[]";
    public string ImagesJson = "[]";
    public string Color = "default";
    public int Pinned;
    public int Archived;
    public int Size;
    public int Trashed;
    public double? TrashedAt;
    public string LabelsJson = "[]";
    public double Position;
    public int Num;
    public double CreatedAt;
    public double UpdatedAt;       // 서버 updated_at (기준값)
    public int Locked;
    public double? RemindAt;
    public string RemindRepeat = "none";
    // 로컬 동기화 상태
    public int LocalState;         // 0=동기화됨, 1=신규(전송 대기), 2=수정됨, 3=휴지통 이동 대기, 4=영구 삭제 대기
    public double LocalUpdatedAt;  // 클라이언트 시각 (LWW 판단용)
    public string SessionId = "";

    public bool IsLocal => Id.StartsWith("local:", StringComparison.Ordinal);
    public bool Pending => LocalState != 0;

    public NoteRec Clone() => (NoteRec)MemberwiseClone();
}

public class LabelRec
{
    public string Id = "";
    public string Name = "";
}

/// <summary>로컬 SQLite 캐시. 서버와 동기화되는 동안의 작업 복사본을 보관한다.</summary>
public class LocalStore : IDisposable
{
    private readonly string _dbPath;
    private readonly object _lock = new();

    public LocalStore(string dbPath)
    {
        _dbPath = dbPath;
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        using var conn = Open();
        EnsureSchema(conn);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection($"Data Source={_dbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL;";
        cmd.ExecuteNonQuery();
        return conn;
    }

    private static void EnsureSchema(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS notes(
              id TEXT PRIMARY KEY,
              title TEXT NOT NULL DEFAULT '',
              content TEXT NOT NULL DEFAULT '',
              type TEXT NOT NULL DEFAULT 'text',
              items TEXT NOT NULL DEFAULT '[]',
              images TEXT NOT NULL DEFAULT '[]',
              color TEXT NOT NULL DEFAULT 'default',
              pinned INTEGER NOT NULL DEFAULT 0,
              archived INTEGER NOT NULL DEFAULT 0,
              size INTEGER NOT NULL DEFAULT 0,
              trashed INTEGER NOT NULL DEFAULT 0,
              trashed_at REAL,
              labels TEXT NOT NULL DEFAULT '[]',
              position REAL NOT NULL DEFAULT 0,
              num INTEGER NOT NULL DEFAULT 0,
              created_at REAL NOT NULL DEFAULT 0,
              updated_at REAL NOT NULL DEFAULT 0,
              locked INTEGER NOT NULL DEFAULT 0,
              remind_at REAL,
              remind_repeat TEXT NOT NULL DEFAULT 'none',
              local_state INTEGER NOT NULL DEFAULT 0,
              local_updated_at REAL NOT NULL DEFAULT 0,
              session_id TEXT NOT NULL DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS labels(id TEXT PRIMARY KEY, name TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS tombstones(id TEXT PRIMARY KEY, deleted_at REAL);
            CREATE TABLE IF NOT EXISTS meta(k TEXT PRIMARY KEY, v TEXT NOT NULL);
            """;
        cmd.ExecuteNonQuery();
        // 구버전 DB 마이그레이션: size 컬럼이 없으면 추가한다.
        cmd.CommandText = "PRAGMA table_info(notes)";
        bool hasSize = false;
        using (var rd = cmd.ExecuteReader())
            while (rd.Read())
                if (rd.GetString(1) == "size") { hasSize = true; break; }
        if (!hasSize)
        {
            cmd.CommandText = "ALTER TABLE notes ADD COLUMN size INTEGER NOT NULL DEFAULT 0";
            cmd.ExecuteNonQuery();
        }
    }

    private void Run(SqliteConnection conn, string sql, params (string Name, object? Value)[] ps)
    {
        lock (_lock)
        {
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            for (int i = 0; i < ps.Length; i++)
                cmd.Parameters.AddWithValue(ps[i].Name, ps[i].Value ?? DBNull.Value);
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
    }

    private T Query<T>(Func<SqliteConnection, T> fn)
    {
        lock (_lock)
        {
            using var conn = Open();
            return fn(conn);
        }
    }

    // ------------------------------------------------------------ meta
    public string? MetaGet(string key) => Query(conn =>
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT v FROM meta WHERE k=@k";
        cmd.Parameters.AddWithValue("@k", key);
        return cmd.ExecuteScalar() as string;
    });

    public void MetaSet(string key, string value) =>
        Query(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO meta(k,v) VALUES(@k,@v) ON CONFLICT(k) DO UPDATE SET v=excluded.v";
            cmd.Parameters.AddWithValue("@k", key);
            cmd.Parameters.AddWithValue("@v", value);
            cmd.ExecuteNonQuery();
            return 0;
        });

    /// <summary>서버/계정이 바뀌었을 때 로컬 캐시 전체를 비운다.</summary>
    public void WipeUserData()
    {
        lock (_lock)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM notes; DELETE FROM labels; DELETE FROM tombstones;";
            cmd.ExecuteNonQuery();
        }
    }

    // ------------------------------------------------------------ 메모 조회
    public List<NoteRec> AllNotes() => Query(conn =>
    {
        var list = new List<NoteRec>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM notes";
        using var rd = cmd.ExecuteReader();
        while (rd.Read()) list.Add(ReadNote(rd));
        return list;
    });

    public NoteRec? GetNote(string id) => Query(conn =>
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM notes WHERE id=@id";
        cmd.Parameters.AddWithValue("@id", id);
        using var rd = cmd.ExecuteReader();
        return rd.Read() ? ReadNote(rd) : null;
    });

    private static NoteRec ReadNote(SqliteDataReader rd) => new()
    {
        Id = rd.GetString(0),
        Title = rd["title"] as string ?? "",
        Content = rd["content"] as string ?? "",
        Type = rd["type"] as string ?? "text",
        ItemsJson = rd["items"] as string ?? "[]",
        ImagesJson = rd["images"] as string ?? "[]",
        Color = rd["color"] as string ?? "default",
        Pinned = Convert.ToInt32(rd["pinned"]),
        Archived = Convert.ToInt32(rd["archived"]),
        Size = Convert.ToInt32(rd["size"]),
        Trashed = Convert.ToInt32(rd["trashed"]),
        TrashedAt = rd["trashed_at"] is DBNull ? null : Convert.ToDouble(rd["trashed_at"]),
        LabelsJson = rd["labels"] as string ?? "[]",
        Position = Convert.ToDouble(rd["position"]),
        Num = Convert.ToInt32(rd["num"]),
        CreatedAt = Convert.ToDouble(rd["created_at"]),
        UpdatedAt = Convert.ToDouble(rd["updated_at"]),
        Locked = Convert.ToInt32(rd["locked"]),
        RemindAt = rd["remind_at"] is DBNull ? null : Convert.ToDouble(rd["remind_at"]),
        RemindRepeat = rd["remind_repeat"] as string ?? "none",
        LocalState = Convert.ToInt32(rd["local_state"]),
        LocalUpdatedAt = Convert.ToDouble(rd["local_updated_at"]),
        SessionId = rd["session_id"] as string ?? "",
    };

    public int CountPending() => Query(conn =>
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM notes WHERE local_state<>0";
        return Convert.ToInt32(cmd.ExecuteScalar());
    });

    // ------------------------------------------------------------ 메모 생성/수정 (로컬)
    /// <summary>새 메모를 로컬에만 만든다 (전송은 state=1 로 동기화 때).</summary>
    public NoteRec CreateLocal(string title, string content, string type, string itemsJson,
        string color, string labelsJson, string sessionId, int size = 0)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var rec = new NoteRec
        {
            Id = "local:" + Guid.NewGuid().ToString("N"),
            Title = title,
            Content = content,
            Type = type == "list" ? "list" : "text",
            ItemsJson = itemsJson,
            Color = color,
            Size = size,
            LabelsJson = labelsJson,
            Position = -now,
            CreatedAt = now,
            UpdatedAt = 0,
            LocalState = 1,
            LocalUpdatedAt = now,
            SessionId = sessionId,
        };
        Upsert(rec);
        return rec;
    }

    public void Upsert(NoteRec n)
    {
        Query(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO notes(id,title,content,type,items,images,color,pinned,archived,size,trashed,trashed_at,
                  labels,position,num,created_at,updated_at,locked,remind_at,remind_repeat,
                  local_state,local_updated_at,session_id)
                VALUES(@id,@title,@content,@type,@items,@images,@color,@pinned,@archived,@size,@trashed,@trashed_at,
                  @labels,@position,@num,@created_at,@updated_at,@locked,@remind_at,@remind_repeat,
                  @local_state,@local_updated_at,@session_id)
                ON CONFLICT(id) DO UPDATE SET
                  title=excluded.title, content=excluded.content, type=excluded.type, items=excluded.items,
                  images=excluded.images, color=excluded.color, pinned=excluded.pinned, archived=excluded.archived,
                  size=excluded.size, trashed=excluded.trashed, trashed_at=excluded.trashed_at, labels=excluded.labels,
                  position=excluded.position, num=excluded.num, created_at=excluded.created_at,
                  updated_at=excluded.updated_at, locked=excluded.locked, remind_at=excluded.remind_at,
                  remind_repeat=excluded.remind_repeat, local_state=excluded.local_state,
                  local_updated_at=excluded.local_updated_at, session_id=excluded.session_id
                """;
            cmd.Parameters.AddWithValue("@id", n.Id);
            cmd.Parameters.AddWithValue("@title", n.Title);
            cmd.Parameters.AddWithValue("@content", n.Content);
            cmd.Parameters.AddWithValue("@type", n.Type);
            cmd.Parameters.AddWithValue("@items", n.ItemsJson);
            cmd.Parameters.AddWithValue("@images", n.ImagesJson);
            cmd.Parameters.AddWithValue("@color", n.Color);
            cmd.Parameters.AddWithValue("@pinned", n.Pinned);
            cmd.Parameters.AddWithValue("@archived", n.Archived);
            cmd.Parameters.AddWithValue("@size", n.Size);
            cmd.Parameters.AddWithValue("@trashed", n.Trashed);
            cmd.Parameters.AddWithValue("@trashed_at", (object?)n.TrashedAt ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@labels", n.LabelsJson);
            cmd.Parameters.AddWithValue("@position", n.Position);
            cmd.Parameters.AddWithValue("@num", n.Num);
            cmd.Parameters.AddWithValue("@created_at", n.CreatedAt);
            cmd.Parameters.AddWithValue("@updated_at", n.UpdatedAt);
            cmd.Parameters.AddWithValue("@locked", n.Locked);
            cmd.Parameters.AddWithValue("@remind_at", (object?)n.RemindAt ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@remind_repeat", n.RemindRepeat);
            cmd.Parameters.AddWithValue("@local_state", n.LocalState);
            cmd.Parameters.AddWithValue("@local_updated_at", n.LocalUpdatedAt);
            cmd.Parameters.AddWithValue("@session_id", n.SessionId);
            cmd.ExecuteNonQuery();
            return 0;
        });
    }

    /// <summary>서버 응답으로 로컬 행을 교체한다 (상태는 동기화됨).</summary>
    public void ApplyServer(NoteRec s)
    {
        s.LocalState = 0;
        s.LocalUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Upsert(s);
    }

    /// <summary>로컬 편집 적용. state 가 0 이면 2(수정됨)로, 이미 대기 중이면 유지.</summary>
    public bool ModifyLocal(string id, string title, string content, string type, string itemsJson,
        string color, string labelsJson, int pinned, int archived, int size, string sessionId)
    {
        var n = GetNote(id);
        if (n == null || n.IsLocal == false && n.Pending == false && n.Locked == 1) return false;
        if (n == null) return false;
        if (n.LocalState == 4) return false; // 영구 삭제 대기 중에는 편집 불가
        if (n.Locked == 1) return false;      // 잠긴 메모는 로컬 편집 불가
        n.Title = title;
        n.Content = content;
        n.Type = type == "list" ? "list" : "text";
        n.ItemsJson = itemsJson;
        n.Color = color;
        n.Size = size;
        n.LabelsJson = labelsJson;
        n.Pinned = pinned;
        n.Archived = archived;
        if (sessionId.Length > 0) n.SessionId = sessionId;
        if (n.LocalState == 0) n.LocalState = 2;
        n.LocalUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Upsert(n);
        return true;
    }

    /// <summary>휴지통으로 이동 (state 3).</summary>
    public bool TrashLocal(string id)
    {
        var n = GetNote(id);
        if (n == null || n.LocalState == 4) return false;
        if (n.LocalState == 1) { DeleteRow(id); return true; } // 서버에 아직 없는 메모는 그냥 삭제
        n.Trashed = 1;
        n.TrashedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        n.LocalState = 3;
        n.LocalUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Upsert(n);
        return true;
    }

    /// <summary>휴지통에서 복구 (state 2, trashed 해제). 이미 동기화된 휴지통 메모도 복구할 수 있다.</summary>
    public bool RestoreLocal(string id)
    {
        var n = GetNote(id);
        if (n == null) return false;
        if (n.LocalState != 3 && !(n.Trashed != 0 && n.LocalState == 0)) return false;
        n.Trashed = 0;
        n.TrashedAt = null;
        n.LocalState = 2;
        n.LocalUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Upsert(n);
        return true;
    }

    /// <summary>영구 삭제 대기 (state 4). 이미 trashed=1 이 아니면 먼저 휴지통으로 보낸다.</summary>
    public bool PermaDeleteLocal(string id)
    {
        var n = GetNote(id);
        if (n == null) return false;
        if (n.LocalState == 1) { DeleteRow(id); return true; }
        n.LocalState = 4;
        n.LocalUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Upsert(n);
        return true;
    }

    public void DeleteRow(string id) =>
        Query(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM notes WHERE id=@id";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
            return 0;
        });

    public void AddTombstone(string id)
    {
        if (id.StartsWith("local:", StringComparison.Ordinal)) return;
        Query(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT OR IGNORE INTO tombstones(id,deleted_at) VALUES(@id,@deleted_at)";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@deleted_at", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.ExecuteNonQuery();
            return 0;
        });
    }

    public bool HasTombstone(string id) => Query(conn =>
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM tombstones WHERE id=@id";
        cmd.Parameters.AddWithValue("@id", id);
        return cmd.ExecuteScalar() != null;
    });

    // ------------------------------------------------------------ 라벨
    public List<LabelRec> AllLabels() => Query(conn =>
    {
        var list = new List<LabelRec>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name FROM labels ORDER BY name COLLATE NOCASE";
        using var rd = cmd.ExecuteReader();
        while (rd.Read()) list.Add(new LabelRec { Id = rd.GetString(0), Name = rd.GetString(1) });
        return list;
    });

    public void ReplaceLabels(IEnumerable<LabelRec> labels)
    {
        lock (_lock)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM labels";
                del.ExecuteNonQuery();
            }
            foreach (var l in labels)
            {
                using var ins = conn.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO labels(id,name) VALUES(@id,@name)";
                ins.Parameters.AddWithValue("@id", l.Id);
                ins.Parameters.AddWithValue("@name", l.Name);
                ins.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    // ------------------------------------------------------------ JS 직렬화
    public static JsonObject NoteToJson(NoteRec n)
    {
        return new JsonObject
        {
            ["id"] = n.Id,
            ["num"] = n.Num,
            ["title"] = n.Title,
            ["content"] = n.Content,
            ["type"] = n.Type,
            ["items"] = JsonNode.Parse(n.ItemsJson) ?? new JsonArray(),
            ["images"] = JsonNode.Parse(n.ImagesJson) ?? new JsonArray(),
            ["color"] = n.Color,
            ["pinned"] = n.Pinned != 0,
            ["archived"] = n.Archived != 0,
            ["size"] = n.Size != 0,
            ["trashed"] = n.Trashed != 0,
            ["trashedAt"] = n.TrashedAt,
            ["labels"] = JsonNode.Parse(n.LabelsJson) ?? new JsonArray(),
            ["position"] = n.Position,
            ["locked"] = n.Locked != 0,
            ["remindAt"] = n.RemindAt,
            ["remindRepeat"] = n.RemindRepeat,
            ["createdAt"] = n.CreatedAt,
            ["updatedAt"] = n.UpdatedAt,
            ["localState"] = n.LocalState,
        };
    }

    public static NoteRec NoteFromJson(JsonNode json)
    {
        var o = (JsonObject)json;
        string S(string k) => o[k]?.GetValue<string>() ?? "";
        double D(string k) => o[k] is JsonValue v && v.TryGetValue<double>(out var d) ? d : 0;
        double? DN(string k) => o[k] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
        int I(string k) => o[k] is JsonValue v && v.TryGetValue<long>(out var i) ? (int)i : 0;
        return new NoteRec
        {
            Id = S("id"),
            Title = S("title"),
            Content = S("content"),
            Type = S("type") == "list" ? "list" : "text",
            ItemsJson = o["items"]?.ToJsonString() ?? "[]",
            ImagesJson = o["images"]?.ToJsonString() ?? "[]",
            Color = S("color") is var c && c.Length > 0 ? c : "default",
            Pinned = o["pinned"]?.GetValue<bool>() == true ? 1 : 0,
            Archived = o["archived"]?.GetValue<bool>() == true ? 1 : 0,
            Size = o["size"]?.GetValue<bool>() == true ? 1 : 0,
            Trashed = o["trashed"]?.GetValue<bool>() == true ? 1 : 0,
            TrashedAt = DN("trashed_at") ?? DN("trashedAt"),
            LabelsJson = o["labels"]?.ToJsonString() ?? "[]",
            Position = D("position"),
            Num = I("num"),
            CreatedAt = D("created_at") is var ca && ca > 0 ? ca : D("createdAt"),
            UpdatedAt = D("updated_at") is var ua && ua > 0 ? ua : D("updatedAt"),
            Locked = o["locked"]?.GetValue<bool>() == true ? 1 : 0,
            RemindAt = DN("remind_at") ?? DN("remindAt"),
            RemindRepeat = S("remind_repeat") is var rr && rr.Length > 0 ? rr : "none",
        };
    }

    public void Dispose() { /* 쿼리마다 연결을 열고 닫으므로 별도 정리가 필요 없다. */ }
}