# Keep Clone v2 — 자체 호스팅 구글 킵 스타일 메모/문서 앱

Proxmox 위의 LXC/VM 한 대에서 바로 돌릴 수 있는 메모 앱입니다.
Flask + SQLite + 순수 JavaScript이고, CKEditor 5와 Sortable.js는 `app/static/vendor/`에 내장되어 있어 **인터넷 연결 없이** 동작합니다.

## 기능

**메모 (v1 기능 그대로)** — 구글 킵 레이아웃, 체크리스트, 고정, 배경색 12종, 보관, 라벨, 검색, 이미지, 그리드/목록 보기, 다크 모드, 모바일 대응

**v2 추가 기능**

| 기능 | 사용법 |
|---|---|
| 카드 드래그 정렬 | 카드를 끌어서 놓기 (고정 그룹/일반 그룹 각각, 터치는 길게 누른 뒤 끌기). 순서는 서버에 저장됨 |
| 알림(리마인더) | 카드/편집창의 🔔 → 날짜·시간, 반복(매일/매주/매월/매년). 시간이 되면 화면에 알림 카드 + 브라우저 알림 + 소리, 사이드바 "알림"에서 모아보기. 10분 뒤 다시 알림(스누즈) 지원 |
| 푸시 알림 | 브라우저를 닫아도 받으려면 설정 → 알림 주소에 ntfy / Discord / Slack 웹훅 URL 지정 |
| 여러 사용자 | 첫 접속 때 관리자 계정 생성 → 설정 → 사용자 관리에서 추가/삭제/비밀번호 재설정. 메모·라벨·이미지는 사용자별로 완전히 분리 |
| 버전 기록 | 편집창 ⋮ → "버전 기록". 문서를 열어 편집할 때마다 이전 상태를 1개씩 보관하고 **최대 10개**까지 유지. 복원 직전 상태도 기록되므로 복원을 되돌릴 수 있음 |
| 휴지통 | 삭제한 메모는 7일 뒤 자동 영구 삭제 (복원 가능) |
| CKEditor 편집기 | 제목/굵게/색/표/이미지/코드블록/체크박스/정렬 등 + **소스(HTML) 편집** 버튼. 저장 시 서버가 위험한 태그·속성(script, onclick, javascript: 등)을 제거 |
| 문서 간 링크 | `memo://3`(번호) 또는 `memo://문서제목`. 툴바의 링크 버튼(문서 링크)으로 목록에서 고르거나, 링크 대화상자에 직접 입력. 읽기 모드/카드에서 클릭하면 이동하고 "이전 문서" 버튼으로 돌아옴. 편집 중에는 Ctrl(⌘)+클릭. ⋮ → "링크 복사"로 현재 문서의 `memo://번호`를 복사 |
| 문서 잠금 | ⋮ → "문서 잠금". 잠근 문서는 제목만 보이고 내용·이미지·버전 기록·검색은 비밀번호를 입력해야 열림. 15분간 사용이 없으면 다시 잠김 |
| 팝업 모드 | 상단 📄+ 버튼(새 메모 팝업), 편집창 ⋮ → "팝업 창으로 열기". 작은 별도 창에서 편집하며 자동 저장, 메인 창은 자동으로 갱신 |
| 항상 위 | 편집창 ⋮ → "항상 위 창으로 열기" (Document Picture-in-Picture). 아래 제한 사항 참고 |

> 문서 번호는 사용자별로 1부터 순서대로 붙으며, 편집창 하단에 `문서 #3`처럼 표시됩니다. 제목이 같은 문서가 여럿이면 `memo://제목`은 가장 최근에 수정한 문서로 연결되므로, 정확히 가리키려면 번호를 쓰세요.

## 설치 0. Proxmox 원터치 (LXC 자동 생성 + 설치)

Proxmox **호스트 셸**(웹 화면 → 노드 이름 → Shell)에서 root로 한 줄만 실행하면 LXC 컨테이너(Debian 12)를 만들고 앱까지 설치합니다.

```bash
bash -c "$(wget -qLO - https://raw.githubusercontent.com/아이디/keep-clone/main/deploy/proxmox-install.sh)"
```

