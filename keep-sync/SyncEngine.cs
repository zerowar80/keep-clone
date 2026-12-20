using System.Text.Json;
using System.Text.Json.Nodes;

namespace KeepSync;

public enum SyncPhase { Idle, Pushing, Pulling }

/// <summary>양방향 동기화 엔진. push(로컬 대기분 전송) → pull(서버 반영) 순서로 동작한다.
/// 충돌 전략: 로컬 대기(pending) 행은 로컬 우선, 그 외에는 서버.updated_at 이 최신이면 서버 우선.
/// 서버는 내용이 바뀔 때마다 revision 을 자동 스냅샷하므로 유실 안전망이 된다.</summary>
public class SyncEngine : IDisposable
{
    private readonly ApiService _api;
    private readonly LocalStore _store;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    /// <summary>상태 한 줄 요약 (UI 하단 표시용).</summary>
    public event Action<string>? StatusLine;
    /// <summary>동기화가 끝나 메모/라벨이 바뀌었을 때 (UI 갱신 트리거).</summary>
    public event Action? DataChanged;
    /// <summary>세션이 만료되어 재로그인이 필요할 때.</summary>
    public event Action? AuthExpired;

    public bool Running => _loopTask != null;
    public string LastError { get; private set; } = "";
    private volatile bool _authExpired;

    public SyncEngine(ApiService api, LocalStore store)
    {
        _api = api;
        _store = store;
    }

