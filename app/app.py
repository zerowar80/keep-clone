"""Keep Clone v2 - 구글 킵 스타일 자체 호스팅 메모/문서 앱 (Flask + SQLite)

다중 사용자 · 문서 잠금 · 버전 기록(10개) · 알림(웹훅 포함) · HTML 정화 · memo:// 링크 해석
"""
import base64
import calendar
import html as htmllib
import json
import os
import re
import secrets
import sqlite3
import threading
import time
import urllib.request
import uuid
from datetime import datetime
from functools import wraps
from urllib.parse import urlparse

import bleach
from bleach.css_sanitizer import CSSSanitizer
from flask import Flask, abort, g, jsonify, request, send_from_directory, session
from werkzeug.security import check_password_hash, generate_password_hash

BASE_DIR = os.path.dirname(os.path.abspath(__file__))
DATA_DIR = os.environ.get("KEEP_DATA_DIR", os.path.join(BASE_DIR, "data"))
UPLOAD_DIR = os.path.join(DATA_DIR, "uploads")
DB_PATH = os.path.join(DATA_DIR, "keep.db")

TRASH_DAYS = int(os.environ.get("KEEP_TRASH_DAYS", "7"))
MAX_REVISIONS = int(os.environ.get("KEEP_MAX_REVISIONS", "10"))
REV_MIN_INTERVAL = int(os.environ.get("KEEP_REV_INTERVAL", "120"))  # 편집 세션 ID가 없을 때 최소 간격(초)
UNLOCK_SECONDS = int(os.environ.get("KEEP_UNLOCK_MINUTES", "15")) * 60
ALLOW_SIGNUP = os.environ.get("KEEP_ALLOW_SIGNUP", "0") == "1"
ALLOW_USER_WEBHOOK = os.environ.get("KEEP_ALLOW_USER_WEBHOOK", "0") == "1"
DEFAULT_WEBHOOK = os.environ.get("KEEP_WEBHOOK_URL", "")
ALLOWED_EXT = {"png", "jpg", "jpeg", "gif", "webp"}
MIN_PW = 4

os.makedirs(UPLOAD_DIR, exist_ok=True)


def _load_secret():
    path = os.path.join(DATA_DIR, "secret.key")
    if os.path.exists(path):
        with open(path) as f:
            return f.read().strip()
    key = secrets.token_hex(32)
    with open(path, "w") as f:
        f.write(key)
    os.chmod(path, 0o600)
    return key


app = Flask(__name__, static_folder=os.path.join(BASE_DIR, "static"), static_url_path="/static")
app.secret_key = _load_secret()
app.config["MAX_CONTENT_LENGTH"] = 20 * 1024 * 1024
app.config["SESSION_COOKIE_SAMESITE"] = "Lax"
app.config["SESSION_COOKIE_SECURE"] = os.environ.get("KEEP_COOKIE_SECURE", "0") == "1"
app.config["PERMANENT_SESSION_LIFETIME"] = 60 * 60 * 24 * 30
app.json.ensure_ascii = False


# ============================================================ HTML 정화
ALLOWED_TAGS = {
    "p", "br", "hr", "div", "span", "strong", "b", "em", "i", "u", "s", "strike", "del", "ins", "sub", "sup",
    "mark", "code", "pre", "kbd", "blockquote", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li", "a",
    "img", "figure", "figcaption", "table", "thead", "tbody", "tfoot", "tr", "th", "td", "colgroup", "col",
    "caption", "label", "input", "details", "summary",
}


def _attr_filter(tag, name, value):
    if name in ("class", "style", "dir", "lang", "title"):
        return True
    if tag == "a":
        return name in ("href", "target", "rel")
    if tag == "img":
        return name in ("src", "alt", "width", "height")
    if tag in ("td", "th"):
        return name in ("colspan", "rowspan")
    if tag == "ol":
        return name in ("start", "type", "reversed")
    if tag == "col":
        return name in ("span",)
    if tag == "input":
        return name in ("checked", "disabled") or (name == "type" and value == "checkbox")
    return False


CSS = CSSSanitizer(allowed_css_properties=[
    "color", "background-color", "font-size", "font-family", "font-weight", "font-style", "text-align",
    "text-decoration", "line-height", "width", "height", "min-width", "max-width", "border", "border-color",
    "border-style", "border-width", "border-collapse", "border-top", "border-bottom", "border-left",
    "border-right", "padding", "padding-left", "padding-right", "padding-top", "padding-bottom", "margin",
    "margin-left", "margin-right", "margin-top", "margin-bottom", "vertical-align", "aspect-ratio",
    "list-style-type", "white-space", "word-break", "float", "clear",
])
PROTOCOLS = ["http", "https", "mailto", "tel", "memo"]
HTML_RE = re.compile(r"</?[a-zA-Z][^>]*>")


def clean_html(raw):
    return bleach.clean(raw or "", tags=ALLOWED_TAGS, attributes=_attr_filter, protocols=PROTOCOLS,
                        css_sanitizer=CSS, strip=True, strip_comments=True)


def text_to_html(text, force_plain=False):
    if not text:
        return ""
    if not force_plain and HTML_RE.search(text):
        return clean_html(text)
    return "".join(f"<p>{htmllib.escape(line) if line.strip() else '&nbsp;'}</p>" for line in text.split("\n"))


def html_to_plain(content):
    s = re.sub(r"(?i)</(p|div|li|h[1-6]|tr|blockquote|pre|figure)>|<br\s*/?>", "\n", content or "")
    s = re.sub(r"<[^>]+>", "", s)
    return htmllib.unescape(s).replace("\xa0", " ").strip()


def clean_items(items):
    out = []
    for it in items if isinstance(items, list) else []:
        if isinstance(it, dict):
            out.append({"text": str(it.get("text", ""))[:2000], "checked": bool(it.get("checked"))})
    return out[:500]