- 저장소 주소, (Private이면) GitHub 토큰, 관리자 계정을 물어봅니다. 나머지는 자동(ID=다음 빈 번호, 디스크 4GB, RAM 512MB, DHCP).
- Private 저장소는 raw 주소를 받을 수 없으니, 스크립트 내용을 호스트 셸에서 `nano /root/keep-install.sh`로 붙여 넣고 `bash /root/keep-install.sh` 로 실행하세요.
- 질문 없이: `KEEP_REPO=... CT_ID=120 CT_IP=192.168.0.50/24 CT_GW=192.168.0.1 CT_RAM=1024 bash proxmox-install.sh` (그 외 `CT_DISK`, `CT_STORAGE`, `CT_BRIDGE` 등)
- 업데이트: `pct exec 컨테이너ID -- keep-update`

## 설치 A. Docker (LXC 또는 VM 안에서)

LXC라면 만들 때 **Options → Features → Nesting, keyctl** 을 켜 두세요.

```bash
curl -fsSL https://get.docker.com | sh      # Docker 가 없다면
cd keep-clone
nano docker-compose.yml                     # 필요한 환경변수 조정 (선택)
docker compose up -d --build
```

`http://서버IP:8080` 접속 → 첫 화면에서 관리자 계정을 만듭니다. 데이터는 `./data`(DB와 이미지)에 저장됩니다.

## 설치 B. Docker 없이 (systemd, 가장 가벼움)

Debian 12 / Ubuntu 22.04 이상 LXC에서 root로:

```bash
cd keep-clone
bash deploy/install-lxc.sh                  # 첫 접속 화면에서 관리자 생성
# 또는  bash deploy/install-lxc.sh 아이디 비밀번호
```

- 앱 `/opt/keep`, 데이터 `/var/lib/keep`, 설정 `/etc/keep.env`
- 상태 `systemctl status keep`, 로그 `journalctl -u keep -f`
- 업데이트: 새 파일을 올리고 스크립트를 다시 실행 (설정·데이터 유지)

## v1에서 업그레이드

기존 `data` 폴더를 그대로 두고 새 버전을 실행하면 DB가 자동으로 변환됩니다. 기존 메모와 라벨은 **처음 만드는 관리자 계정**의 것이 되고, 평문 본문은 문서(HTML)로 바뀝니다. (실행 전에 `data` 폴더를 한 번 복사해 두세요.) v1의 `KEEP_PASSWORD`는 더 이상 쓰이지 않습니다.

## 환경변수

| 변수 | 기본값 | 설명 |
|---|---|---|
| `KEEP_DATA_DIR` | `app/data` | DB·이미지 저장 경로 |
| `KEEP_ADMIN_USER` / `KEEP_ADMIN_PASSWORD` | (없음) | 계정이 하나도 없을 때 이 관리자를 자동 생성 |
| `KEEP_ALLOW_SIGNUP` | `0` | `1`이면 로그인 화면에 회원가입 표시 |
| `KEEP_TRASH_DAYS` | `7` | 휴지통 보관 일수 |
| `KEEP_MAX_REVISIONS` | `10` | 문서당 버전 기록 개수 |
| `KEEP_AUTO_BACKUP_HOURS` | `24` | 서버 자동 전체 백업 간격(시간), `0`이면 비활성 |
| `KEEP_AUTO_BACKUP_KEEP` | `7` | 자동 백업 보관 개수 |
| `KEEP_RESTORE_MAX_MB` | `512` | 백업 복원·테이크아웃 가져오기 업로드 허용 크기(MB) |
| `KEEP_REV_INTERVAL` | `120` | (편집 세션 정보 없이 저장하는 API 호출에 한해) 새 버전을 만드는 최소 간격(초) |
| `KEEP_UNLOCK_MINUTES` | `15` | 잠금 해제 후 자동으로 다시 잠기기까지의 무조작 시간 |
| `KEEP_WEBHOOK_URL` | (없음) | 모든 사용자에게 쓰는 기본 푸시 알림 주소 |
| `KEEP_ALLOW_USER_WEBHOOK` | `0` | `1`이면 일반 사용자도 자기 알림 주소를 설정 가능 (기본은 관리자만) |
| `KEEP_COOKIE_SECURE` | `0` | HTTPS 프록시 뒤에서는 `1` |
| `KEEP_TRUSTED_ORIGINS` | (없음) | 프록시가 Host를 바꿔 전달할 때 허용할 호스트(쉼표 구분) |

