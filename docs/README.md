# 📺 YouTubeHomeTool

> **YouTube Home, Watch & Shorts Auto Archiving Tool**  
> Avalonia 12.2.2 및 .NET 10 기반으로 개발된 고성능 유튜브 탐색·시청 데이터 자동 수집 및 분석 도구입니다.

---

## 📖 프로젝트 개요

**YouTubeHomeTool**은 사용자가 유튜브를 시청하거나 탐색하는 동안 노출되는 모든 추천 영상, 시청한 영상, 우측 연관 동영상, 그리고 쇼츠(Shorts)의 시청 체류시간과 루프 재생 횟수를 실시간으로 감지하여 로컬 SQLite 데이터베이스에 영구 보존하는 데스크톱 애플리케이션입니다.

- **앱 내장 브라우저(WebView2)**를 통해 유튜브를 탐색하기만 해도 별도 설정 없이 모든 영상이 즉시 아카이빙됩니다.
- **외부 브라우저(Chrome, Edge 등)**에서도 동봉된 Tampermonkey 유저스크립트를 통해 동일하게 실시간 데이터를 앱으로 전송받을 수 있습니다.
- 수집된 모든 데이터는 검색, 필터링, 정렬이 가능하며, **Excel(.xlsx)**, **TXT 종합 리포트**, **JSON** 포맷으로 원클릭 내보내기가 가능합니다.

---

## ⚡ 주요 특징

1. **4개 카테고리 전수 수집**
   - 📺 **홈 피드 (HomeFeed)**: 알고리즘이 메인 홈에 추천한 영상 목록
   - ▶ **시청 영상 (Watch)**: 실제로 클릭하여 재생한 동영상 정보 및 시청 시간
   - 🔗 **연관 추천 (Related)**: 시청 중 우측 사이드바에 노출되는 추천 영상 목록
   - ⚡ **쇼츠 (Shorts)**: 쇼츠 피드 영상 및 음원 메타데이터

2. **쇼츠 시청 체류시간 & 루프 재생 카운팅**
   - 쇼츠 영상별 실제 머문 체류시간(Dwell Time)을 초 단위로 정밀 측정
   - `<video>` 태그 이벤트 트래킹을 통해 쇼츠가 반복 재생된 루프 횟수(Loop Count) 자동 집계

3. **고속 SQLite 배치 저장 & 썸네일 멀티스레드 캐싱**
   - 수십~수백 개의 추천 피드 수신 시 단일 SQLite 트랜잭션으로 고속 배치 삽입 (`SaveItemsBatchAsync`)
   - 최대 4개 스레드 동시 다운로드 풀(`SemaphoreSlim`)을 활용해 HD 썸네일 로컬 캐싱

4. **강력한 데이터 내보내기 (Export)**
   - **Excel (.xlsx)**: MiniExcel 라이브러리를 활용한 고속 대용량 엑셀 저장
   - **TXT 리포트**: 총 수집 건수, 카테고리별 통계, 쇼츠 평균 시청 시간 요약이 포함된 텍스트 보고서
   - **JSON**: 원시 데이터 구조를 완벽히 유지한 백업 파일

---

## 🗂️ 문서 목차 (Documentation)

자세한 기술 명세와 사용 가이드는 아래 개별 문서를 참고하세요:

| 문서 | 설명 |
| :--- | :--- |
| 🏗️ [**아키텍처 명세서 (`architecture.md`)**](./architecture.md) | MVVM 패턴 구조, HTTP 수신 서버, 데이터베이스 스키마 및 수명 주기 시퀀스 다이어그램 |
| 💉 [**아카이버 주입 엔진 가이드 (`archiver-injection.md`)**](./archiver-injection.md) | `fetch` 인터셉트, DOM 딥 스캐너, 쇼츠 루프 감지 원리 및 Tampermonkey 연동 방법 |
| 🚀 [**빌드 및 배포 가이드 (`build-and-deployment.md`)**](./build-and-deployment.md) | .NET 10 SDK 요구사항, 단일 실행 파일(`.exe`) Publish 명령어 및 배포 파일 정리 |

---

## 🚀 빠른 시작

### 1. 실행 및 기본 사용 (내장 브라우저)
1. `YouTubeHomeTool.exe`를 실행합니다.
2. 좌측 상단이 `🟢 수신 대기 중 (포트 5210)` 상태인지 확인합니다.
3. 앱 상단의 **[내장 브라우저]** 탭에서 유튜브 홈을 둘러보거나 영상을 시청합니다.
4. **[아카이브 데이터]** 탭으로 전환하면 실시간으로 수집된 영상 목록과 통계를 확인할 수 있습니다.

### 2. 외부 브라우저(Chrome/Edge) 연동
1. 브라우저에 **Tampermonkey** 확장 프로그램을 설치합니다.
2. 프로젝트 내 [`YouTubeHomeTool/Tampermonkey/youtube-home-archiver.user.js`](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Tampermonkey/youtube-home-archiver.user.js) 스크립트를 Tampermonkey에 등록합니다.
3. 일반 브라우저로 유튜브를 서핑하면 백그라운드에서 실행 중인 `YouTubeHomeTool`로 데이터가 자동 전송됩니다.