# ============================================================ DB
SCHEMA = """
CREATE TABLE IF NOT EXISTS users (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    username TEXT NOT NULL UNIQUE COLLATE NOCASE,
    pass_hash TEXT NOT NULL,
    is_admin INTEGER NOT NULL DEFAULT 0,
    notify_url TEXT NOT NULL DEFAULT '',
    created_at REAL NOT NULL
);
CREATE TABLE IF NOT EXISTS notes (
    id TEXT PRIMARY KEY,
    user_id INTEGER,
    num INTEGER,
    title TEXT NOT NULL DEFAULT '',
    content TEXT NOT NULL DEFAULT '',
    plain TEXT NOT NULL DEFAULT '',
    type TEXT NOT NULL DEFAULT 'text',
    items TEXT NOT NULL DEFAULT '[]',
    color TEXT NOT NULL DEFAULT 'default',
    pinned INTEGER NOT NULL DEFAULT 0,
    archived INTEGER NOT NULL DEFAULT 0,
    trashed INTEGER NOT NULL DEFAULT 0,
    trashed_at REAL,
    labels TEXT NOT NULL DEFAULT '[]',
    images TEXT NOT NULL DEFAULT '[]',
    position REAL NOT NULL DEFAULT 0,
    lock_hash TEXT,
    remind_at REAL,
    remind_repeat TEXT NOT NULL DEFAULT 'none',
    remind_notified INTEGER NOT NULL DEFAULT 0,
    remind_ack INTEGER NOT NULL DEFAULT 0,
    last_session TEXT,
    created_at REAL NOT NULL,
    updated_at REAL NOT NULL
);
CREATE TABLE IF NOT EXISTS labels (
    id TEXT PRIMARY KEY,
    user_id INTEGER,
    name TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS revisions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    note_id TEXT NOT NULL,
    title TEXT NOT NULL,
    content TEXT NOT NULL,
    items TEXT NOT NULL,
    type TEXT NOT NULL,
    saved_at REAL NOT NULL
);
CREATE TABLE IF NOT EXISTS uploads (
    name TEXT PRIMARY KEY,
    user_id INTEGER NOT NULL,
    created_at REAL NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_rev_note ON revisions(note_id, id);
"""

NEW_NOTE_COLUMNS = {
    "user_id": "INTEGER", "num": "INTEGER", "plain": "TEXT NOT NULL DEFAULT ''",
    "position": "REAL NOT NULL DEFAULT 0", "lock_hash": "TEXT", "remind_at": "REAL",
    "remind_repeat": "TEXT NOT NULL DEFAULT 'none'", "remind_notified": "INTEGER NOT NULL DEFAULT 0",
    "remind_ack": "INTEGER NOT NULL DEFAULT 0", "last_session": "TEXT",
}


def _cols(conn, table):
    return {r[1] for r in conn.execute(f"PRAGMA table_info({table})")}


def init_db():
    conn = sqlite3.connect(DB_PATH)
    # v1 -> v2 마이그레이션: 전역 UNIQUE 라벨 테이블을 사용자별로 교체
    if _cols(conn, "labels") and "user_id" not in _cols(conn, "labels"):
        conn.execute("ALTER TABLE labels RENAME TO labels_old")
        legacy_labels = True
    else:
        legacy_labels = False
    conn.executescript(SCHEMA)
    if legacy_labels:
        conn.execute("INSERT INTO labels(id,user_id,name) SELECT id,NULL,name FROM labels_old")
        conn.execute("DROP TABLE labels_old")
    existing = _cols(conn, "notes")
    legacy_notes = "position" not in existing
    for col, decl in NEW_NOTE_COLUMNS.items():
        if col not in existing:
            conn.execute(f"ALTER TABLE notes ADD COLUMN {col} {decl}")
    if legacy_notes:
        conn.execute("UPDATE notes SET position = -updated_at")
    conn.execute("CREATE UNIQUE INDEX IF NOT EXISTS idx_labels_user_name ON labels(user_id, name COLLATE NOCASE)")
    conn.execute("CREATE INDEX IF NOT EXISTS idx_notes_user ON notes(user_id, position)")
    # 평문 메모를 HTML 로 변환하고 검색용 plain 컬럼을 채움
    for r in conn.execute("SELECT id, content FROM notes WHERE plain='' AND content!=''").fetchall():
        content = text_to_html(r[1], force_plain=legacy_notes)  # v1 내용은 항상 평문
        conn.execute("UPDATE notes SET content=?, plain=? WHERE id=?", (content, html_to_plain(content), r[0]))
    conn.commit()
    # 환경변수로 관리자 계정 자동 생성 (Docker 용)
    adm_user = os.environ.get("KEEP_ADMIN_USER", "").strip()
    adm_pw = os.environ.get("KEEP_ADMIN_PASSWORD", "")
    if adm_user and adm_pw and not conn.execute("SELECT 1 FROM users LIMIT 1").fetchone():
        cur = conn.execute("INSERT INTO users(username,pass_hash,is_admin,created_at) VALUES (?,?,1,?)",
                           (adm_user, generate_password_hash(adm_pw), time.time()))
        _adopt_orphans(conn, cur.lastrowid)
        conn.commit()
    conn.close()


def _adopt_orphans(conn, uid):
    """v1 에서 넘어온(주인 없는) 메모와 라벨을 첫 관리자에게 귀속"""
    conn.execute("UPDATE labels SET user_id=? WHERE user_id IS NULL", (uid,))
    rows = conn.execute("SELECT id FROM notes WHERE user_id IS NULL ORDER BY created_at").fetchall()
    n = (conn.execute("SELECT COALESCE(MAX(num),0) FROM notes WHERE user_id=?", (uid,)).fetchone()[0]) or 0
    for r in rows:
        n += 1
        conn.execute("UPDATE notes SET user_id=?, num=? WHERE id=?", (uid, n, r[0]))
    if rows:
        conn.commit()


init_db()


def db():
    if "db" not in g:
        g.db = sqlite3.connect(DB_PATH)
        g.db.row_factory = sqlite3.Row
    return g.db


@app.teardown_appcontext
def close_db(_exc):
    conn = g.pop("db", None)
    if conn is not None:
        conn.close()


# ============================================================ 보안 헤더 / CSRF
@app.before_request
def origin_check():
    if request.method in ("POST", "PUT", "DELETE", "PATCH"):
        origin = request.headers.get("Origin")
        if origin:
            host = urlparse(origin).netloc
            allowed = {request.host, request.headers.get("X-Forwarded-Host", "")}
            extra = os.environ.get("KEEP_TRUSTED_ORIGINS", "")
            allowed |= {x.strip() for x in extra.split(",") if x.strip()}
            if host not in allowed:
                return jsonify({"error": "허용되지 않은 출처입니다"}), 403


