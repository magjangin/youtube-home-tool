# 💉 YouTube 아카이버 주입 엔진 가이드

본 문서는 **YouTubeHomeTool**의 핵심 데이터 수집 엔진인 인젝션 스크립트([ArchiverScriptHelper.cs](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Services/ArchiverScriptHelper.cs)) 및 Tampermonkey 유저스크립트([youtube-home-archiver.user.js](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Tampermonkey/youtube-home-archiver.user.js))의 수집 원리와 동작 방식을 상세히 다룹니다.

---

## 🎯 수집 엔진 개요

유튜브 웹 애플리케이션은 방대한 SPA(Single Page Application) 구조로 동작하며, 사용자 인터랙션에 따라 동적으로 DOM을 변경하고 백그라운드에서 Innertube API를 비동기 호출합니다.  
본 도구의 아카이버 스크립트는 **"네트워크 인터셉트"**와 **"DOM 딥 스캐닝"**을 결합한 하이브리드 방식으로 설계되어 단 하나의 추천 영상도 누락 없이 포착합니다.

---

## 🔬 5대 핵심 수집 메커니즘

### 1. `window.fetch` 인터셉트 & 재귀적 JSON 스캐너
유튜브 클라이언트가 서버와 통신하는 `window.fetch`를 원숭이 패치(Monkey Patch)하여 응답 스트림을 복제(`response.clone()`)한 뒤 백그라운드에서 분석합니다.

- **`/youtubei/v1/browse` (홈 피드 분석)**:
  - `parseBrowseFeedRecursive` 함수가 JSON 트리 전체를 재귀적으로 탐색(`walk(node)`).
  - 기존의 `videoRenderer`와 최신 유튜브 UI의 `lockupViewModel` 구조를 모두 지원.
  - 영상 ID(`videoId`), 제목, 채널명, 채널 ID, 썸네일 URL, 제목 내 해시태그(`#tag`)를 자동 추출.
- **`/youtubei/v1/next` (우측 연관 추천 분석)**:
  - `parseNextFeedRecursive`를 통해 현재 시청 중인 영상을 제외한 우측 추천(`compactVideoRenderer` 및 `lockupViewModel`)을 전수 수집.
- **`/youtubei/v1/reel/` (쇼츠 메타데이터 캐싱)**:
  - 다음 쇼츠 영상이 버퍼링될 때 전송되는 `reelWatchEndpoint`로부터 쇼츠 제목, 채널명, **배경 음원(`songTitle`)**, 썸네일을 사전 캐시에 등록.

```javascript
// fetch 인터셉트 핵심 패턴
const originalFetch = window.fetch;
window.fetch = async function(...args) {
    const response = await originalFetch.apply(this, args);
    try {
        const url = typeof args[0] === 'string' ? args[0] : (args[0] && args[0].url) || '';
        if (url.includes('/youtubei/v1/browse')) {
            response.clone().json().then(parseBrowseFeedRecursive).catch(() => {});
        } else if (url.includes('/youtubei/v1/next')) {
            response.clone().json().then(parseNextFeedRecursive).catch(() => {});
        } else if (url.includes('/youtubei/v1/reel/')) {
            response.clone().json().then(parseReelFeed).catch(() => {});
        }
    } catch (e) {}
    return response;
};
```

---

### 2. 쇼츠(Shorts) 체류시간 & 루프 재생 알고리즘
쇼츠는 일반 영상과 달리 1회 재생 후 끝나지 않고 무한 반복되는 특성이 있습니다. 이를 정밀하게 측정하기 위한 로직이 내장되어 있습니다.

- **URL 네비게이션 감지**: `/shorts/{videoId}` 패턴 매칭으로 현재 쇼츠 ID 추출.
- **`<video>` 태그 추적**:
  - `ended` 이벤트 발생 시 `loopCount++`
  - 쇼츠가 끝나지 않고 루프 지점으로 되돌아갈 때를 대비하여 `timeupdate` 이벤트에서 `lastVideoTime > 1.5 && activeVideo.currentTime < 0.5`인 경우에도 루프 카운트 증가.
- **체류시간 플러시 (`flushCurrentShort`)**:
  - 다음 쇼츠로 스와이프하거나 페이지를 벗어날 때 머문 시간 계산:  
    `dwellSeconds = (Date.now() - shortStartTime) / 1000`
  - **오차 필터링**: 실수로 스크롤을 튕긴 경우(0.8초 미만)는 기록에서 제외.
  - 사전 캐시된 음원 정보와 결합하여 로컬 서버로 즉시 전송.

---

### 3. 일반 시청(Watch) 체류시간 측정
- `/watch?v={videoId}` 진입 시 초기 메타데이터를 1초 지연 후 수집(DOM 렌더링 완료 대기).
- 다른 영상으로 이동하거나 탭을 닫을 때(`beforeunload`) 총 체류시간을 계산하여 데이터베이스의 기존 레코드에 갱신.

---

### 4. 고성능 DOM 추출 스캐너 (우측 사이드바 전수 조사)
네트워크 응답으로 오지 않고 클라이언트 캐시 또는 스크롤 다운을 통해 지연 로딩(Lazy Loading)되는 요소를 잡기 위해 주기적 DOM 스캐너가 동작합니다.

- **대상 영역**:
  - `#secondary, #related, ytd-watch-next-secondary-results-renderer` (우측 사이드바)
  - `ytd-rich-item-renderer, ytd-video-renderer, yt-lockup-view-model` (홈 그리드)
- **주기적 스캔**: 2.5초 주기(`setInterval`) 및 페이지 전환 직후 800ms, 2000ms, 4000ms에 집중 스캔 수행.
- **중복 방지 메모리 셋**: `recordedIds = new Set()`을 유지하여 이미 수신 처리된 `HomeFeed_{id}` 또는 `Related_{id}`는 중복 전송하지 않음.

---

### 5. 큐잉 및 재전송 안전망 (Robust Transmission)
- 네트워크 단절이나 로컬 서버의 일시적 지연에 대비해 `queue` 배열에 미전송 아이템 적재.
- 2초 주기 타임아웃을 통해 최대 50개씩 청크 단위로 묶어서 `POST http://127.0.0.1:5210/api/archive`로 전송.

---

## 🛠️ 외부 브라우저(Tampermonkey) 연동 설정

크롬, 엣지, 파이어폭스 등 일반 웹 브라우저에서 사용하려면 다음 순서로 설정합니다:

1. 브라우저 확장 스토어에서 **Tampermonkey** 설치.
2. 새 스크립트 추가를 누르고 [`YouTubeHomeTool/Tampermonkey/youtube-home-archiver.user.js`](file:///h:/source/repos/youtube%20home%20tool/YouTubeHomeTool/Tampermonkey/youtube-home-archiver.user.js) 파일의 전체 내용을 붙여넣기.
3. 스크립트 헤더 설정 확인:
   ```javascript
   // ==UserScript==
   // @name         YouTube Home, Watch & Shorts Auto Archiver
   // @match        https://www.youtube.com/*
   // @grant        unsafeWindow
   // @grant        GM_xmlhttpRequest
   // @connect      127.0.0.1
   // @connect      localhost
   // @run-at       document-start
   // ==/UserScript==
   ```
4. `YouTubeHomeTool` 데스크톱 앱을 실행해 둔 상태에서 브라우저로 유튜브를 시청하면 모든 데이터가 실시간으로 수집됩니다.
