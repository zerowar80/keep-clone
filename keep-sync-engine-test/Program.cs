using System.Text.Json.Nodes;
using KeepSync;

// 엔진 종단간 테스트: 로컬 테스트 서버에 대한 실제 동기화 검증
var baseUrl = args.Length > 0 ? args[0] : "http://127.0.0.1:8091";
var user = args.Length > 1 ? args[1] : "admin";
var pass = args.Length > 2 ? args[2] : "test1234";
var dataDir = Path.Combine(Path.GetTempPath(), "keepsync-engine-test-" + Guid.NewGuid().ToString("N")[..8]);

int failures = 0;
void Check(bool cond, string name)
{
    Console.WriteLine((cond ? "PASS  " : "FAIL  ") + name);
    if (!cond) failures++;
}

using var api = new ApiService();
using var store = new LocalStore(Path.Combine(dataDir, "test.db"));
using var engine = new SyncEngine(api, store);
engine.StatusLine += s => Console.WriteLine("  [status] " + s);

async Task<string> ServerIdOf(string title)
{
    var r = await api.ListNotesAsync("notes");
    foreach (var item in ((JsonArray)r.Data!).OfType<JsonObject>())
        if (item["title"]?.GetValue<string>() == title)
            return item["id"]!.GetValue<string>();
    return "";
}

// 1) 로그인
api.Configure(baseUrl);
var login = await api.LoginAsync(user, pass);
Check(login.Ok, "login");

// 2) 로컬 생성 -> push
store.CreateLocal("첫 메모", "<div>hello</div>", "text", "[]", "yellow", "[]", "sess1");
await engine.SyncOnceAsync();
var notes = await api.ListNotesAsync("notes");
Check(notes.Ok && notes.Data is JsonArray arr && arr.Count == 1, "create pushed to server");
Check(store.CountPending() == 0, "no pending after push");
var serverId = await ServerIdOf("첫 메모");
Check(serverId.Length > 0 && store.GetNote(serverId) != null, "local row remapped to server id");

// 3) 로컬 수정 -> push
store.ModifyLocal(serverId, "수정된 제목", "<div>edited</div>", "text", "[]", "green", "[]", 1, 0, 1, "sess1");
await engine.SyncOnceAsync();
var got = ((JsonArray)(await api.ListNotesAsync("notes")).Data!)[0]!.AsObject();
Check(got["title"]!.GetValue<string>() == "수정된 제목", "update pushed (title)");
Check(got["pinned"]!.GetValue<bool>(), "update pushed (pinned)");
Check(got["size"]!.GetValue<bool>(), "update pushed (size)");

// 4) 서버 측 변경 -> pull
await api.UpdateNoteAsync(serverId, new JsonObject { ["title"] = "서버에서 바꿈" });
await engine.SyncOnceAsync();
var localRow = store.GetNote(serverId);
Check(localRow != null && localRow.Title == "서버에서 바꿈", "server change pulled");

// 5) 오프라인 큐: 연결 불가 서버로 전환 후 편집, 복귀 후 전송
var savedCookies = api.ExportCookies();
api.Configure("http://127.0.0.1:9");
store.ModifyLocal(serverId, "오프라인 편집", "<div>off</div>", "text", "[]", "default", "[]", 1, 0, 0, "sess2");
await engine.SyncOnceAsync();
Check(store.CountPending() == 1, "offline edit stays pending");
api.Configure(baseUrl, savedCookies);
await engine.SyncOnceAsync();
var afterOnline = ((JsonArray)(await api.ListNotesAsync("notes")).Data!)[0]!.AsObject();
Check(afterOnline["title"]!.GetValue<string>() == "오프라인 편집", "offline edit pushed after reconnect");
Check(store.CountPending() == 0, "pending cleared after reconnect");

// 6) 휴지통 이동 -> push
store.TrashLocal(serverId);
await engine.SyncOnceAsync();
Check(((JsonArray)(await api.ListNotesAsync("trash")).Data!).Count == 1, "trash pushed");
Check(((JsonArray)(await api.ListNotesAsync("notes")).Data!).Count == 0, "note gone from notes view");

// 7) 복구 -> push
store.RestoreLocal(serverId);
await engine.SyncOnceAsync();
Check(((JsonArray)(await api.ListNotesAsync("notes")).Data!).Count == 1, "restore pushed");

// 8) 영구 삭제 -> push
store.PermaDeleteLocal(serverId);
await engine.SyncOnceAsync();
Check(store.GetNote(serverId) == null, "perma delete: local row gone");
Check(((JsonArray)(await api.ListNotesAsync("trash")).Data!).Count == 0, "perma delete: server trash empty");

// 9) 라벨 동기화
await api.CreateLabelAsync("프로젝트");
await engine.SyncOnceAsync();
Check(store.AllLabels().Any(l => l.Name == "프로젝트"), "labels pulled");

// 10) 서버에서 메모 삭제(휴지통 경유) -> pull 시 로컬에서도 제거
store.CreateLocal("지울 메모", "<div>x</div>", "text", "[]", "default", "[]", "s");
await engine.SyncOnceAsync();
var tmpId = await ServerIdOf("지울 메모");
await api.UpdateNoteAsync(tmpId, new JsonObject { ["trashed"] = true }); // 서버 정책: trashed 만 삭제 가능
await api.DeleteNoteAsync(tmpId);
await engine.SyncOnceAsync();
Check(tmpId.Length > 0 && store.GetNote(tmpId) == null, "server delete pulled");

// 11) 미인증 세션 회귀 방지: 서버는 미로그인이어도 /api/auth 에 200 을 준다.
//     상태 코드만 보면 '로그인됨'으로 오인해 동기화가 조용히 중단된다.
using var api2 = new ApiService();
api2.Configure(baseUrl);
var probe2 = await api2.ProbeAuthAsync();
Check(probe2.Ok && !ApiService.IsAuthed(probe2), "unauthenticated probe: 200 이지만 authed=false 로 판정");
Check(ApiService.IsAuthed(await api.ProbeAuthAsync()), "authenticated probe: authed=true 판정");
using var engine2 = new SyncEngine(api2, new LocalStore(Path.Combine(dataDir, "test2.db")));
bool authExpiredFired = false;
engine2.AuthExpired += () => authExpiredFired = true;
bool syncThrew = false;
try { await engine2.SyncOnceAsync(); } catch { syncThrew = true; }
Check(!syncThrew, "unauthenticated sync: 예외 없이 종료");
Check(authExpiredFired, "unauthenticated sync: AuthExpired 이벤트 발생");

Console.WriteLine(failures == 0 ? "ALL PASS" : $"FAILURES: {failures}");
return failures == 0 ? 0 : 1;