@app.after_request
def security_headers(resp):
    ancestors = "" if (request.path == "/" and request.args.get("pip") == "1") else " frame-ancestors 'self';"
    resp.headers.setdefault(
        "Content-Security-Policy",
        "default-src 'self'; img-src 'self' data: blob: https:; style-src 'self' 'unsafe-inline'; "
        f"script-src 'self'; connect-src 'self';{ancestors} base-uri 'self'; form-action 'self'",
    )
    resp.headers.setdefault("X-Content-Type-Options", "nosniff")
    resp.headers.setdefault("Referrer-Policy", "same-origin")
    return resp


# ============================================================ 인증
FAILS = {}
FAIL_LOCK = threading.Lock()


def _too_many(key, limit=6, window=300):
    with FAIL_LOCK:
        cnt, first = FAILS.get(key, (0, time.time()))
        if time.time() - first > window:
            cnt, first = 0, time.time()
        return cnt >= limit


def _fail(key):
    with FAIL_LOCK:
        cnt, first = FAILS.get(key, (0, time.time()))
        if time.time() - first > 300:
            cnt, first = 0, time.time()
        FAILS[key] = (cnt + 1, first)
    time.sleep(0.6)


def _ok(key):
    with FAIL_LOCK:
        FAILS.pop(key, None)


def current_user():
    if "user" not in g:
        uid = session.get("uid")
        g.user = db().execute("SELECT * FROM users WHERE id=?", (uid,)).fetchone() if uid else None
    return g.user


def login_required(fn):
    @wraps(fn)
    def wrapper(*a, **kw):
        if not current_user():
            return jsonify({"error": "unauthorized"}), 401
        return fn(*a, **kw)
    return wrapper


def admin_required(fn):
    @wraps(fn)
    @login_required
    def wrapper(*a, **kw):
        if not current_user()["is_admin"]:
            return jsonify({"error": "관리자만 사용할 수 있습니다"}), 403
        return fn(*a, **kw)
    return wrapper


def user_json(u):
    return {"id": u["id"], "username": u["username"], "is_admin": bool(u["is_admin"]),
            "notify_url": u["notify_url"]}


def valid_username(name):
    return bool(re.fullmatch(r"[\w.\-@가-힣]{2,32}", name or ""))


@app.get("/api/auth")
def auth_status():
    u = current_user()
    has_users = db().execute("SELECT 1 FROM users LIMIT 1").fetchone() is not None
    return jsonify({
        "setup_needed": not has_users, "signup": ALLOW_SIGNUP, "authed": bool(u),
        "user": user_json(u) if u else None, "user_webhook": ALLOW_USER_WEBHOOK,
        "default_webhook": bool(DEFAULT_WEBHOOK),
    })


@app.post("/api/setup")
def setup():
    if db().execute("SELECT 1 FROM users LIMIT 1").fetchone():
        return jsonify({"error": "이미 설정되었습니다"}), 400
    d = request.get_json(silent=True) or {}
    name, pw = str(d.get("username", "")).strip(), str(d.get("password", ""))
    if not valid_username(name):
        return jsonify({"error": "아이디는 2~32자(한글/영문/숫자/._-@)로 입력하세요"}), 400
    if len(pw) < MIN_PW:
        return jsonify({"error": f"비밀번호는 {MIN_PW}자 이상이어야 합니다"}), 400
    cur = db().execute("INSERT INTO users(username,pass_hash,is_admin,created_at) VALUES (?,?,1,?)",
                       (name, generate_password_hash(pw), time.time()))
    db().commit()
    _adopt_orphans(db(), cur.lastrowid)
    session.clear()
    session.permanent = True
    session["uid"] = cur.lastrowid
    return jsonify({"ok": True})


@app.post("/api/signup")
def signup():
    if not ALLOW_SIGNUP:
        return jsonify({"error": "회원가입이 비활성화되어 있습니다"}), 403
    d = request.get_json(silent=True) or {}
    name, pw = str(d.get("username", "")).strip(), str(d.get("password", ""))
    if not valid_username(name):
        return jsonify({"error": "아이디는 2~32자(한글/영문/숫자/._-@)로 입력하세요"}), 400
    if len(pw) < MIN_PW:
        return jsonify({"error": f"비밀번호는 {MIN_PW}자 이상이어야 합니다"}), 400
    try:
        cur = db().execute("INSERT INTO users(username,pass_hash,is_admin,created_at) VALUES (?,?,0,?)",
                           (name, generate_password_hash(pw), time.time()))
        db().commit()
    except sqlite3.IntegrityError:
        return jsonify({"error": "이미 사용 중인 아이디입니다"}), 409
    session.clear()
    session.permanent = True
    session["uid"] = cur.lastrowid
    return jsonify({"ok": True})


@app.post("/api/login")
def login():
    d = request.get_json(silent=True) or {}
    name, pw = str(d.get("username", "")).strip(), str(d.get("password", ""))
    key = ("login", request.remote_addr, name.lower())
    if _too_many(key):
        return jsonify({"error": "시도 횟수가 너무 많습니다. 잠시 후 다시 시도하세요"}), 429
    u = db().execute("SELECT * FROM users WHERE username=?", (name,)).fetchone()
    if u and check_password_hash(u["pass_hash"], pw):
        _ok(key)
        session.clear()
        session.permanent = True
        session["uid"] = u["id"]
        return jsonify({"ok": True})
    _fail(key)
    return jsonify({"error": "아이디 또는 비밀번호가 올바르지 않습니다"}), 403


@app.post("/api/logout")
def logout():
    session.clear()
    return jsonify({"ok": True})


@app.put("/api/me")
@login_required
def update_me():
    u = current_user()
    d = request.get_json(silent=True) or {}
    if d.get("password"):
        if not check_password_hash(u["pass_hash"], str(d.get("current_password", ""))):
            return jsonify({"error": "현재 비밀번호가 올바르지 않습니다"}), 403
        if len(d["password"]) < MIN_PW:
            return jsonify({"error": f"비밀번호는 {MIN_PW}자 이상이어야 합니다"}), 400
        db().execute("UPDATE users SET pass_hash=? WHERE id=?", (generate_password_hash(d["password"]), u["id"]))
    if "notify_url" in d:
        if not (u["is_admin"] or ALLOW_USER_WEBHOOK):
            return jsonify({"error": "알림 주소는 관리자만 설정할 수 있습니다"}), 403
        url = str(d["notify_url"]).strip()
        if url and urlparse(url).scheme not in ("http", "https"):
            return jsonify({"error": "http:// 또는 https:// 주소만 사용할 수 있습니다"}), 400
        db().execute("UPDATE users SET notify_url=? WHERE id=?", (url, u["id"]))
    db().commit()
    g.pop("user", None)
    return jsonify(user_json(current_user()))


