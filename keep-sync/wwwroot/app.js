/* KeepSync UI - WebView2 브리지 기반 Keep 스타일 화면 */
(function () {
  "use strict";

  if (!window.chrome || !window.chrome.webview) {
    document.body.innerHTML =
      '<div style="padding:40px;font-family:sans-serif">이 화면은 KeepSync 앱 내부에서만 동작합니다.</div>';
    return;
  }

  var COLORS = ["default", "red", "orange", "yellow", "green", "teal",
                "blue", "darkblue", "purple", "pink", "brown", "gray"];

  var state = {
    notes: [],
    labels: [],
    server: "",
    pending: 0,
    view: "notes",   // notes | reminders | archive | trash | label:<id>
    q: "",
  };
  var editor = { open: false, isNew: false, note: null, session: "", saveTimer: null };
  var imageCache = {};   // src -> dataUrl ("": 실패)

  // ---------------------------------------------------------------- 브리지
  function send(cmd, extra) {
    var msg = Object.assign({ cmd: cmd }, extra || {});
    window.chrome.webview.postMessage(msg);
  }

  window.chrome.webview.addEventListener("message", function (e) {
    var m;
    // PostWebMessageAsJson 은 e.data 가 이미 객체로 오므로 문자열인 경우만 파싱한다.
    try {
      m = (typeof e.data === "string") ? JSON.parse(e.data) : e.data;
    } catch (err) { return; }
    if (!m || !m.type) return;
    if (m.type === "state") onState(m.data);
    else if (m.type === "status") setStatus(m.data.text);
    else if (m.type === "toast") toast(m.data.text);
    else if (m.type === "image") onImage(m.data);
  });

  // 진단: JS 런타임 오류를 C# 로 보내 debug.log 에 남긴다.
  window.addEventListener("error", function (ev) {
    try { send("jsError", { message: ev.message || "", file: ev.filename || "", line: ev.lineno || 0 }); } catch (e) { }
  });

  function onState(d) {
    state.notes = d.notes || [];
    state.labels = d.labels || [];
    state.server = d.server || "";
    state.pending = d.pending || 0;
    renderSidebar();
    renderGrid();
  }

  function setStatus(text) {
    document.getElementById("statusText").textContent = text || "";
  }

  var toastTimer = null;
  function toast(text) {
    var el = document.getElementById("toast");
    el.textContent = text;
    el.hidden = false;
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { el.hidden = true; }, 2600);
  }

  // ---------------------------------------------------------------- 유틸
  function esc(s) {
    return String(s == null ? "" : s)
      .replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function htmlToText(html) {
    var div = document.createElement("div");
    div.innerHTML = html || "";
    return div.textContent || "";
  }

  function notePlain(n) {
    var t = (n.title || "") + " " + htmlToText(n.content || "");
    (n.items || []).forEach(function (it) { t += " " + (it.text || ""); });
    return t.toLowerCase();
  }

  // ---------------------------------------------------------------- 필터/정렬
  function visibleNotes() {
    var v = state.view;
    var q = state.q.trim().toLowerCase();
    var list = state.notes.filter(function (n) {
      if (v === "trash") return n.trashed;
      if (n.trashed) return false;
      if (v === "archive") return n.archived;
      if (v === "reminders") return !!n.remindAt;
      if (v.indexOf("label:") === 0) {
        var lid = v.slice(6);
        return (n.labels || []).indexOf(lid) >= 0;
      }
      return !n.archived; // notes
    });
    if (q) list = list.filter(function (n) { return notePlain(n).indexOf(q) >= 0; });
    list.sort(function (a, b) {
      var p = (b.pinned ? 1 : 0) - (a.pinned ? 1 : 0);
      if (p) return p;
      return (a.position || 0) - (b.position || 0);
    });
    return list;
  }

  // ---------------------------------------------------------------- 렌더
  function renderSidebar() {
    document.getElementById("serverLine").textContent = "서버: " + state.server;
    var pl = document.getElementById("pendingLine");
    pl.textContent = state.pending > 0 ? "전송 대기 " + state.pending + "건" : "모두 동기화됨";

    // 갯수: 전체(휴지통 제외)와 뷰/라벨별 메모 수를 작게 보여준다.
    var c = { notes: 0, reminders: 0, archive: 0, trash: 0 }, lc = {};
    state.notes.forEach(function (n) {
      if (n.trashed) { c.trash++; return; }
      if (n.archived) c.archive++; else c.notes++;
      if (n.remindAt) c.reminders++;
      (n.labels || []).forEach(function (lid) { lc[lid] = (lc[lid] || 0) + 1; });
    });
    var total = c.notes + c.archive;
    document.getElementById("totalLine").textContent = total ? "전체 메모 " + total + "개" : "";
    document.querySelectorAll(".view-btn").forEach(function (b) {
      var s = b.querySelector(".cnt");
      if (s) s.textContent = c[b.dataset.view] ? String(c[b.dataset.view]) : "";
    });

    var box = document.getElementById("labels");
    box.innerHTML = "";
    state.labels.forEach(function (l) {
      var item = document.createElement("div");
      item.className = "label-item" + (state.view === "label:" + l.id ? " active" : "");
      var name = document.createElement("span");
      name.textContent = l.name;
      var cnt = document.createElement("span");
      cnt.className = "cnt";
      cnt.textContent = lc[l.id] ? String(lc[l.id]) : "";
      var del = document.createElement("button");
      del.className = "del";
      del.textContent = "x";
      del.title = "라벨 삭제";
      del.addEventListener("click", function (ev) {
        ev.stopPropagation();
        if (confirm("라벨 '" + l.name + "' 을(를) 삭제할까요? 메모의 라벨도 제거됩니다.")) {
          send("labelDelete", { id: l.id });
        }
      });
      item.appendChild(name);
      item.appendChild(cnt);
      item.appendChild(del);
      item.addEventListener("click", function () { setView("label:" + l.id); });
      box.appendChild(item);
    });
  }

  function renderGrid() {
    var grid = document.getElementById("grid");
    var list = visibleNotes();
    document.getElementById("emptyHint").hidden = list.length > 0;
    grid.innerHTML = "";
    list.forEach(function (n) { grid.appendChild(noteCard(n)); });
    applyImages(grid);
    layoutGrid();
    grid.querySelectorAll("img").forEach(function (img) {
      img.addEventListener("load", layoutGrid, { once: true });
    });
  }

  // CSS 그리드 매서리: 카드 높이만큼 행 span 을 계산한다 (넓은 메모는 2열 span).
  function layoutGrid() {
    var grid = document.getElementById("grid");
    var rowH = 8, gap = 12;
    grid.querySelectorAll(".note").forEach(function (card) {
      var h = card.getBoundingClientRect().height;
      card.style.gridRowEnd = "span " + Math.max(1, Math.ceil((h + gap) / rowH));
    });
  }

  var gridLayoutTimer;
  window.addEventListener("resize", function () {
    clearTimeout(gridLayoutTimer);
    gridLayoutTimer = setTimeout(layoutGrid, 150);
  });

  function noteCard(n) {
    var card = document.createElement("div");
    card.className = "note c-" + (n.color || "default") + (n.size ? " wide" : "");
    card.dataset.id = n.id;

    if (n.title) {
      var h = document.createElement("h3");
      h.textContent = n.title;
      card.appendChild(h);
    }

    if (n.locked && !(n.content || "").length && (n.type !== "list" || !(n.items || []).length)) {
      var lock = document.createElement("div");
      lock.className = "body";
      lock.textContent = "잠긴 메모";
      card.appendChild(lock);
    } else if (n.type === "list") {
      var ul = document.createElement("ul");
      ul.className = "items";
      (n.items || []).forEach(function (it) {
        var li = document.createElement("li");
        if (it.checked) li.className = "done";
        var cb = document.createElement("input");
        cb.type = "checkbox";
        cb.checked = !!it.checked;
        cb.addEventListener("click", function (ev) { ev.stopPropagation(); });
        var txt = document.createElement("span");
        txt.className = "txt";
        txt.textContent = it.text || "";
        li.appendChild(cb);
        li.appendChild(txt);
        ul.appendChild(li);
      });
      card.appendChild(ul);
    } else if (n.content) {
      var body = document.createElement("div");
      body.className = "body";
      body.innerHTML = n.content;
      card.appendChild(body);
    }

    var meta = document.createElement("div");
    meta.className = "meta";
    if (n.pinned) {
      var pm = document.createElement("span");
      pm.className = "pinmark";
      pm.textContent = "고정";
      card.appendChild(pm);
    }
    (n.labels || []).forEach(function (lid) {
      var l = state.labels.find(function (x) { return x.id === lid; });
      if (!l) return;
      var chip = document.createElement("span");
      chip.className = "chip";
      chip.textContent = l.name;
      meta.appendChild(chip);
    });
    if (n.localState) {
      var badge = document.createElement("span");
      badge.className = "badge-pending";
      badge.textContent = "전송 대기";
      meta.appendChild(badge);
    }
    if (meta.childNodes.length) card.appendChild(meta);

    card.addEventListener("click", function () { openEditor(n); });
    return card;
  }

  // ---------------------------------------------------------------- 이미지
  function applyImages(root) {
    var imgs = root.querySelectorAll("img");
    imgs.forEach(function (img) {
      var src = img.getAttribute("src") || "";
      if (src.indexOf("/uploads/") !== 0) return;
      if (src in imageCache) {
        setImg(img, imageCache[src]);
      } else {
        img.removeAttribute("src");
        img.style.background = "#eee";
        img.style.minHeight = "40px";
        send("getImage", { src: src });
      }
    });
  }

  function setImg(img, dataUrl) {
    if (!dataUrl) { img.style.display = "none"; layoutGrid(); return; }
    img.src = dataUrl;
    img.style.background = "";
    img.style.minHeight = "";
    layoutGrid();
  }

  function onImage(d) {
    imageCache[d.src] = d.dataUrl || "";
    document.querySelectorAll('img[src^="/uploads/"], img[data-src]').forEach(function (img) {
      var src = img.getAttribute("src") || img.dataset.src;
      if (src === d.src) setImg(img, imageCache[d.src]);
    });
  }

  // ---------------------------------------------------------------- 뷰 전환
  function setView(v) {
    state.view = v;
    document.querySelectorAll(".view-btn").forEach(function (b) {
      b.classList.toggle("active", b.dataset.view === v);
    });
    renderSidebar();
    renderGrid();
  }

  document.querySelectorAll(".view-btn").forEach(function (b) {
    b.addEventListener("click", function () { setView(b.dataset.view); });
  });

  document.getElementById("searchBox").addEventListener("input", function (e) {
    state.q = e.target.value;
    renderGrid();
  });

  document.getElementById("syncBtn").addEventListener("click", function () {
    setStatus("동기화 요청…");
    send("syncNow");
  });

  document.getElementById("settingsBtn").addEventListener("click", function () {
    send("openSettings");
  });

  document.getElementById("labelAddBtn").addEventListener("click", function () {
    var name = prompt("새 라벨 이름:");
    if (name && name.trim()) send("labelCreate", { name: name.trim() });
  });

  // ---------------------------------------------------------------- 새 메모
  document.getElementById("noteStarter").addEventListener("click", function () {
    openEditor(null);
  });

  // ---------------------------------------------------------------- 편집기
  var mask = document.getElementById("editorMask");
  var edTitle = document.getElementById("edTitle");
  var edBody = document.getElementById("edBody");
  var edList = document.getElementById("edList");
  var edLabelPicker = document.getElementById("edLabelPicker");

  function openEditor(note) {
    editor.open = true;
    editor.isNew = !note;
    editor.note = note;
    editor.session = Date.now().toString(36) + Math.random().toString(36).slice(2, 8);

    edTitle.value = note ? (note.title || "") : "";
    var locked = !!(note && note.locked);
    document.getElementById("edLock").hidden = !locked;
    edBody.hidden = locked;

    if (note && note.type === "list") {
      edBody.hidden = true;
      edList.hidden = false;
      renderEditList(note.items || []);
    } else {
      edList.hidden = true;
      edBody.hidden = locked;
      edBody.innerHTML = (note && note.content) || "";
      applyImages(edBody);
    }

    renderColors(note ? (note.color || "default") : "default");
    document.getElementById("edPinBtn").classList.toggle("on", !!(note && note.pinned));
    document.getElementById("edArchiveBtn").classList.toggle("on", !!(note && note.archived));
    document.getElementById("edSizeBtn").classList.toggle("on", !!(note && note.size));

    var trashBtn = document.getElementById("edTrashBtn");
    var restoreBtn = document.getElementById("edRestoreBtn");
    var permaBtn = document.getElementById("edPermaBtn");
    if (note && note.trashed) {
      trashBtn.hidden = true;
      restoreBtn.hidden = false;
      permaBtn.hidden = false;
    } else {
      trashBtn.hidden = !note;
      restoreBtn.hidden = true;
      permaBtn.hidden = true;
    }
    edLabelPicker.hidden = true;

    mask.hidden = false;
    setTimeout(function () { (note ? edTitle : edBody).focus(); }, 30);
  }

  function closeEditor() {
    if (!editor.open) return;
    if (editor.isNew) {
      var title = edTitle.value.trim();
      var html = edBody.hidden ? "" : edBody.innerHTML.trim();
      var hasList = !edList.hidden && edList.querySelectorAll(".ed-item").length > 0;
      var items = hasList ? collectItems() : [];
      var nonEmpty = title || htmlToText(html).trim() ||
        items.some(function (it) { return (it.text || "").trim(); });
      if (nonEmpty) {
        send("create", {
          title: title,
          content: html,
          type: hasList ? "list" : "text",
          items: items,
          color: currentColor,
          size: document.getElementById("edSizeBtn").classList.contains("on"),
          labels: [],
        });
      }
    }
    editor.open = false;
    editor.note = null;
    mask.hidden = true;
    renderGrid();
  }

  mask.addEventListener("click", function (e) {
    if (e.target === mask) closeEditor();
  });
  document.addEventListener("keydown", function (e) {
    if (e.key === "Escape" && editor.open) closeEditor();
  });

  // 색상
  var currentColor = "default";
  function renderColors(sel) {
    currentColor = sel;
    var box = document.getElementById("edColors");
    box.innerHTML = "";
    COLORS.forEach(function (c) {
      var dot = document.createElement("span");
      dot.className = "color-dot c-" + c + (c === sel ? " sel" : "");
      dot.title = c;
      dot.addEventListener("click", function () {
        renderColors(c);
        scheduleSave();
      });
      box.appendChild(dot);
    });
  }

  // 체크리스트 편집
  function renderEditList(items) {
    edList.innerHTML = "";
    items.forEach(function (it) { edList.appendChild(makeEditItem(it)); });
  }

  function makeEditItem(it) {
    var row = document.createElement("div");
    row.className = "ed-item" + (it.checked ? " done" : "");
    var cb = document.createElement("input");
    cb.type = "checkbox";
    cb.checked = !!it.checked;
    cb.addEventListener("change", function () {
      row.classList.toggle("done", cb.checked);
      scheduleSave();
    });
    var txt = document.createElement("span");
    txt.className = "txt";
    txt.contentEditable = "true";
    txt.textContent = it.text || "";
    txt.addEventListener("input", scheduleSave);
    row.appendChild(cb);
    row.appendChild(txt);
    edList.appendChild(row);
    return row;
  }

  function collectItems() {
    var out = [];
    edList.querySelectorAll(".ed-item").forEach(function (row) {
      out.push({
        text: row.querySelector(".txt").textContent,
        checked: row.querySelector("input").checked,
      });
    });
    return out;
  }

  // 저장 (디바운스)
  function scheduleSave() {
    clearTimeout(editor.saveTimer);
    editor.saveTimer = setTimeout(saveEdit, 600);
  }

  function currentPayload() {
    return {
      id: editor.note ? editor.note.id : "",
      title: edTitle.value.trim(),
      content: edBody.hidden ? "" : edBody.innerHTML,
      type: !edList.hidden ? "list" : "text",
      items: !edList.hidden ? collectItems() : [],
      color: currentColor,
      labels: selectedLabels(),
      pinned: document.getElementById("edPinBtn").classList.contains("on"),
      archived: document.getElementById("edArchiveBtn").classList.contains("on"),
      size: document.getElementById("edSizeBtn").classList.contains("on"),
      session: editor.session,
    };
  }

  function saveEdit() {
    if (!editor.open || editor.isNew || !editor.note) return;
    if (editor.note.locked) return;
    send("update", currentPayload());
  }

  edTitle.addEventListener("input", scheduleSave);
  edBody.addEventListener("input", scheduleSave);

  // 편집기 버튼
  document.getElementById("edButtons").addEventListener("click", function (e) {
    var btn = e.target.closest("button");
    if (!btn) return;
    var act = btn.dataset.act;
    if (act === "bold" || act === "italic" || act === "strike") {
      document.execCommand(act === "strike" ? "strikeThrough" : act, false, null);
      edBody.focus();
      scheduleSave();
    } else if (act === "checklist") {
      if (edList.hidden) {
        // 텍스트 메모를 체크리스트로 전환
        edBody.hidden = true;
        edList.hidden = false;
        renderEditList([{ text: "", checked: false }]);
      } else {
        makeEditItem({ text: "", checked: false }).querySelector(".txt").focus();
      }
      scheduleSave();
    } else if (act === "pin") {
      btn.classList.toggle("on");
      scheduleSave();
    } else if (act === "archive") {
      btn.classList.toggle("on");
      scheduleSave();
    } else if (act === "size") {
      btn.classList.toggle("on");
      scheduleSave();
    } else if (act === "label") {
      renderLabelPicker();
      edLabelPicker.hidden = !edLabelPicker.hidden;
    } else if (act === "trash") {
      if (editor.note) {
        send("trash", { id: editor.note.id });
        closeEditor();
      }
    }
  });

  document.getElementById("edRestoreBtn").addEventListener("click", function () {
    if (editor.note) { send("restore", { id: editor.note.id }); closeEditor(); }
  });
  document.getElementById("edPermaBtn").addEventListener("click", function () {
    if (editor.note && confirm("이 메모를 영구 삭제할까요? 되돌릴 수 없습니다.")) {
      send("permaDelete", { id: editor.note.id });
      closeEditor();
    }
  });

  // 라벨 선택
  function selectedLabels() {
    var out = [];
    edLabelPicker.querySelectorAll(".lab-toggle.on").forEach(function (b) {
      out.push(b.dataset.id);
    });
    return out;
  }

  function renderLabelPicker() {
    edLabelPicker.innerHTML = "";
    var sel = editor.note ? (editor.note.labels || []) : [];
    state.labels.forEach(function (l) {
      var b = document.createElement("button");
      b.className = "lab-toggle" + (sel.indexOf(l.id) >= 0 ? " on" : "");
      b.dataset.id = l.id;
      b.textContent = l.name;
      b.addEventListener("click", function () {
        b.classList.toggle("on");
        scheduleSave();
      });
      edLabelPicker.appendChild(b);
    });
    if (!state.labels.length) {
      var empty = document.createElement("span");
      empty.textContent = "라벨이 없습니다. 왼쪽 + 로 추가하세요.";
      empty.style.fontSize = "12px";
      empty.style.color = "#80868b";
      edLabelPicker.appendChild(empty);
    }
  }

  // ---------------------------------------------------------------- 시작
  setStatus("앱 준비 중…");
  send("ready");
})();
