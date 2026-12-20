# KeepSync — keep-clone 서버 동기화 데스크톱 클라이언트

keep-clone 서버와 동기화하는 Windows 데스크톱 클라이언트입니다.
.NET 10 WinForms + WebView2로 만들어지며, 서버의 웹 화면 자원(wwwroot)을 그대로 띄워 Keep 방식의 UI를 사용합니다.

## 기능

- 서버 기준 메모 보기/편집/생성, 고정, 라벨, 보관, 휴지통
- 오프라인 편집: 연결이 끊긴 상태의 수정은 로컬 SQLite DB에 대기 저장되고, 연결 복구 시 서버로 자동 전송
- 자동 동기화: 기본 60초 주기 (`config.json`의 `syncSeconds`로 변경)
- 충돌 정책: 로컬에서 아직 보내지 않은 변경이 우선, 그 외에는 서버의 `updated_at`이 우선
- 로그인 세션 쿠키를 `config.json`에 저장 (비밀번호는 "비밀번호 기억" 체크 시 DPAPI로 암호화)
- 이미지는 서버에서 세션 쿠키로 가져와 표시 (v1에서는 이미지 업로드 미지원)

## 요구 사항

- .NET 10 SDK (빌드할 때)
- Microsoft Edge WebView2 Runtime (실행할 때)

## 빌드

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

출력은 `bin\Release\net10.0-windows\win-x64\publish\`입니다.
단일 파일 설정(`PublishSingleFile`)으로 publish하면 exe 하나만 나오므로
그 exe를 배포 폴더에 담아 압축하면 됩니다.

## 실행

`KeepSync.exe`를 더블클릭합니다. 첫 실행 시 로그인 창이 나타나며
서버 주소 기본값은 `https://keep.taila338ea.ts.net`이고 로그인 창에서 변경할 수 있습니다.
서버는 Tailscale 전용으로 노출되므로 접속하려는 PC에서 Tailscale이 실행 중이어야 합니다.
이미 실행 중일 때 다시 더블클릭하면 새 창 대신 기존 창이 앞으로 가져와진다
(창을 닫으면 트레이로 숨겨지고, 트레이 아이콘 더블클릭으로 다시 열린다).
설정과 로컬 데이터베이스는 `%APPDATA%\KeepSync\`에 저장됩니다.
동작 로그는 `%APPDATA%\KeepSync\debug.log`에 남습니다.

## 구조

| 파일 | 역할 |
|---|---|
| `Program.cs` | 진입점, 저장된 세션 복원, 계정 변경 시 캐시 초기화 |
| `LoginForm.cs` | 로그인 창 |
| `MainForm.cs` | WinForms 메인 창 + WebView2 호스트 + JS 브리지 |
| `SyncEngine.cs` | 동기화 루프(프롭 → push → pull), 오프라인 감지 |
| `ApiService.cs` | 서버 API 호출 (세션 쿠키 기반) |
| `LocalStore.cs` | 로컬 SQLite 캐시 |
| `AppConfig.cs` | 설정 파일, 데이터 경로 |
| `DebugLog.cs` | 파일 로깅 |
| `wwwroot/` | Keep 방식 UI 자원. 임베드 자원이며 첫 실행 시 `%APPDATA%\KeepSync\wwwroot`로 풀린다 |

주석과 문자열은 한국어만 사용한다.

## 테스트

`..\keep-sync-engine-test`는 동기화 엔진의 종단간 테스트 하네스입니다.
keep-clone 서버가 실행 중이어야 합니다:

```powershell
cd ..\keep-sync-engine-test
dotnet run -c Release -- http://서버주소:포트 관리자아이디 비밀번호
```

로그인, 생성/수정 전송, 오프라인 편집 후 재전송, 휴지통/복원/영구 삭제,
라벨 동기화, 서버 측 변경 반영 등 17개 검사를 수행한다.