# ------------------------------------------------------------ 사용자 관리 (관리자)
@app.get("/api/users")
@admin_required
def list_users():
    rows = db().execute(
        "SELECT u.*, (SELECT COUNT(*) FROM notes n WHERE n.user_id=u.id) AS note_count FROM users u ORDER BY u.id"
    ).fetchall()
    return jsonify([{**user_json(r), "note_count": r["note_count"]} for r in rows])


@app.post("/api/users")
@admin_required
def create_user():
    d = request.get_json(silent=True) or {}
    name, pw = str(d.get("username", "")).strip(), str(d.get("password", ""))
    if not valid_username(name):
        return jsonify({"error": "아이디는 2~32자(한글/영문/숫자/._-@)로 입력하세요"}), 400
    if len(pw) < MIN_PW:
        return jsonify({"error": f"비밀번호는 {MIN_PW}자 이상이어야 합니다"}), 400
    try:
        db().execute("INSERT INTO users(username,pass_hash,is_admin,created_at) VALUES (?,?,?,?)",
                     (name, generate_password_hash(pw), 1 if d.get("is_admin") else 0, time.time()))
        db().commit()
    except sqlite3.IntegrityError:
        return jsonify({"error": "이미 사용 중인 아이디입니다"}), 409
    return jsonify({"ok": True}), 201


def _admin_count():
    return db().execute("SELECT COUNT(*) FROM users WHERE is_admin=1").fetchone()[0]


@app.put("/api/users/<int:uid>")
@admin_required
def edit_user(uid):
    u = db().execute("SELECT * FROM users WHERE id=?", (uid,)).fetchone()
    if not u:
        abort(404)
    d = request.get_json(silent=True) or {}
    if d.get("password"):
        if len(d["password"]) < MIN_PW:
            return jsonify({"error": f"비밀번호는 {MIN_PW}자 이상이어야 합니다"}), 400
        db().execute("UPDATE users SET pass_hash=? WHERE id=?", (generate_password_hash(d["password"]), uid))
    if "is_admin" in d:
        if not d["is_admin"] and u["is_admin"] and _admin_count() <= 1:
            return jsonify({"error": "마지막 관리자는 해제할 수 없습니다"}), 400
        db().execute("UPDATE users SET is_admin=? WHERE id=?", (1 if d["is_admin"] else 0, uid))
    if "notify_url" in d:
        url = str(d["notify_url"]).strip()
        if url and urlparse(url).scheme not in ("http", "https"):
            return jsonify({"error": "http:// 또는 https:// 주소만 사용할 수 있습니다"}), 400
        db().execute("UPDATE users SET notify_url=? WHERE id=?", (url, uid))
    db().commit()
    return jsonify({"ok": True})


@app.delete("/api/users/<int:uid>")
@admin_required
def delete_user(uid):
    if uid == current_user()["id"]:
        return jsonify({"error": "자기 자신은 삭제할 수 없습니다"}), 400
    if not db().execute("SELECT 1 FROM users WHERE id=?", (uid,)).fetchone():
        abort(404)
    for r in db().execute("SELECT * FROM notes WHERE user_id=?", (uid,)).fetchall():
        _purge_note(r)
    db().execute("DELETE FROM labels WHERE user_id=?", (uid,))
    for r in db().execute("SELECT name FROM uploads WHERE user_id=?", (uid,)).fetchall():
        _remove_file(r["name"])
    db().execute("DELETE FROM uploads WHERE user_id=?", (uid,))
    db().execute("DELETE FROM users WHERE id=?", (uid,))
    db().commit()
    return jsonify({"ok": True})


# ============================================================ 잠금 상태 (서버 메모리)
UNLOCKED = {}
UNLOCK_LOCK = threading.Lock()


def is_unlocked(uid, nid):
    with UNLOCK_LOCK:
        exp = UNLOCKED.get((uid, nid))
        if exp and exp > time.time():
            UNLOCKED[(uid, nid)] = time.time() + UNLOCK_SECONDS
            return True
        UNLOCKED.pop((uid, nid), None)
        return False


def set_unlocked(uid, nid, on=True):
    with UNLOCK_LOCK:
        if on:
            UNLOCKED[(uid, nid)] = time.time() + UNLOCK_SECONDS
        else:
            UNLOCKED.pop((uid, nid), None)


# ============================================================ 메모 직렬화
VALID_COLORS = {
    "default", "red", "orange", "yellow", "green", "teal",
    "blue", "darkblue", "purple", "pink", "brown", "gray",
}
REPEATS = {"none", "daily", "weekly", "monthly", "yearly"}


def is_hidden(row, uid):
    return bool(row["lock_hash"]) and not is_unlocked(uid, row["id"])


def note_json(row, uid):
    locked = bool(row["lock_hash"])
    hidden = locked and not is_unlocked(uid, row["id"])
    return {
        "id": row["id"], "num": row["num"], "title": row["title"], "type": row["type"],
        "content": "" if hidden else row["content"],
        "items": [] if hidden else json.loads(row["items"]),
        "images": [] if hidden else json.loads(row["images"]),
        "color": row["color"], "pinned": bool(row["pinned"]), "archived": bool(row["archived"]),
        "trashed": bool(row["trashed"]), "labels": json.loads(row["labels"]), "position": row["position"],
        "locked": locked, "unlocked": locked and not hidden,
        "remind_at": row["remind_at"], "remind_repeat": row["remind_repeat"],
        "remind_ack": bool(row["remind_ack"]),
        "created_at": row["created_at"], "updated_at": row["updated_at"],
    }


def own_note(nid):
    row = db().execute("SELECT * FROM notes WHERE id=? AND user_id=?", (nid, current_user()["id"])).fetchone()
    if not row:
        abort(404)
    return row


def next_num(uid):
    return (db().execute("SELECT COALESCE(MAX(num),0) FROM notes WHERE user_id=?", (uid,)).fetchone()[0]) + 1


def user_label_ids(uid):
    return {r["id"] for r in db().execute("SELECT id FROM labels WHERE user_id=?", (uid,)).fetchall()}


def user_upload_names(uid):
    return {r["name"] for r in db().execute("SELECT name FROM uploads WHERE user_id=?", (uid,)).fetchall()}


def _remove_file(name):
    path = os.path.join(UPLOAD_DIR, os.path.basename(name))
    if os.path.isfile(path):
        os.remove(path)


