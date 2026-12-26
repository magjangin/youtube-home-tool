# youtube home tool — 인수인계 문서 (AGENTS.md)

> 작성일 2026-11-15. 폴더의 코드·프로젝트 파일·기존 문서와 실제 게임 설치 폴더(Steam `.acf`, `UnityPlayer.dll`, `MelonLoader.dll`)를 읽어 정리했다.
> 이 문서 작성 시점에 인게임 재검증은 하지 않았다. **"실측"** 표시는 디스크에서 직접 읽은 값, **"미확인"**은 다음 세션에서 확인할 항목이다.

## 0. 프로젝트 개요

- **무엇인가:** YouTubeHomeTool(Avalonia, net10). Tampermonkey 스크립트가 유튜브 홈 추천을 수집해 로컬 수신 서버로 보내면 DB 저장·썸네일 다운로드·내보내기. 문서 `docs/`.
- **종류:** 게임 모드가 아닌 앱/도구
- **최근 수정일(파일 기준):** 2026-11-05
- **git 원격:** `origin` (`https://github.com/magjangin/youtube-home-tool.git`), `local` (`H:\local-repos\youtube home tool.git`)
- **최근 커밋:**
  - `cc58fb1 Add GitHub Sponsors funding configuration`
  - `d131b22 Initial commit: YouTubeHomeTool with comprehensive documentation`
- **먼저 읽을 기존 문서:**
  - [README.md](README.md)
  - [docs\README.md](docs/README.md)
  - [docs\architecture.md](docs/architecture.md)
  - [docs\archiver-injection.md](docs/archiver-injection.md)
  - [docs\build-and-deployment.md](docs/build-and-deployment.md)

## 1. 게임 버전 및 고정 여부

- 게임 모드가 아니므로 해당 없음.

## 2. 런타임 백엔드 및 디컴파일 경로

- 게임 모드가 아님. 런타임/언어: .NET (`net10.0`)
- 모드/앱 프로젝트 `YouTubeHomeTool\YouTubeHomeTool.csproj` 타깃 프레임워크: `net10.0` (SDK 스타일)

## 3. 설계 의도와 우회 사유 (Rationale)

코드 주석과 기존 문서에서 작성자가 남긴 의도·주의 문장을 그대로 옮겼다(파일:줄).