## 백업 · 복원

관리자의 **설정 → 백업 · 복원** 메뉴에서 사용할 수 있습니다.

- **전체 백업 내려받기**: 모든 사용자·메모(잠긴 문서 포함)·라벨·버전 기록·업로드 이미지를 담은 zip을 내려받습니다. (`GET /api/admin/backup`)
- **자동 백업**: 24시간마다 서버의 `data/backups/` 폴더에 자동 백업이 만들어지고 최근 7개가 보관됩니다. (`KEEP_AUTO_BACKUP_HOURS=0`으로 끄기)
- **복원**: 내려받은 백업 파일을 업로드하거나, 서버에 보관된 자동/안전 백업을 골라 복원합니다. "복원"이라고 입력해야 진행되며, **복원 직전 상태는 항상 안전 백업(`data/backups/pre-restore-*.zip`)으로 먼저 보관**됩니다. 복원 중 오류가 나면 기존 데이터는 그대로 유지됩니다.
- 참고: 사용자별 JSON 내보내기(`GET /api/export`)는 잠긴 문서의 본문이 빠지지만, 관리자용 전체 백업 zip은 잠금 상태(해시 포함)까지 그대로 보관하므로 복원 후에도 기존 잠금 비밀번호로 열 수 있습니다.

## 구글 테이크아웃 가져오기