UPLOAD_REF = re.compile(r"/uploads/([0-9a-f]{32}\.[a-z]+)")


def _purge_note(row):
    names = set(json.loads(row["images"])) | set(UPLOAD_REF.findall(row["content"]))
    for r in db().execute("SELECT content FROM revisions WHERE note_id=?", (row["id"],)).fetchall():
        names |= set(UPLOAD_REF.findall(r["content"]))
    for n in names:
        _remove_file(n)
        db().execute("DELETE FROM uploads WHERE name=?", (n,))
    db().execute("DELETE FROM revisions WHERE note_id=?", (row["id"],))
    db().execute("DELETE FROM notes WHERE id=?", (row["id"],))


def purge_trash():
    cutoff = time.time() - TRASH_DAYS * 86400
    rows = db().execute("SELECT * FROM notes WHERE trashed=1 AND trashed_at < ?", (cutoff,)).fetchall()
    for r in rows:
        _purge_note(r)
    if rows:
        db().commit()


def like_escape(s):
    return s.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_")


# ============================================================ 메모 API
@app.get("/api/notes")
@login_required
def list_notes():
    purge_trash()
    uid = current_user()["id"]
    view = request.args.get("view", "notes")
    q = request.args.get("q", "").strip()
    sql = "SELECT * FROM notes WHERE user_id=? AND "
    args = [uid]
    order = "pinned DESC, position ASC"
    if view == "trash":
        sql += "trashed=1"
    elif view == "archive":
        sql += "trashed=0 AND archived=1"
    elif view == "reminders":
        sql += "trashed=0 AND remind_at IS NOT NULL"
        order = "remind_at ASC"
    else:
        sql += "trashed=0"
        if not q and not view.startswith("label:"):
            sql += " AND archived=0"
    if q:
        like = f"%{like_escape(q)}%"
        sql += (" AND (title LIKE ? ESCAPE '\\' OR (lock_hash IS NULL AND (plain LIKE ? ESCAPE '\\' "
                "OR items LIKE ? ESCAPE '\\')))")
        args += [like, like, like]
    sql += f" ORDER BY {order}"
    notes = [note_json(r, uid) for r in db().execute(sql, args).fetchall()]
    if view.startswith("label:"):
        lid = view.split(":", 1)[1]
        notes = [n for n in notes if lid in n["labels"]]
    return jsonify(notes)


@app.get("/api/notes/<nid>")
@login_required
def get_note(nid):
    return jsonify(note_json(own_note(nid), current_user()["id"]))


def _parse_remind(d, new):
    """값이 실제로 바뀐 경우에만 알림 상태를 초기화한다 (자동 저장이 확인한 알림을 되살리지 않도록)."""
    if "remind_at" in d:
        v = d["remind_at"]
        val = float(v) if v not in (None, "") else None
        if val != new["remind_at"]:
            new["remind_at"] = val
            new["remind_notified"] = 0
            new["remind_ack"] = 0
            if val is None:
                new["remind_repeat"] = "none"
    if "remind_repeat" in d and d["remind_repeat"] in REPEATS and new["remind_at"] is not None:
        if d["remind_repeat"] != new["remind_repeat"]:
            new["remind_repeat"] = d["remind_repeat"]
            new["remind_notified"] = 0
            new["remind_ack"] = 0


@app.post("/api/notes")
@login_required
def create_note():
    uid = current_user()["id"]
    d = request.get_json(silent=True) or {}
    now = time.time()
    nid = uuid.uuid4().hex
    color = d.get("color", "default")
    content = clean_html(str(d.get("content", "")))
    labels_ok = user_label_ids(uid)
    uploads_ok = user_upload_names(uid)
    new = {"remind_at": None, "remind_repeat": "none", "remind_notified": 0, "remind_ack": 0}
    _parse_remind(d, new)
    db().execute(
        "INSERT INTO notes (id,user_id,num,title,content,plain,type,items,color,pinned,archived,labels,images,"
        "position,remind_at,remind_repeat,remind_notified,remind_ack,created_at,updated_at)"
        " VALUES (?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
        (nid, uid, next_num(uid), str(d.get("title", ""))[:500], content, html_to_plain(content),
         "list" if d.get("type") == "list" else "text",
         json.dumps(clean_items(d.get("items", [])), ensure_ascii=False),
         color if color in VALID_COLORS else "default",
         1 if d.get("pinned") else 0, 1 if d.get("archived") else 0,
         json.dumps([x for x in d.get("labels", []) if x in labels_ok]),
         json.dumps([x for x in d.get("images", []) if x in uploads_ok]),
         -now, new["remind_at"], new["remind_repeat"], new["remind_notified"], new["remind_ack"], now, now),
    )
    db().commit()
    return jsonify(note_json(db().execute("SELECT * FROM notes WHERE id=?", (nid,)).fetchone(), uid)), 201


META_KEYS = {"pinned", "archived", "color", "labels", "remind_at", "remind_repeat", "_session"}


def _snapshot(row):
    db().execute(
        "INSERT INTO revisions(note_id,title,content,items,type,saved_at) VALUES (?,?,?,?,?,?)",
        (row["id"], row["title"], row["content"], row["items"], row["type"], row["updated_at"]),
    )
    db().execute(
        "DELETE FROM revisions WHERE note_id=? AND id NOT IN "
        "(SELECT id FROM revisions WHERE note_id=? ORDER BY id DESC LIMIT ?)",
        (row["id"], row["id"], MAX_REVISIONS),
    )


