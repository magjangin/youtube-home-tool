# 🏗️ YouTubeHomeTool 시스템 아키텍처 명세서

본 문서는 **YouTubeHomeTool**의 컴포넌트 구조, 계층별 책임, 데이터 저장소 모델 및 실시간 데이터 수신 파이프라인의 수명 주기를 상세히 설명합니다.

---

## 🏛️ 전체 시스템 아키텍처

YouTubeHomeTool은 **Avalonia MVVM 패턴**을 기반으로 구축되었으며, 외부/내부 브라우저와 통신하기 위해 경량 로컬 HTTP 서버를 내장하고 있습니다.

```mermaid
flowchart TD
    subgraph DataCollection [데이터 수집 레이어]
        WB["내장 WebView2\n(NavigationCompleted 시 주입)"]
        TM["외부 브라우저\n(Tampermonkey UserScript)"]
    end

    subgraph CoreApp [YouTubeHomeTool 데스크톱 애플리케이션]
        subgraph Ingestion [수신 엔진]
            Server["ArchiveReceiverServer\n(HttpListener :5210)"]
        end

        subgraph Presentation [MVVM 프레젠테이션]
            VM["MainWindowViewModel\n(CommunityToolkit.Mvvm)"]
            View["MainWindow\n(Avalonia Fluent UI)"]
        end

        subgraph Persistence [영속성 & 백그라운드 서비스]
            DB["DatabaseService\n(Microsoft.Data.Sqlite)"]
            Thumb["ThumbnailDownloaderService\n(HttpClient + SemaphoreSlim)"]
            Export["ExportService\n(MiniExcel / JSON / TXT)"]
        end
    end

    subgraph Storage [로컬 파일 시스템]
        SQLiteFile[("%LOCALAPPDATA%/YouTubeHomeTool/archive.db")]
        ThumbDir[("%LOCALAPPDATA%/YouTubeHomeTool/thumbnails/*.jpg")]
        ExportDir[("~/Downloads/YouTube_Archives/")]
    end

    WB -- "POST /api/archive" --> Server
    TM -- "POST /api/archive" --> Server

    Server -- "ItemsReceived Event" --> VM
    VM -- "데이터 바인딩" --> View
    VM -- "SaveItemsBatchAsync" --> DB
    VM -- "DownloadBatchAsync" --> Thumb
    VM -- "내보내기 명령" --> Export

    DB --> SQLiteFile
    Thumb --> ThumbDir
    Export --> ExportDir
```

---

## 🧩 주요 컴포넌트 상세 역할

### 1. `ArchiveReceiverServer` ([ArchiveReceiverServer.cs](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Services/ArchiveReceiverServer.cs))
- **프로토콜**: `HttpListener` 기반 경량 HTTP 서버 (`http://127.0.0.1:5210/`)
- **CORS 설정**: 브라우저 확장 프로그램(Tampermonkey) 및 웹뷰의 `fetch()` 요청을 수용하기 위해 `Access-Control-Allow-Origin: *` 헤더 자동 첨부 및 `OPTIONS` 사전 요청(Preflight) 처리.
- **엔드포인트**:
  - `GET /api/status`: 서버 헬스체크 (`{ status: "ok", server: "YouTubeHomeTool" }`)
  - `POST /api/archive`: JSON 배열 또는 단일 객체 형태의 아카이브 데이터 수신 및 `ItemsReceived` 이벤트 발생.
- **비동기 처리**: `Task.Run(() => HandleRequestAsync(context))`를 통해 다수의 수집 요청을 넌블로킹(Non-blocking)으로 병렬 처리.

---

### 2. `DatabaseService` ([DatabaseService.cs](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Services/DatabaseService.cs))
- **스토리지 엔진**: `Microsoft.Data.Sqlite 10.0.12`
- **저장 위치**: `%LOCALAPPDATA%\YouTubeHomeTool\archive.db`
- **고속 트랜잭션 배치 처리 (`SaveItemsBatchAsync`)**:
  - 홈 피드나 연관 추천처럼 한 번에 수십 개 아이템이 들어올 때, SQLite 연결에서 `BeginTransaction()`을 생성하여 단일 트랜잭션으로 커밋.
  - 디스크 I/O 병목을 획기적으로 줄여 초당 수백 건의 아이템도 프레임 드랍 없이 저장.
- **중복 방지 및 스마트 업데이트**:
  - `VideoId` + `ItemType` 복합 키로 기존 레코드 존재 여부 조회.
  - 이미 저장된 `Shorts` 또는 `Watch` 아이템인 경우, 체류시간(`DwellTimeSeconds`) 또는 루프 횟수(`LoopCount`)가 이전 값보다 클 때만 `UPDATE` 수행.

