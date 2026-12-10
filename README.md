# 📺 YouTubeHomeTool

<div align="center">

![Platform](https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=for-the-badge&logo=windows)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet)
![Avalonia](https://img.shields.io/badge/Avalonia-12.2.1-8E44AD?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-10.0.12-003B57?style=for-the-badge&logo=sqlite)
![License](https://img.shields.io/badge/License-MIT-green?style=for-the-badge)

**유튜브 홈 추천 피드, 시청 영상, 우측 연관 추천 및 쇼츠 시청 체류시간/루프를 실시간으로 자동 수집하고 분석하는 올인원 데스크톱 아카이버**

[📖 전체 상세 문서](./docs/README.md) • [🏗️ 아키텍처](./docs/architecture.md) • [💉 수집 엔진 & 유저스크립트](./docs/archiver-injection.md) • [🚀 빌드 & 배포](./docs/build-and-deployment.md)

</div>

---

## 💡 프로젝트 소개

**YouTubeHomeTool**은 유튜브를 둘러보거나 영상을 시청하는 모든 순간을 데이터베이스에 영구 보존하는 고성능 아카이빙 솔루션입니다.

웹 브라우저의 내부 API 통신(`window.fetch`) 인터셉트 기술과 지연 렌더링 요소를 전수 포착하는 고속 DOM 스캐너를 통해, 사용자의 유튜브 추천 알고리즘 변화, 시청 습관, 쇼츠 반복 시청 패턴을 정량적으로 추적하고 다양한 형식으로 내보낼 수 있습니다.

---

## ✨ 핵심 기능

- 🔍 **4개 카테고리 전수 실시간 수집**
  - 📺 **홈 피드 (HomeFeed)**: 알고리즘이 메인 페이지에 추천한 영상 전체
  - ▶ **시청 영상 (Watch)**: 실제로 클릭하여 감상한 비디오 정보 및 체류시간
  - 🔗 **연관 추천 (Related)**: 재생 화면 우측 사이드바에 노출된 추천 영상
  - ⚡ **쇼츠 (Shorts)**: 세로형 숏폼 피드 영상, 제목, 배경 음원 메타데이터
- ⏱️ **쇼츠 체류시간 & 루프 재생 카운팅**
  - 쇼츠별 실제 화면에 머문 시청 시간(초) 정밀 측정 (0.8초 미만 스크롤 튕김 필터링)
  - `<video>` 태그의 재생 완료 및 타임라인 되감김을 추적하여 반복 재생(루프) 횟수 자동 카운트
- 🚀 **고속 SQLite 트랜잭션 & 썸네일 캐싱**
  - 대량 피드 수신 시 단일 트랜잭션 배치 처리(`SaveItemsBatchAsync`)로 끊김 없는 UI 유지
  - 멀티스레드 비동기 다운로더(`SemaphoreSlim`)로 고화질(`maxresdefault`) 썸네일 로컬 캐싱
- 📊 **원클릭 데이터 내보내기 (Export)**
  - **Excel (`.xlsx`)**: MiniExcel 기반의 고속 대용량 엑셀 파일 생성
  - **TXT 종합 리포트**: 총 수집 건수, 카테고리별 통계, 쇼츠 평균 시청 시간이 포함된 서식 리포트
  - **JSON**: 원시 데이터 구조를 완벽하게 유지한 백업 파일
- 🌐 **내장 브라우저 & 외부 브라우저(Tampermonkey) 이중 지원**
  - 앱 내부의 **WebView2 브라우저**에서 유튜브를 탐색하면 별도 설정 없이 즉시 자동 수집
  - Chrome, Edge 등 외부 브라우저에서도 전용 **Tampermonkey 유저스크립트**를 통해 로컬 앱으로 실시간 동기화

---

## 🏛️ 시스템 아키텍처 개요

```mermaid
flowchart LR
    subgraph Capture [수집 계층]
        direction TB
        WebView["내장 WebView2"]
        UserScript["Tampermonkey\n(외부 브라우저)"]
    end

    subgraph DesktopApp [YouTubeHomeTool 데스크톱 앱]
        Server["로컬 HTTP 수신 서버\n(HttpListener :5210)"]
        VM["MainWindowViewModel\n(실시간 통계 & 필터링)"]
        DB["DatabaseService\n(SQLite 트랜잭션)"]
        Thumb["ThumbnailDownloader\n(비동기 풀)"]
        Export["ExportService\n(Excel/TXT/JSON)"]
    end

    WebView -- "POST /api/archive" --> Server
    UserScript -- "POST /api/archive" --> Server
    Server --> VM
    VM --> DB
    VM --> Thumb
    VM --> Export
```

> 아키텍처 세부 명세 및 시퀀스 다이어그램은 [**`docs/architecture.md`**](./docs/architecture.md)를 참고하세요.

---

## 🚀 빠른 시작 (Quick Start)

### 1. 앱 실행
- `publish/YouTubeHomeTool.exe`를 실행합니다.
- 상단 상태바에 `🟢 수신 대기 중 (포트 5210)`이 표시되는지 확인합니다.

### 2. 유튜브 탐색 & 자동 아카이빙
- **방법 A (내장 브라우저)**: 앱 상단의 **[내장 브라우저]** 탭에서 로그인 후 평소처럼 유튜브를 이용합니다.
- **방법 B (외부 브라우저)**:
  1. Chrome 또는 Edge 브라우저에 **Tampermonkey** 확장 프로그램을 설치합니다.
  2. [`YouTubeHomeTool/Tampermonkey/youtube-home-archiver.user.js`](./YouTubeHomeTool/Tampermonkey/youtube-home-archiver.user.js) 내용을 유저스크립트로 등록합니다.
  3. 일반 브라우저로 유튜브를 이용하면 앱으로 데이터가 실시간 전송됩니다.

### 3. 데이터 확인 및 내보내기
- **[아카이브 데이터]** 탭에서 수집된 영상 목록, 썸네일, 시청 시간, 루프 횟수를 확인합니다.
- 상단의 카테고리 필터(홈 피드/쇼츠/시청 영상/연관 추천) 및 검색창을 통해 원하는 영상을 빠르게 탐색합니다.
- **[엑셀 저장]**, **[TXT 리포트 저장]**, **[JSON 저장]** 버튼을 눌러 원하는 형식으로 데이터를 내보냅니다.

---

## 🗂️ 상세 기술 문서 (Documentation)

| 문서 | 설명 |
| :--- | :--- |
| 📖 [**문서 목차 허브 (`docs/README.md`)**](./docs/README.md) | 전체 프로젝트 문서 구조 및 개요 |
| 🏗️ [**아키텍처 명세서 (`docs/architecture.md`)**](./docs/architecture.md) | 계층별 역할, SQLite DDL 스키마 및 데이터 흐름 시퀀스 다이어그램 |
| 💉 [**수집 주입 엔진 가이드 (`docs/archiver-injection.md`)**](./docs/archiver-injection.md) | `fetch` 인터셉트 딥 스캐너, 쇼츠 루프 카운팅 알고리즘 & 유저스크립트 설정 |
| 🚀 [**빌드 및 배포 가이드 (`docs/build-and-deployment.md`)**](./docs/build-and-deployment.md) | .NET 10 SDK 요구 사양, Single-File `.exe` Publish 명령어 및 배포 가이드 |

---

## 📁 프로젝트 디렉터리 구조

```text
youtube-home-tool/
├── docs/                               # 목적별 상세 기술 문서
│   ├── README.md                       # 문서 인덱스 목차 허브
│   ├── architecture.md                 # 아키텍처 및 데이터 흐름 다이어그램
│   ├── archiver-injection.md           # 수집 엔진 및 쇼츠 체류시간 알고리즘
│   └── build-and-deployment.md         # 빌드 및 단일 파일 배포 가이드
├── YouTubeHomeTool/                    # C# Avalonia 데스크톱 프로젝트
│   ├── Assets/                         # 앱 아이콘 및 리소스
│   ├── Models/                         # ArchiveItem 데이터 모델
│   ├── Services/                       # 서버, DB, 썸네일, 내보내기, 스크립트 서비스
│   │   ├── ArchiveReceiverServer.cs    # 로컬 HTTP 수신 서버 (5210 포트)
│   │   ├── ArchiverScriptHelper.cs     # 주입용 딥 스캐너 스크립트 생성기
│   │   ├── DatabaseService.cs          # SQLite 고속 트랜잭션 배치 스토리지
│   │   ├── ExportService.cs            # Excel / TXT / JSON 내보내기
│   │   └── ThumbnailDownloaderService.cs # 멀티스레드 썸네일 다운로더
│   ├── Tampermonkey/                   # 브라우저 확장용 유저스크립트
│   │   └── youtube-home-archiver.user.js
│   ├── ViewModels/                     # MainWindowViewModel (MVVM 로직)
│   ├── Views/                          # MainWindow.axaml (Fluent UI 뷰)
│   ├── App.axaml                       # 앱 스타일 및 FluentTheme
│   ├── Program.cs                      # 앱 진입점
│   └── YouTubeHomeTool.csproj          # .NET 10 프로젝트 설정
├── .gitignore                          # 빌드/바이너리/임시 파일 제외
├── README.md                           # 깃허브 메인 리드미
└── YouTubeHomeTool.slnx                # 솔루션 파일
```

---

## 📜 라이선스 (License)

본 프로젝트는 MIT 라이선스에 따라 자유롭게 사용 및 수정할 수 있습니다.