@app.put("/api/notes/<nid>")
@login_required
def update_note(nid):
    uid = current_user()["id"]
    row = own_note(nid)
    d = request.get_json(silent=True) or {}
    hidden = is_hidden(row, uid)
    if hidden and (set(d) - META_KEYS - {"trashed"} or d.get("trashed")):
        return jsonify({"error": "locked"}), 423
    new = dict(row)
    if "title" in d:
        new["title"] = str(d["title"])[:500]
    if "content" in d:
        new["content"] = clean_html(str(d["content"]))
        new["plain"] = html_to_plain(new["content"])
    if "type" in d:
        new["type"] = "list" if d["type"] == "list" else "text"
    if "items" in d and isinstance(d["items"], list):
        new["items"] = json.dumps(clean_items(d["items"]), ensure_ascii=False)
    if "color" in d and d["color"] in VALID_COLORS:
        new["color"] = d["color"]
    for key in ("pinned", "archived"):
        if key in d:
            new[key] = 1 if d[key] else 0
    if d.get("pinned") and "archived" not in d:
        new["archived"] = 0
    if d.get("archived") and "pinned" not in d:
        new["pinned"] = 0
    if "labels" in d and isinstance(d["labels"], list):
        ok = user_label_ids(uid)
        new["labels"] = json.dumps([x for x in d["labels"] if x in ok])
    if "images" in d and isinstance(d["images"], list):
        ok = user_upload_names(uid)
        new["images"] = json.dumps([x for x in d["images"] if x in ok])
    if "trashed" in d:
        new["trashed"] = 1 if d["trashed"] else 0
        new["trashed_at"] = time.time() if d["trashed"] else None
    _parse_remind(d, new)

    content_changed = any(new[k] != row[k] for k in ("title", "content", "items", "type"))
    if content_changed:
        sess = str(d.get("_session") or request.args.get("s") or "")
        prev_empty = not (row["title"] or row["content"] or json.loads(row["items"]))
        if not prev_empty:
            if sess:
                take = sess != (row["last_session"] or "")
            else:  # 편집 세션 ID 가 없으면 마지막 저장 후 일정 시간이 지났을 때만 새 버전을 만든다
                take = (time.time() - row["updated_at"]) > REV_MIN_INTERVAL
            if take:
                _snapshot(row)
        if sess:
            new["last_session"] = sess
        new["updated_at"] = time.time()

    cols = ["title", "content", "plain", "type", "items", "color", "pinned", "archived", "trashed", "trashed_at",
            "labels", "images", "remind_at", "remind_repeat", "remind_notified", "remind_ack", "last_session",
            "updated_at"]
    db().execute(f"UPDATE notes SET {','.join(c + '=?' for c in cols)} WHERE id=?", [new[c] for c in cols] + [nid])
    db().commit()
    return jsonify(note_json(db().execute("SELECT * FROM notes WHERE id=?", (nid,)).fetchone(), uid))


@app.delete("/api/notes/<nid>")
@login_required
def delete_note(nid):
    """휴지통에 있는 메모만 영구 삭제한다."""
    row = own_note(nid)
    if not row["trashed"]:
        return jsonify({"error": "휴지통으로 먼저 이동하세요"}), 400
    if is_hidden(row, current_user()["id"]):
        return jsonify({"error": "locked"}), 423
    _purge_note(row)
    db().commit()
    return jsonify({"ok": True})


@app.delete("/api/trash")
@login_required
def empty_trash():
    uid = current_user()["id"]
    skipped = 0
    for r in db().execute("SELECT * FROM notes WHERE user_id=? AND trashed=1", (uid,)).fetchall():
        if is_hidden(r, uid):
            skipped += 1
            continue
        _purge_note(r)
    db().commit()
    return jsonify({"ok": True, "skipped_locked": skipped})


@app.post("/api/notes/reorder")
@login_required
def reorder():
    uid = current_user()["id"]
    ids = (request.get_json(silent=True) or {}).get("ids", [])
    if not isinstance(ids, list) or not ids:
        return jsonify({"error": "ids 가 필요합니다"}), 400
    rows = db().execute(
        f"SELECT id, position FROM notes WHERE user_id=? AND id IN ({','.join('?' * len(ids))})", [uid] + ids
    ).fetchall()
    pos = {r["id"]: r["position"] for r in rows}
    ordered = [i for i in ids if i in pos]
    slots = sorted(pos.values())
    # 위치 값이 겹치면 간격을 벌려서 순서를 보장
    for i in range(1, len(slots)):
        if slots[i] <= slots[i - 1]:
            slots[i] = slots[i - 1] + 1e-6
    for nid, p in zip(ordered, slots):
        db().execute("UPDATE notes SET position=? WHERE id=?", (p, nid))
    db().commit()
    return jsonify({"ok": True})


# ------------------------------------------------------------ memo:// 링크 해석
@app.get("/api/resolve")
@login_required
def resolve():
    uid = current_user()["id"]
    ref = request.args.get("ref", "").strip()
    row = None
    if ref.isdigit():
        row = db().execute("SELECT * FROM notes WHERE user_id=? AND num=? AND trashed=0", (uid, int(ref))).fetchone()
    if not row and ref:
        row = db().execute("SELECT * FROM notes WHERE user_id=? AND trashed=0 AND title=? COLLATE NOCASE "
                           "ORDER BY updated_at DESC", (uid, ref)).fetchone()
        if not row:
            row = db().execute("SELECT * FROM notes WHERE user_id=? AND trashed=0 AND title LIKE ? ESCAPE '\\' "
                               "ORDER BY updated_at DESC", (uid, f"%{like_escape(ref)}%")).fetchone()
    if not row:
        return jsonify({"error": f"'{ref}' 문서를 찾을 수 없습니다"}), 404
    return jsonify({"id": row["id"], "num": row["num"], "title": row["title"], "locked": bool(row["lock_hash"])})


# ------------------------------------------------------------ 잠금
def _check_lock_pw(row, pw):
    key = ("lock", current_user()["id"], row["id"])
    if _too_many(key, limit=5, window=60):
        return "too_many"
    if row["lock_hash"] and check_password_hash(row["lock_hash"], pw or ""):
        _ok(key)
        return "ok"
    _fail(key)
    return "bad"


@app.post("/api/notes/<nid>/lock")
@login_required
def set_lock(nid):
    uid = current_user()["id"]
    row = own_note(nid)
    d = request.get_json(silent=True) or {}
    pw = str(d.get("password", ""))
    if len(pw) < MIN_PW:
        return jsonify({"error": f"잠금 비밀번호는 {MIN_PW}자 이상이어야 합니다"}), 400
    if row["lock_hash"]:
        res = _check_lock_pw(row, str(d.get("current", "")))
        if res != "ok":
            return jsonify({"error": "현재 잠금 비밀번호가 올바르지 않습니다"}), 429 if res == "too_many" else 403
    db().execute("UPDATE notes SET lock_hash=? WHERE id=?", (generate_password_hash(pw), nid))
    db().commit()
    set_unlocked(uid, nid, True)
    return jsonify(note_json(db().execute("SELECT * FROM notes WHERE id=?", (nid,)).fetchone(), uid))