    public void Start(int intervalSeconds)
    {
        if (Running) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _loopTask = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try { await SyncOnceAsync(token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { DebugLog.Error("엔진 루프 예외", ex); RaiseStatus("동기화 오류: " + ex.Message); }
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(10, intervalSeconds)), token)
                        .ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }, token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _loopTask?.Wait(TimeSpan.FromSeconds(3)); } catch { /* 종료 중 예외는 무시 */ }
        _cts?.Dispose();
        _cts = null;
        _loopTask = null;
    }

    private void RaiseStatus(string s) => StatusLine?.Invoke(s);

    private void NotifyAuthExpired()
    {
        _authExpired = true;
        RaiseStatus("세션이 만료되었습니다. 다시 로그인하세요.");
        AuthExpired?.Invoke();
    }

    /// <summary>한 라운드 동기화. 수동 "지금 동기화" 버튼에서도 호출된다.</summary>
    public async Task SyncOnceAsync(CancellationToken token = default)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            _authExpired = false;
            // 1) 세션 확인. 서버는 미로그인 상태에서도 /api/auth 에 200 을 주므로 authed 필드까지 확인한다.
            var auth = await _api.ProbeAuthAsync().ConfigureAwait(false);
            DebugLog.Info($"SyncOnce 프롭: ok={auth.Ok} authed={ApiService.IsAuthed(auth)} status={auth.Status} expired={auth.AuthExpired} net={auth.NetworkError}");
            if (auth.AuthExpired || (auth.Ok && !ApiService.IsAuthed(auth)))
            {
                NotifyAuthExpired();
                return;
            }
            if (auth.NetworkError)
            {
                RaiseStatus("오프라인: 서버에 연결할 수 없습니다.");
                return;
            }

            bool changed = false;

            // 2) push: 로컬 대기분 전송
            RaiseStatus("동기화 중... (전송 대기 확인)");
            DebugLog.Info("SyncOnce: push 시작");
            changed |= await PushPhaseAsync(token).ConfigureAwait(false);
            DebugLog.Info("SyncOnce: push 끝");

            // 3) pull: 서버 데이터 반영
            RaiseStatus("동기화 중... (서버 변경 확인)");
            DebugLog.Info("SyncOnce: pull 시작");
            changed |= await PullPhaseAsync(token).ConfigureAwait(false);
            DebugLog.Info("SyncOnce: pull 끝");
            if (_authExpired) return; // pull 중 세션 만료 감지: 재로그인 흐름으로 넘어간다.

            LastError = "";
            int pending = _store.CountPending();
            RaiseStatus(pending > 0
                ? $"동기화 완료 - 전송 대기 {pending}건"
                : $"동기화 완료 - {DateTime.Now:HH:mm:ss}");
            if (changed) DataChanged?.Invoke();
        }
        finally { _gate.Release(); }
    }

    // ------------------------------------------------------------ push
    private async Task<bool> PushPhaseAsync(CancellationToken token)
    {
        bool changed = false;
        var pendings = _store.AllNotes().Where(n => n.Pending).OrderBy(n => n.LocalUpdatedAt).ToList();
        foreach (var n in pendings)
        {
            token.ThrowIfCancellationRequested();
            switch (n.LocalState)
            {
                case 1: changed |= await PushCreateAsync(n).ConfigureAwait(false); break;
                case 2: changed |= await PushUpdateAsync(n).ConfigureAwait(false); break;
                case 3: changed |= await PushTrashAsync(n).ConfigureAwait(false); break;
                case 4: changed |= await PushDeleteAsync(n).ConfigureAwait(false); break;
            }
        }
        return changed;
    }

    private async Task<bool> PushCreateAsync(NoteRec n)
    {
        var payload = BuildPayload(n);
        var r = await _api.CreateNoteAsync(payload).ConfigureAwait(false);
        if (r.NetworkError) { RaiseStatus("오프라인: 전송 대기 목록에 보관했습니다."); return false; }
        if (!r.Ok)
        {
            RaiseStatus($"전송 실패: {r.Error}");
            return false;
        }
        // 서버가 발급한 본문을 기준으로 교체한다.
        var server = LocalStore.NoteFromJson(r.Data!);
        _store.DeleteRow(n.Id);
        server.LocalState = 0;
        server.LocalUpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        _store.Upsert(server);
        return true;
    }

    private async Task<bool> PushUpdateAsync(NoteRec n)
    {
        var payload = BuildPayload(n);
        if (n.SessionId.Length > 0) payload["_session"] = n.SessionId;
        var r = await _api.UpdateNoteAsync(n.Id, payload).ConfigureAwait(false);
        if (r.NetworkError) return false;
        if (r.Status == 404)
        {
            // 서버에서 이미 사라진 메모: 로컬에서도 제거한다.
            _store.DeleteRow(n.Id);
            _store.AddTombstone(n.Id);
            return true;
        }
        if (!r.Ok)
        {
            // 423(잠긴 메모) 등: 내용 편집 거부 -> 서버 버전으로 되돌린다.
            RaiseStatus($"편집 전송 실패: {r.Error}");
            var fresh = await _api.ListNotesAsync(ViewFor(n)).ConfigureAwait(false);
            if (fresh.Ok && fresh.Data is JsonArray arr)
            {
                foreach (var item in arr.OfType<JsonObject>())
                {
                    var s = LocalStore.NoteFromJson(item);
                    if (s.Id == n.Id) { _store.ApplyServer(s); return true; }
                }
            }
            n.LocalState = 0; // 되돌릴 수 없으면 대기 해제 (서버 revision 으로 복원 가능)
            _store.Upsert(n);
            return false;
        }
        if (r.Data is JsonObject obj)
        {
            var server = LocalStore.NoteFromJson(obj);
            _store.ApplyServer(server);
        }
        else n.LocalState = 0;
        return true;
    }

    private static string ViewFor(NoteRec n) =>
        n.Trashed != 0 ? "trash" : n.Archived != 0 ? "archive" : "notes";

    private async Task<bool> PushTrashAsync(NoteRec n)
    {
        var payload = new JsonObject { ["trashed"] = true };
        if (n.SessionId.Length > 0) payload["_session"] = n.SessionId;
        var r = await _api.UpdateNoteAsync(n.Id, payload).ConfigureAwait(false);
        if (r.NetworkError) return false;
        if (r.Status == 404) { _store.DeleteRow(n.Id); _store.AddTombstone(n.Id); return true; }
        if (!r.Ok) { RaiseStatus($"휴지통 이동 실패: {r.Error}"); return false; }
        if (r.Data is JsonObject obj) _store.ApplyServer(LocalStore.NoteFromJson(obj));
        else { n.LocalState = 0; _store.Upsert(n); }
        return true;
    }

    private async Task<bool> PushDeleteAsync(NoteRec n)
    {
        // 영구 삭제: 휴지통에 없는 메모면 먼저 휴지통으로 보낸다 (서버 정책: trashed 만 삭제 가능).
        if (n.Trashed == 0)
        {
            var tr = await _api.UpdateNoteAsync(n.Id, new JsonObject { ["trashed"] = true }).ConfigureAwait(false);
            if (tr.NetworkError) return false;
            if (tr.Ok && tr.Data is JsonObject obj)
            {
                var s = LocalStore.NoteFromJson(obj);
                _store.ApplyServer(s);
                n = _store.GetNote(n.Id) ?? n;
            }
            else if (!tr.Ok && tr.Status != 404) { RaiseStatus($"영구 삭제 실패: {tr.Error}"); return false; }
        }
        var r = await _api.DeleteNoteAsync(n.Id).ConfigureAwait(false);
        if (r.NetworkError) return false;
        if (!r.Ok && r.Status != 404) { RaiseStatus($"영구 삭제 실패: {r.Error}"); return false; }
        _store.DeleteRow(n.Id);
        _store.AddTombstone(n.Id);
        return true;
    }

    private static JsonObject BuildPayload(NoteRec n) => new()
    {
        ["title"] = n.Title,
        ["content"] = n.Content,
        ["type"] = n.Type,
        ["items"] = JsonNode.Parse(n.ItemsJson) ?? new JsonArray(),
        ["color"] = n.Color,
        ["pinned"] = n.Pinned != 0,
        ["archived"] = n.Archived != 0,
        ["size"] = n.Size != 0,
        ["trashed"] = n.Trashed != 0,
        ["labels"] = JsonNode.Parse(n.LabelsJson) ?? new JsonArray(),
    };

    // ------------------------------------------------------------ pull
    private async Task<bool> PullPhaseAsync(CancellationToken token)
    {
        bool changed = false;
        var seen = new HashSet<string>();

        foreach (var view in new[] { "notes", "archive", "trash" })
        {
            token.ThrowIfCancellationRequested();
            var r = await _api.ListNotesAsync(view).ConfigureAwait(false);
            if (r.AuthExpired)
            {
                // 401: 세션 만료. 루프를 죽이지 않고 재로그인 이벤트만 알린다.
                NotifyAuthExpired();
                return changed;
            }
            if (!r.Ok)
            {
                if (r.NetworkError) RaiseStatus("오프라인: 서버 변경을 가져오지 못했습니다.");
                else RaiseStatus($"서버 조회 실패: {r.Error}");
                return changed;
            }
            if (r.Data is not JsonArray arr) continue;

            foreach (var item in arr.OfType<JsonObject>())
            {
                var s = LocalStore.NoteFromJson(item);
                if (string.IsNullOrEmpty(s.Id)) continue;
                seen.Add(s.Id);
                var local = _store.GetNote(s.Id);
                if (local == null)
                {
                    _store.ApplyServer(s);
                    changed = true;
                    continue;
                }
                if (local.Pending) continue; // 로컬 우선
                // 잠긴 메모가 숨겨진 상태면 로컬 내용을 지우지 않는다.
                if (s.Locked == 1 && s.Content.Length == 0 && local.Content.Length > 0)
                {
                    s.Content = local.Content;
                    s.ItemsJson = local.ItemsJson;
                    s.ImagesJson = local.ImagesJson;
                }
                if (s.UpdatedAt >= local.UpdatedAt)
                {
                    _store.ApplyServer(s);
                    changed = true;
                }
            }
        }

        // 세 뷰에도 없는 동기화 완료 메모는 서버에서 삭제된 것으로 간주한다.
        foreach (var local in _store.AllNotes())
        {
            if (local.Pending || local.IsLocal) continue;
            if (!seen.Contains(local.Id))
            {
                _store.DeleteRow(local.Id);
                _store.AddTombstone(local.Id);
                changed = true;
            }
        }

        // 라벨 동기화
        var lr = await _api.ListLabelsAsync().ConfigureAwait(false);
        if (lr.Ok && lr.Data is JsonArray larr)
        {
            var labels = larr.OfType<JsonObject>()
                .Select(o => new LabelRec
                {
                    Id = o["id"]?.GetValue<string>() ?? "",
                    Name = o["name"]?.GetValue<string>() ?? "",
                })
                .Where(l => l.Id.Length > 0)
                .ToList();
            var before = string.Join("|", _store.AllLabels().Select(l => l.Id + l.Name));
            _store.ReplaceLabels(labels);
            var after = string.Join("|", labels.Select(l => l.Id + l.Name));
            if (before != after) changed = true;
        }

        return changed;
    }

    public void Dispose()
    {
        Stop();
        _gate.Dispose();
    }
}