#### 데이터베이스 DDL 스키마
```sql
CREATE TABLE IF NOT EXISTS ArchiveItems (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ItemType TEXT NOT NULL,                -- HomeFeed | Watch | Shorts | Related
    VideoId TEXT NOT NULL,                 -- YouTube 11자리 영상 ID
    Title TEXT,                            -- 영상 제목
    ChannelName TEXT,                      -- 채널명
    ChannelId TEXT,                        -- 채널 고유 ID / 핸들
    ThumbnailUrl TEXT,                     -- 원본 썸네일 URL
    LocalThumbnailPath TEXT,               -- 로컬 캐시 썸네일 경로
    AudioTitle TEXT,                       -- 쇼츠 사용 음원
    Hashtags TEXT,                         -- 제목 추출 해시태그 목록
    ExposureTimestamp TEXT NOT NULL,       -- 최초 수집/노출 일시 (ISO-8601)
    DwellTimeSeconds REAL DEFAULT 0,       -- 실제 시청 체류시간 (초)
    LoopCount INTEGER DEFAULT 0            -- 쇼츠 루프 반복 횟수
);

-- 고속 조회 및 중복 검증을 위한 인덱스
CREATE INDEX IF NOT EXISTS idx_archive_video_type ON ArchiveItems(VideoId, ItemType);
CREATE INDEX IF NOT EXISTS idx_archive_time ON ArchiveItems(ExposureTimestamp DESC);
```

---

### 3. `ThumbnailDownloaderService` ([ThumbnailDownloaderService.cs](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Services/ThumbnailDownloaderService.cs))
- **동시성 제어**: `SemaphoreSlim(4, 4)`를 적용하여 네트워크 부하 및 YouTube 이미지 서버 레이트 리밋 방지.
- **다단계 해상도 폴백 (Fallback Strategy)**:
  1. `maxresdefault.jpg` (최고화질 1080p급 썸네일)
  2. 스크립트가 수집한 원본 `ThumbnailUrl` (WebP 또는 파라미터 포함 URL)
  3. `hqdefault.jpg` (기본 고화질 480p 썸네일)
- **더미 이미지 필터링**: 다운로드된 이미지 바이트가 1024바이트(1KB) 이하인 경우(유튜브의 1x1 회색 플레이스홀더) 무시하고 다음 후보 URL 시도.
- **저장 위치**: `%LOCALAPPDATA%\YouTubeHomeTool\thumbnails\{VideoId}.jpg`

---

### 4. `ExportService` ([ExportService.cs](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Services/ExportService.cs))
- **MiniExcel 기반 고속 엑셀 생성 (`ExportToExcelAsync`)**:
  - 메모리 사용량이 극히 적은 스트리밍 방식으로 수만 건의 데이터를 수 초 내에 `.xlsx` 파일로 변환.
- **종합 텍스트 리포트 (`ExportToTxtAsync`)**:
  - 총 아카이브 건수, 홈 피드/시청/쇼츠/연관 추천별 집계 건수, 쇼츠 평균 시청 시간 통계 헤더 자동 계산.
  - 가독성 높은 구분선과 들여쓰기를 적용하여 텍스트 뷰어에서 바로 열람 가능.
- **JSON 원시 데이터 내보내기 (`ExportToJsonAsync`)**:
  - `JavaScriptEncoder.UnsafeRelaxedJsonEscaping` 옵션으로 한글 및 특수문자 왜곡 없이 직렬화.

---

### 5. `MainWindowViewModel` ([MainWindowViewModel.cs](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/ViewModels/MainWindowViewModel.cs))
- **UI 스레드 안전성**: 백그라운드 서버 스레드에서 데이터가 들어오면 `Dispatcher.UIThread.Post()`를 통해 Avalonia의 `ObservableCollection`에 동기화.
- **통계 자동 갱신**: 신규 수신 시 `TotalCount`, `HomeFeedCount`, `ShortsCount`, `WatchCount`, `RelatedCount` 및 쇼츠 평균 시청 시간(`AvgShortsDwellTime`) 실시간 재계산.
- **스마트 검색 및 필터**: 카테고리 콤보박스(전체/홈피드/쇼츠/시청/연관)와 검색어 텍스트박스(제목, 채널명, 해시태그, 영상ID)의 복합 필터링 즉각 반영.

---

## 🔄 데이터 흐름 시퀀스 다이어그램

```mermaid
sequenceDiagram
    autonumber
    participant Browser as YouTube 웹 (WebView2 / Tampermonkey)
    participant Server as ArchiveReceiverServer (:5210)
    participant VM as MainWindowViewModel
    participant DB as DatabaseService (SQLite)
    participant Thumb as ThumbnailDownloaderService

    Browser->>Server: POST /api/archive (JSON Payload)
    Server-->>Browser: HTTP 200 OK { result: "success" }
    Server->>VM: ItemsReceived(items) 이벤트 발화

    VM->>DB: SaveItemsBatchAsync(items)
    Note over DB: 중복 확인 후 INSERT 또는<br/>DwellTime/LoopCount 갱신 (단일 트랜잭션)
    DB-->>VM: newlyAdded 목록 반환

    opt 신규 아이템이 존재하는 경우
        VM->>VM: Dispatcher.UIThread.Post (컬렉션 및 통계 업데이트)
        VM->>Thumb: DownloadBatchAsync(newlyAdded)
        Thumb->>Thumb: 썸네일 다운로드 (최대 4개 동시 실행)
        Thumb-->>DB: LocalThumbnailPath 갱신
    end
```