@app.post("/api/notes/<nid>/unlock")
@login_required
def unlock(nid):
    uid = current_user()["id"]
    row = own_note(nid)
    if not row["lock_hash"]:
        return jsonify(note_json(row, uid))
    res = _check_lock_pw(row, str((request.get_json(silent=True) or {}).get("password", "")))
    if res != "ok":
        return jsonify({"error": "비밀번호가 올바르지 않습니다"}), 429 if res == "too_many" else 403
    set_unlocked(uid, nid, True)
    return jsonify(note_json(row, uid))


@app.post("/api/notes/<nid>/relock")
@login_required
def relock(nid):
    uid = current_user()["id"]
    row = own_note(nid)
    set_unlocked(uid, nid, False)
    return jsonify(note_json(row, uid))


@app.delete("/api/notes/<nid>/lock")
@login_required
def remove_lock(nid):
    uid = current_user()["id"]
    row = own_note(nid)
    if not row["lock_hash"]:
        return jsonify(note_json(row, uid))
    res = _check_lock_pw(row, str((request.get_json(silent=True) or {}).get("password", "")))
    if res != "ok":
        return jsonify({"error": "비밀번호가 올바르지 않습니다"}), 429 if res == "too_many" else 403
    db().execute("UPDATE notes SET lock_hash=NULL WHERE id=?", (nid,))
    db().commit()
    set_unlocked(uid, nid, False)
    return jsonify(note_json(db().execute("SELECT * FROM notes WHERE id=?", (nid,)).fetchone(), uid))


# ------------------------------------------------------------ 버전 기록
@app.get("/api/notes/<nid>/revisions")
@login_required
def list_revisions(nid):
    row = own_note(nid)
    if is_hidden(row, current_user()["id"]):
        return jsonify({"error": "locked"}), 423
    revs = db().execute("SELECT * FROM revisions WHERE note_id=? ORDER BY id DESC", (nid,)).fetchall()
    out = []
    for r in revs:
        plain = html_to_plain(r["content"])
        if r["type"] == "list":
            plain = "\n".join(("☑ " if i["checked"] else "☐ ") + i["text"] for i in json.loads(r["items"]))
        out.append({"id": r["id"], "title": r["title"], "type": r["type"], "saved_at": r["saved_at"],
                    "preview": plain[:300]})
    return jsonify(out)


@app.post("/api/notes/<nid>/revisions/<int:rid>/restore")
@login_required
def restore_revision(nid, rid):
    uid = current_user()["id"]
    row = own_note(nid)
    if is_hidden(row, uid):
        return jsonify({"error": "locked"}), 423
    rev = db().execute("SELECT * FROM revisions WHERE id=? AND note_id=?", (rid, nid)).fetchone()
    if not rev:
        abort(404)
    _snapshot(row)  # 되돌리기 직전 상태도 보관 → 복원을 다시 취소할 수 있음
    content = clean_html(rev["content"])
    db().execute(
        "UPDATE notes SET title=?, content=?, plain=?, items=?, type=?, updated_at=?, last_session=NULL WHERE id=?",
        (rev["title"], content, html_to_plain(content), rev["items"], rev["type"], time.time(), nid),
    )
    db().commit()
    return jsonify(note_json(db().execute("SELECT * FROM notes WHERE id=?", (nid,)).fetchone(), uid))


# ------------------------------------------------------------ 알림
def add_months(dt, n):
    y, m = divmod(dt.month - 1 + n, 12)
    year, month = dt.year + y, m + 1
    return dt.replace(year=year, month=month, day=min(dt.day, calendar.monthrange(year, month)[1]))


def next_remind(ts, repeat):
    now = time.time()
    for _ in range(5000):
        if ts > now:
            break
        if repeat == "daily":
            ts += 86400
        elif repeat == "weekly":
            ts += 7 * 86400
        elif repeat == "monthly":
            ts = add_months(datetime.fromtimestamp(ts), 1).timestamp()
        elif repeat == "yearly":
            ts = add_months(datetime.fromtimestamp(ts), 12).timestamp()
        else:
            break
    return ts


@app.get("/api/reminders/due")
@login_required
def reminders_due():
    uid = current_user()["id"]
    rows = db().execute(
        "SELECT * FROM notes WHERE user_id=? AND trashed=0 AND remind_at IS NOT NULL AND remind_at<=? "
        "AND remind_ack=0 ORDER BY remind_at", (uid, time.time())).fetchall()
    out = []
    for r in rows:
        j = note_json(r, uid)
        j["preview"] = "" if r["lock_hash"] else (r["plain"] or "\n".join(i["text"] for i in json.loads(r["items"])))[:200]
        j["content"], j["items"], j["images"] = "", [], []
        out.append(j)
    return jsonify(out)


@app.post("/api/notes/<nid>/reminder/ack")
@login_required
def reminder_ack(nid):
    row = own_note(nid)
    if row["remind_at"] is not None and row["remind_repeat"] != "none":
        db().execute("UPDATE notes SET remind_at=?, remind_notified=0, remind_ack=0 WHERE id=?",
                     (next_remind(row["remind_at"], row["remind_repeat"]), nid))
    else:
        db().execute("UPDATE notes SET remind_ack=1 WHERE id=?", (nid,))
    db().commit()
    return jsonify({"ok": True})


@app.post("/api/notes/<nid>/reminder/snooze")
@login_required
def reminder_snooze(nid):
    own_note(nid)
    minutes = int((request.get_json(silent=True) or {}).get("minutes", 10))
    db().execute("UPDATE notes SET remind_at=?, remind_notified=0, remind_ack=0 WHERE id=?",
                 (time.time() + max(1, min(minutes, 1440)) * 60, nid))
    db().commit()
    return jsonify({"ok": True})


def send_webhook(url, title, body):
    host = urlparse(url).netloc.lower()
    if "discord.com" in host or "discordapp.com" in host:
        data, ctype, headers = json.dumps({"content": f"**{title}**\n{body}"}).encode(), "application/json", {}
    elif "hooks.slack.com" in host:
        data, ctype, headers = json.dumps({"text": f"*{title}*\n{body}"}).encode(), "application/json", {}
    else:  # ntfy 호환 (본문 + Title 헤더, RFC 2047)
        enc = "=?UTF-8?B?" + base64.b64encode(title.encode()).decode() + "?="
        data, ctype, headers = body.encode(), "text/plain; charset=utf-8", {"Title": enc, "Tags": "bell"}
    req = urllib.request.Request(url, data=data, headers={"Content-Type": ctype, **headers}, method="POST")
    urllib.request.urlopen(req, timeout=10).read()