- `docs\architecture.md:106` — 다단계 해상도 폴백 (Fallback Strategy)**:
- `docs\archiver-injection.md:3` — 본 문서는 **YouTubeHomeTool**의 핵심 데이터 수집 엔진인 인젝션 스크립트([ArchiverScriptHelper.cs](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Services/ArchiverScriptHelper.cs)) 및 Tampermonkey 유저스크립트([youtube-home-archiver.us
- `docs\archiver-injection.md:10` — 본 도구의 아카이버 스크립트는 **"네트워크 인터셉트"**와 **"DOM 딥 스캐닝"**을 결합한 하이브리드 방식으로 설계되어 단 하나의 추천 영상도 누락 없이 포착합니다.
- `docs\archiver-injection.md:14` — 🔬 5대 핵심 수집 메커니즘

## 4. 핵심 훅 시그니처와 주입 파이프라인

- **주요 소스 파일(큰 순):**
  - `YouTubeHomeTool\Tampermonkey\youtube-home-archiver.user.js`
  - `YouTubeHomeTool\Services\ArchiverScriptHelper.cs`
  - `YouTubeHomeTool\ViewModels\MainWindowViewModel.cs`
  - `YouTubeHomeTool\Services\DatabaseService.cs`
  - `YouTubeHomeTool\Services\ArchiveReceiverServer.cs`
  - `YouTubeHomeTool\Services\ExportService.cs`
  - `YouTubeHomeTool\Services\ThumbnailDownloaderService.cs`
  - `YouTubeHomeTool\Models\ArchiveItem.cs`
  - `YouTubeHomeTool\Views\MainWindow.axaml.cs`
  - `YouTubeHomeTool\Program.cs`
  - `YouTubeHomeTool\ViewLocator.cs`
  - `YouTubeHomeTool\App.axaml.cs`

## 5. 시도했다가 실패한 것들 (Dead Ends)

코드 주석과 기존 문서에서 실패·크래시·금지 관련 문장을 그대로 옮겼다(파일:줄). 같은 방법을 다시 시도하기 전에 해당 위치를 읽을 것.

- `docs\archiver-injection.md:50` — 쇼츠는 일반 영상과 달리 1회 재생 후 끝나지 않고 무한 반복되는 특성이 있습니다. 이를 정밀하게 측정하기 위한 로직이 내장되어 있습니다.
- `docs\build-and-deployment.md:62` — 배포 완료 후 `publish` 디렉터리에 생성된 디버그 심볼(`.pdb`)이나 XML 문서 주석(`.xml`)을 제거하여 순수한 실행 파일과 필수 파일만 남길 수 있습니다:
- `docs\build-and-deployment.md:80` — `%LOCALAPPDATA%\YouTubeHomeTool\crash.log`
- `docs\build-and-deployment.md:89` — 증상**: 앱 실행 시 상태창에 `[서버 오류] 시작 실패: ... 이미 사용 중인 주소` 메시지가 출력됨.
- `docs\build-and-deployment.md:96` — WebView2 런타임 오류
- `YouTubeHomeTool\Program.cs:8` — Initialization code. Don't use any Avalonia, third-party APIs or any
- `YouTubeHomeTool\Program.cs:39` — Avalonia configuration, don't remove; also used by visual designer.
- `YouTubeHomeTool\Views\MainWindow.axaml.cs:40` — 페이지 로딩 중이거나 전환 중일 때 예외 안전 무시

## 6. 빌드 명령 및 배포 경로

- 솔루션: `YouTubeHomeTool.slnx`
- `YouTubeHomeTool\YouTubeHomeTool.csproj`:
  ```powershell
  dotnet build "YouTubeHomeTool\YouTubeHomeTool.csproj" -c Release
  ```

## 7. 다음 작업자에게

- 작업 전 기존 문서(0절)부터 읽는다.
- 인게임 동작을 확인하면 3·5절의 **미확인** 항목을 실제 내용으로 바꾼다.
- **2026-12-25 안정성 보강:**
  - `ArchiveReceiverServer`: `Start()`/`Stop()` 수명주기 락·예외 시 리소스 정리, `ListenLoopAsync` 리스너 스냅샷, `ContentLength64` 설정.
  - `ThumbnailDownloaderService`: `VideoId` 안전 문자 검증(경로 순회 차단) 및 `IDisposable` 구현.
  - `MainWindowViewModel` / `App.axaml.cs`: 종료 시 `vm.Dispose()` 연결, 수신 배치 DB 저장을 UI 스레드 밖으로 이동(`async void` 제거), `InitializeAsync` 오류 UI 스레드 마샬링, `ClearAllAsync`·`OpenFolder` 예외 방어 및 `Process` 해제.
  - `MainWindow.axaml.cs`: `OnDataGridDoubleTapped` URL 검증 및 예외 방어.
- **2026-12-26 최소 침습 풀코스 감사·보강:**
  - `ThumbnailDownloaderService`: Windows 예약 장치명(`CON`/`PRN`/`AUX`/`NUL`/`CONIN$`/`CONOUT$`/`COM1..9`/`LPT1..9`) 차단, HTTPS+YouTube/Google 썸네일 호스트 허용 목록 검증, `CancellationTokenSource`·`volatile _disposed` 취소 가드, 고유 `.tmp` 파일명으로 동시 저장 충돌 방지.
  - `ArchiveReceiverServer`: `Dispose()` `_lifecycleLock` 동기화, `HandleRequestAsync` `finally` 응답 종료 보장, POST 바디 크기 상한(10 MB, 413 응답).
  - `DatabaseService`: `null`/공백 `ItemType` 기본값(`"HomeFeed"`) 방어, `DwellTimeSeconds`/`LoopCount` `Math.Max` 병합으로 감소 덮어쓰기 방지, `long.TryParse` `InvariantCulture` 적용.
  - `MainWindowViewModel`: `OnLogReceived`/`OnServerStateChanged`/`ToggleServer` 종료 후 가드, 기존 항목 매칭 시 `item.Id > 0` 조건 및 `Math.Max` 병합, `AvgShortsDwellTime` `InvariantCulture`.
  - `MainWindow.axaml.cs`: `OnClosed`에서 `_isClosed` 가드 및 `NavigationCompleted` 구독 해제, `OnDataGridDoubleTapped` HTTPS 스킴 확인.
  - `ArchiveItem` / `ExportService` / `.gitignore` / `docs/README.md`: `VideoUrl` `Uri.EscapeDataString`, `InvariantCulture` 포맷, SQLite WAL/비밀키 패턴 추가, Avalonia `12.2.2` 표기 정합성 맞춤.