[takeout.google.com](https://takeout.google.com)에서 **Keep만 선택**해 내려받은 zip을 관리자의 **설정 → 구글 테이크아웃 가져오기**에서 업로드합니다. (`POST /api/admin/import/takeout`)

- 메모·체크리스트·라벨·이미지 첨부·고정/보관/휴지통 상태·색상·생성/수정 시각이 그대로 매핑됩니다. 업로드한 관리자의 계정에 추가되며 기존 데이터는 수정·삭제되지 않습니다.
- 분할 파일(`takeout-...-001.zip` 등)은 여러 개를 한 번에 선택할 수 있고, `Keep/` 폴더 위치(중첩 경로 포함)는 자동으로 찾습니다.
- 같은 내용(제목·본문·생성 시각)의 메모가 이미 있으면 중복으로 간주하고 건너뜁니다. 같은 파일을 다시 올려도 메모가 중복되지 않습니다.
- 이미지 외 형식(PDF 등)의 첨부와 파일 누락 첨부는 건너뛰고 메모 본문은 그대로 가져옵니다. 리마인더는 구글 Tasks 별도 내보내기라 포함되지 않습니다.
- 업로드 크기는 `KEEP_RESTORE_MAX_MB`(기본 512MB) 제한을 따릅니다.

## 데스크톱 클라이언트 (KeepSync)

서버와 동기화하는 Windows 데스크톱 클라이언트가 `keep-sync/`에 있습니다.
.NET 10 WinForms + WebView2로 만들어지며 메모 보기/편집, 오프라인 편집 후 자동 전송, 자동 동기화(기본 60초)를 지원합니다.
빌드와 배포 방법은 `keep-sync/README.md`를 참고하세요. 동기화 엔진의 종단간 테스트 하네스는 `keep-sync-engine-test/`에 있습니다.

## 알아둘 점 · 제한 사항

- **항상 위(Always on top)**: 웹 브라우저는 일반 창을 항상 위에 둘 수 없어서 Chromium의 *Document Picture-in-Picture* 기능을 사용합니다. **Chrome/Edge 116 이상**에서 **HTTPS 또는 localhost**로 접속했을 때만 동작합니다(localhost + Chrome 헤드리스 환경에서 창 생성과 편집기 표시까지 확인했습니다). 내부망 `http://192.168.x.x`로 쓰는 경우 `chrome://flags/#unsafely-treat-insecure-origin-as-secure`에 그 주소를 추가하고 브라우저를 재시작하세요. Firefox/Safari는 미지원이므로 "팝업 창" + OS의 항상 위 기능(Windows PowerToys: Win+Ctrl+T)을 쓰세요.
- **문서 잠금은 앱 수준의 잠금**입니다. 서버가 비밀번호 없이는 내용을 내주지 않지만, 데이터베이스 파일 자체가 암호화되는 것은 아니므로 서버 관리자는 파일을 통해 읽을 수 있습니다. 비밀번호를 잊으면 복구할 수 없습니다. 잠긴 문서는 사용자별 JSON 내보내기에서도 내용이 빠지고, 휴지통 비우기에서도 건너뜁니다(열어서 삭제). 관리자용 전체 백업 zip에는 내용이 포함됩니다.
- **버전 기록**은 "편집 세션"(문서를 열어 편집하는 한 번의 작업)마다 직전 상태를 1개 저장합니다. 같은 세션 안의 자동 저장은 새 버전을 만들지 않습니다.
- **알림**: 브라우저 알림·소리는 해당 탭이 열려 있을 때 동작합니다(30초 간격 확인). 탭을 닫아 둔 경우를 위해 푸시 알림 주소를 설정하세요. 푸시는 서버가 20초 간격으로 확인해 보냅니다.
- 이 앱은 **워커 1개**로 실행해야 합니다(알림 스케줄러, 잠금 상태, SQLite 때문). 제공된 Docker/systemd 설정이 그렇게 되어 있습니다.
- 카드 배치는 위→아래, 왼쪽→오른쪽 열 순서로 채워집니다. 드래그하면 그 순서가 저장됩니다.
- 이미지는 문서 본문에 삽입하거나(CKEditor), 체크리스트 메모에 첨부할 수 있고 업로드한 사용자만 볼 수 있습니다.
- CKEditor 5는 GPL 라이선스 키로 내장되어 있습니다. 개인/자체 호스팅 용도는 문제없지만, 상업적으로 재배포할 계획이라면 CKEditor의 라이선스 조건을 확인하세요.
- HTTPS는 내장되어 있지 않습니다. 외부에 공개하려면 Nginx Proxy Manager / Caddy / Cloudflare Tunnel 같은 리버스 프록시로 HTTPS를 붙이거나 VPN(Tailscale, WireGuard) 뒤에서만 쓰세요. 로그인 시도는 계정·IP별로 제한되어 있습니다.

## 백업

사이드바 하단 "백업 내려받기"는 내 메모 전체를 JSON으로 내려받습니다(이미지 제외, 잠긴 문서 내용 제외). 완전한 백업은 `data` 폴더(또는 `/var/lib/keep`)를 통째로 복사하거나 Proxmox 백업(vzdump)을 쓰세요.

## 구조

```
app/app.py            Flask API (사용자·메모·라벨·잠금·버전·알림·업로드·정화)
app/static/           index.html, style.css, app.js
app/static/vendor/    CKEditor 5, Sortable.js (오프라인 내장)
Dockerfile, docker-compose.yml
deploy/               systemd 서비스, LXC 설치 스크립트, Proxmox 원터치 설치 스크립트
keep-sync/            Windows 데스크톱 동기화 클라이언트 (KeepSync)
keep-sync-engine-test/ 동기화 엔진 종단간 테스트 하네스
```

## 로컬에서 시험해 보기

```bash
pip install -r requirements.txt
cd app && python app.py        # http://localhost:8080
```

## 현재 배포: Tailscale 전용 접근

이 저장소의 실제 배포(Proxmox LXC CT 102)는 LAN 노출 없이 Tailscale로만 접속합니다.

- CT 안에 tailscaled를 `--tun=userspace-networking` 모드로 설치 (컨테이너에 TUN 장치 없음)
- gunicorn은 `127.0.0.1:8080`에만 바인딩 (`keep.service.d/loopback.conf` 오버라이드)
- `tailscale serve --bg --https=443 8080`로 HTTPS 프록시, 주소는 `https://keep.taila338ea.ts.net`
- 인증서/TLS는 tailscaled가 자동으로 관리
- Windows 클라이언트(KeepSync) 기본 서버 주소도 같은 URL을 사용