@app.post("/api/webhook/test")
@login_required
def webhook_test():
    u = current_user()
    url = u["notify_url"] or DEFAULT_WEBHOOK
    if not url:
        return jsonify({"error": "설정된 알림 주소가 없습니다"}), 400
    try:
        send_webhook(url, "🔔 Keep 알림 테스트", f"{u['username']} 님, 알림이 정상적으로 도착했어요.")
    except Exception as e:  # noqa: BLE001
        return jsonify({"error": f"전송 실패: {e}"}), 502
    return jsonify({"ok": True})


def scheduler_loop():
    while True:
        try:
            conn = sqlite3.connect(DB_PATH)
            conn.row_factory = sqlite3.Row
            rows = conn.execute(
                "SELECT n.id, n.title, n.plain, n.lock_hash, u.notify_url FROM notes n JOIN users u ON u.id=n.user_id "
                "WHERE n.remind_at IS NOT NULL AND n.remind_at<=? AND n.remind_notified=0 AND n.remind_ack=0 "
                "AND n.trashed=0", (time.time(),)).fetchall()
            for r in rows:
                conn.execute("UPDATE notes SET remind_notified=1 WHERE id=?", (r["id"],))
                conn.commit()
                url = r["notify_url"] or DEFAULT_WEBHOOK
                if url:
                    try:
                        body = "잠긴 메모입니다" if r["lock_hash"] else (r["plain"][:300] or "(내용 없음)")
                        send_webhook(url, "🔔 " + (r["title"] or "메모 알림"), body)
                    except Exception as e:  # noqa: BLE001
                        print("webhook failed:", e, flush=True)
            conn.close()
        except Exception as e:  # noqa: BLE001
            print("scheduler error:", e, flush=True)
        time.sleep(20)


if os.environ.get("KEEP_NO_SCHEDULER") != "1":
    threading.Thread(target=scheduler_loop, daemon=True).start()


# ============================================================ 라벨
@app.get("/api/labels")
@login_required
def list_labels():
    rows = db().execute("SELECT * FROM labels WHERE user_id=? ORDER BY name COLLATE NOCASE",
                        (current_user()["id"],)).fetchall()
    return jsonify([{"id": r["id"], "name": r["name"]} for r in rows])


@app.post("/api/labels")
@login_required
def create_label():
    uid = current_user()["id"]
    name = str((request.get_json(silent=True) or {}).get("name", "")).strip()[:50]
    if not name:
        return jsonify({"error": "이름을 입력하세요"}), 400
    ex = db().execute("SELECT * FROM labels WHERE user_id=? AND name=? COLLATE NOCASE", (uid, name)).fetchone()
    if ex:
        return jsonify({"id": ex["id"], "name": ex["name"]})
    lid = uuid.uuid4().hex[:12]
    db().execute("INSERT INTO labels (id,user_id,name) VALUES (?,?,?)", (lid, uid, name))
    db().commit()
    return jsonify({"id": lid, "name": name}), 201


@app.put("/api/labels/<lid>")
@login_required
def rename_label(lid):
    uid = current_user()["id"]
    name = str((request.get_json(silent=True) or {}).get("name", "")).strip()[:50]
    if not name:
        return jsonify({"error": "이름을 입력하세요"}), 400
    try:
        db().execute("UPDATE labels SET name=? WHERE id=? AND user_id=?", (name, lid, uid))
        db().commit()
    except sqlite3.IntegrityError:
        return jsonify({"error": "이미 있는 라벨입니다"}), 409
    return jsonify({"id": lid, "name": name})


@app.delete("/api/labels/<lid>")
@login_required
def delete_label(lid):
    uid = current_user()["id"]
    db().execute("DELETE FROM labels WHERE id=? AND user_id=?", (lid, uid))
    for r in db().execute("SELECT id, labels FROM notes WHERE user_id=?", (uid,)).fetchall():
        ids = json.loads(r["labels"])
        if lid in ids:
            ids.remove(lid)
            db().execute("UPDATE notes SET labels=? WHERE id=?", (json.dumps(ids), r["id"]))
    db().commit()
    return jsonify({"ok": True})


# ============================================================ 이미지
@app.post("/api/upload")
@login_required
def upload():
    f = request.files.get("file") or request.files.get("upload")
    if not f or not f.filename:
        return jsonify({"error": {"message": "파일이 없습니다"}, "message": "파일이 없습니다"}), 400
    ext = f.filename.rsplit(".", 1)[-1].lower() if "." in f.filename else ""
    if ext not in ALLOWED_EXT:
        return jsonify({"error": {"message": "이미지 파일만 업로드할 수 있습니다"},
                        "message": "이미지 파일만 업로드할 수 있습니다"}), 400
    name = f"{uuid.uuid4().hex}.{ext}"
    f.save(os.path.join(UPLOAD_DIR, name))
    db().execute("INSERT INTO uploads(name,user_id,created_at) VALUES (?,?,?)",
                 (name, current_user()["id"], time.time()))
    db().commit()
    return jsonify({"name": name, "url": "/uploads/" + name})


@app.get("/uploads/<path:name>")
@login_required
def uploaded(name):
    name = os.path.basename(name)
    owner = db().execute("SELECT user_id FROM uploads WHERE name=?", (name,)).fetchone()
    if not owner or owner["user_id"] != current_user()["id"]:
        abort(404)
    resp = send_from_directory(UPLOAD_DIR, name)
    resp.headers["Cache-Control"] = "private, max-age=86400"
    return resp


# ============================================================ 내보내기
@app.get("/api/export")
@login_required
def export_all():
    uid = current_user()["id"]
    notes = [note_json(r, uid) for r in db().execute("SELECT * FROM notes WHERE user_id=?", (uid,)).fetchall()]
    labels = [{"id": r["id"], "name": r["name"]} for r in
              db().execute("SELECT * FROM labels WHERE user_id=?", (uid,)).fetchall()]
    resp = jsonify({"notes": notes, "labels": labels})
    resp.headers["Content-Disposition"] = "attachment; filename=keep-backup.json"
    return resp


# ============================================================ 정적 파일
@app.get("/")
def index():
    resp = send_from_directory(app.static_folder, "index.html")
    resp.headers["Cache-Control"] = "no-cache"
    return resp


@app.get("/healthz")
def healthz():
    return "ok"


if __name__ == "__main__":
    app.run(host="0.0.0.0", port=int(os.environ.get("PORT", "8080")))
