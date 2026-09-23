namespace YouTubeHomeTool.Services
{
    public static class ArchiverScriptHelper
    {
        public static string GetInjectionScript()
        {
            return @"
(function() {
    if (window.__yt_archiver_injected) return;
    window.__yt_archiver_injected = true;

    console.log('[YouTubeHomeTool] Hyper-Robust Universal Archiver Injected!');
    const API_ENDPOINT = 'http://127.0.0.1:5210/api/archive';
    const queue = [];
    const recordedIds = new Set();
    let isFlushing = false;

    async function sendToServer(items) {
        if (!items || items.length === 0) return;
        try {
            await fetch(API_ENDPOINT, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(items)
            });
        } catch (e) {
            queue.push(...items);
        }
    }

    setInterval(() => {
        if (queue.length > 0 && !isFlushing) {
            isFlushing = true;
            const itemsToSend = queue.splice(0, 50);
            sendToServer(itemsToSend).finally(() => { isFlushing = false; });
        }
    }, 2000);

    // ==========================================
    // 1. fetch 인터셉트 (재귀적 딥 스캐너 탑재)
    // ==========================================
    const originalFetch = window.fetch;
    window.fetch = async function(...args) {
        const response = await originalFetch.apply(this, args);
        try {
            const url = typeof args[0] === 'string' ? args[0] : (args[0] && args[0].url) || '';
            if (url.includes('/youtubei/v1/browse')) {
                const clone = response.clone();
                clone.json().then(parseBrowseFeedRecursive).catch(() => {});
            } else if (url.includes('/youtubei/v1/next')) {
                const clone = response.clone();
                clone.json().then(parseNextFeedRecursive).catch(() => {});
            } else if (url.includes('/youtubei/v1/reel/')) {
                const clone = response.clone();
                clone.json().then(parseReelFeed).catch(() => {});
            }
        } catch (e) {}
        return response;
    };

    // 홈 피드 재귀 탐색
    function parseBrowseFeedRecursive(json) {
        const items = [];
        function walk(node) {
            if (!node || typeof node !== 'object') return;

            const v = node.videoRenderer || node.richItemRenderer?.content?.videoRenderer;
            if (v && v.videoId) {
                const videoId = v.videoId;
                if (!recordedIds.has('HomeFeed_' + videoId)) {
                    recordedIds.add('HomeFeed_' + videoId);
                    const title = v.title?.runs?.map(r => r.text).join('') || v.title?.simpleText || '';
                    const channelName = v.ownerText?.runs?.[0]?.text || v.shortBylineText?.runs?.[0]?.text || '';
                    const channelId = v.ownerText?.runs?.[0]?.navigationEndpoint?.browseEndpoint?.browseId || '';
                    const thumbs = v.thumbnail?.thumbnails || [];
                    const thumbnailUrl = thumbs.length > 0 ? thumbs[thumbs.length - 1].url : ('https://i.ytimg.com/vi/' + videoId + '/maxresdefault.jpg');
                    const hashtags = (title.match(/#[^\s#]+/g) || []).join(' ');

                    items.push({
                        type: 'HomeFeed',
                        videoId,
                        title,
                        channelName,
                        channelId,
                        thumbnailUrl,
                        audioTitle: null,
                        hashtags: hashtags || null,
                        timestamp: new Date().toISOString(),
                        dwellTimeSeconds: 0,
                        loopCount: 0
                    });
                }
            } else if (node.lockupViewModel && node.lockupViewModel.contentId) {
                const l = node.lockupViewModel;
                const videoId = l.contentId;
                if (!recordedIds.has('HomeFeed_' + videoId)) {
                    recordedIds.add('HomeFeed_' + videoId);
                    const meta = l.metadata?.lockupMetadataViewModel;
                    const title = meta?.title?.content || '';
                    const channelName = meta?.metadata?.contentMetadataViewModel?.metadataRows?.[0]?.parts?.[0]?.text?.content || '';

                    items.push({
                        type: 'HomeFeed',
                        videoId,
                        title,
                        channelName,
                        channelId: '',
                        thumbnailUrl: 'https://i.ytimg.com/vi/' + videoId + '/maxresdefault.jpg',
                        audioTitle: null,
                        hashtags: (title.match(/#[^\s#]+/g) || []).join(' ') || null,
                        timestamp: new Date().toISOString(),
                        dwellTimeSeconds: 0,
                        loopCount: 0
                    });
                }
            }

            for (const key of Object.keys(node)) {
                if (key === 'trackingParams') continue;
                walk(node[key]);
            }
        }

        try { walk(json); } catch (e) {}
        if (items.length > 0) sendToServer(items);
    }

    // 연관 추천 재귀 탐색
    function parseNextFeedRecursive(json) {
        const items = [];
        const currentWatch = getWatchIdFromUrl();

        function walk(node) {
            if (!node || typeof node !== 'object') return;

            const c = node.compactVideoRenderer;
            if (c && c.videoId) {
                const videoId = c.videoId;
                if (videoId !== currentWatch && !recordedIds.has('Related_' + videoId)) {
                    recordedIds.add('Related_' + videoId);
                    const title = c.title?.runs?.map(r => r.text).join('') || c.title?.simpleText || '';
                    const channelName = c.shortBylineText?.runs?.[0]?.text || '';
                    const channelId = c.shortBylineText?.runs?.[0]?.navigationEndpoint?.browseEndpoint?.browseId || '';
                    const thumbs = c.thumbnail?.thumbnails || [];
                    const thumbnailUrl = thumbs.length > 0 ? thumbs[thumbs.length - 1].url : ('https://i.ytimg.com/vi/' + videoId + '/maxresdefault.jpg');
                    const hashtags = (title.match(/#[^\s#]+/g) || []).join(' ');

                    items.push({
                        type: 'Related',
                        videoId,
                        title,
                        channelName,
                        channelId,
                        thumbnailUrl,
                        audioTitle: null,
                        hashtags: hashtags || null,
                        timestamp: new Date().toISOString(),
                        dwellTimeSeconds: 0,
                        loopCount: 0
                    });
                }
            } else if (node.lockupViewModel && node.lockupViewModel.contentId) {
                const l = node.lockupViewModel;
                const videoId = l.contentId;
                if (videoId !== currentWatch && !recordedIds.has('Related_' + videoId)) {
                    recordedIds.add('Related_' + videoId);
                    const meta = l.metadata?.lockupMetadataViewModel;
                    const title = meta?.title?.content || '';
                    const channelName = meta?.metadata?.contentMetadataViewModel?.metadataRows?.[0]?.parts?.[0]?.text?.content || '';

                    items.push({
                        type: 'Related',
                        videoId,
                        title,
                        channelName,
                        channelId: '',
                        thumbnailUrl: 'https://i.ytimg.com/vi/' + videoId + '/maxresdefault.jpg',
                        audioTitle: null,
                        hashtags: (title.match(/#[^\s#]+/g) || []).join(' ') || null,
                        timestamp: new Date().toISOString(),
                        dwellTimeSeconds: 0,
                        loopCount: 0
                    });
                }
            }

            for (const key of Object.keys(node)) {
                if (key === 'playerResponse' || key === 'trackingParams') continue;
                walk(node[key]);
            }
        }

        try { walk(json); } catch (e) {}
        if (items.length > 0) sendToServer(items);
    }

    // 쇼츠 메타데이터 캐시
    const shortsMetadataCache = new Map();
    function parseReelFeed(json) {
        try {
            const entries = json?.entries || [];
            entries.forEach(entry => {
                const watch = entry?.command?.reelWatchEndpoint;
                const videoId = watch?.videoId;
                if (!videoId) return;

                const overlay = watch?.overlay?.reelPlayerOverlayRenderer;
                const header = overlay?.reelPlayerHeaderSupportedRenderers?.reelPlayerHeaderRenderer;
                const title = header?.reelTitleText?.runs?.map(r => r.text).join('') || '';
                const channelName = header?.channelTitleText?.runs?.[0]?.text || '';
                const musicTitle = header?.songTitle?.runs?.map(r => r.text).join('') || '';
                const thumbs = watch?.thumbnail?.thumbnails || [];
                const thumbnailUrl = thumbs.length > 0 ? thumbs[thumbs.length - 1].url : ('https://i.ytimg.com/vi/' + videoId + '/maxresdefault.jpg');

                shortsMetadataCache.set(videoId, {
                    title,
                    channelName,
                    audioTitle: musicTitle || null,
                    thumbnailUrl,
                    hashtags: (title.match(/#[^\s#]+/g) || []).join(' ') || null
                });
            });
        } catch (e) {}
    }

    // ==========================================
    // 2. 쇼츠 시청 체류시간
    // ==========================================
    let currentShortId = null;
    let shortStartTime = 0;
    let loopCount = 0;
    let lastVideoTime = 0;
    let videoAttachInterval = null;

    function getShortIdFromUrl() {
        const match = window.location.pathname.match(/\/shorts\/([a-zA-Z0-9_-]+)/);
        return match ? match[1] : null;
    }

    function flushCurrentShort() {
        if (!currentShortId || shortStartTime === 0) return;
        const dwellSeconds = (Date.now() - shortStartTime) / 1000;
        if (dwellSeconds >= 0.8) {
            const meta = shortsMetadataCache.get(currentShortId) || {};
            const domTitle = document.querySelector('h2.title, yt-formatted-string.title')?.textContent?.trim();
            const domChannel = document.querySelector('#channel-name a, yt-formatted-string.ytd-channel-name')?.textContent?.trim();

            const title = meta.title || domTitle || ('Shorts ' + currentShortId);
            const channelName = meta.channelName || domChannel || 'YouTube Creator';

            const item = {
                type: 'Shorts',
                videoId: currentShortId,
                title: title,
                channelName: channelName,
                channelId: '',
                thumbnailUrl: meta.thumbnailUrl || ('https://i.ytimg.com/vi/' + currentShortId + '/maxresdefault.jpg'),
                audioTitle: meta.audioTitle || null,
                hashtags: meta.hashtags || ((title.match(/#[^\s#]+/g) || []).join(' ') || null),
                timestamp: new Date().toISOString(),
                dwellTimeSeconds: dwellSeconds,
                loopCount: loopCount
            };
            sendToServer([item]);
        }
        currentShortId = null;
        shortStartTime = 0;
        loopCount = 0;
        lastVideoTime = 0;
    }

    // ==========================================
    // 3. 일반 시청 (Watch) 감지 & 체류시간
    // ==========================================
    let currentWatchId = null;
    let watchStartTime = 0;

    function getWatchIdFromUrl() {
        if (!window.location.pathname.startsWith('/watch')) return null;
        const params = new URLSearchParams(window.location.search);
        return params.get('v');
    }

    function flushCurrentWatch() {
        if (!currentWatchId || watchStartTime === 0) return;
        const dwellSeconds = (Date.now() - watchStartTime) / 1000;
        if (dwellSeconds >= 1.0) {
            const titleEl = document.querySelector('h1.ytd-watch-metadata yt-formatted-string, #title h1 yt-formatted-string, h1.title');
            const title = titleEl?.textContent?.trim() || document.title.replace(/ - YouTube$/, '').trim() || ('Video ' + currentWatchId);
            const channelEl = document.querySelector('#owner #channel-name a, ytd-channel-name a');
            const channelName = channelEl?.textContent?.trim() || '';
            const channelId = channelEl?.getAttribute('href')?.replace(/^\//, '') || '';
            const hashtags = (title.match(/#[^\s#]+/g) || []).join(' ');

            const item = {
                type: 'Watch',
                videoId: currentWatchId,
                title: title,
                channelName: channelName,
                channelId: channelId,
                thumbnailUrl: 'https://i.ytimg.com/vi/' + currentWatchId + '/maxresdefault.jpg',
                audioTitle: null,
                hashtags: hashtags || null,
                timestamp: new Date().toISOString(),
                dwellTimeSeconds: dwellSeconds,
                loopCount: 0
            };
            sendToServer([item]);
        }
        currentWatchId = null;
        watchStartTime = 0;
    }

    function recordCurrentWatchInitial() {
        const watchId = getWatchIdFromUrl();
        if (!watchId) return;

        currentWatchId = watchId;
        watchStartTime = Date.now();

        setTimeout(() => {
            if (currentWatchId !== watchId) return;
            const titleEl = document.querySelector('h1.ytd-watch-metadata yt-formatted-string, #title h1 yt-formatted-string, h1.title');
            const title = titleEl?.textContent?.trim() || document.title.replace(/ - YouTube$/, '').trim() || ('Video ' + watchId);
            const channelEl = document.querySelector('#owner #channel-name a, ytd-channel-name a');
            const channelName = channelEl?.textContent?.trim() || '';
            const channelId = channelEl?.getAttribute('href')?.replace(/^\//, '') || '';
            const hashtags = (title.match(/#[^\s#]+/g) || []).join(' ');

            const item = {
                type: 'Watch',
                videoId: watchId,
                title: title,
                channelName: channelName,
                channelId: channelId,
                thumbnailUrl: 'https://i.ytimg.com/vi/' + watchId + '/maxresdefault.jpg',
                audioTitle: null,
                hashtags: hashtags || null,
                timestamp: new Date().toISOString(),
                dwellTimeSeconds: 0,
                loopCount: 0
            };
            sendToServer([item]);
        }, 1000);
    }

    // ==========================================
    // 4. 고성능 DOM 추출 스캐너 (우측 사이드바 전수 조사)
    // ==========================================
    function scanVisibleElements() {
        const items = [];
        const watchId = getWatchIdFromUrl();

        // [A] 우측 연관 추천 (Watch 화면)
        const secondary = document.querySelector('#secondary, #related, ytd-watch-next-secondary-results-renderer');
        if (secondary) {
            // 사이드바 내부의 모든 비디오 링크 검색
            const links = secondary.querySelectorAll('a[href*=""watch?v=""]');
            links.forEach(a => {
                const href = a.getAttribute('href') || '';
                const match = href.match(/[?&]v=([a-zA-Z0-9_-]{11})/);
                if (!match) return;

                const vId = match[1];
                if (vId === watchId || recordedIds.has('Related_' + vId)) return;

                // 부모 래퍼에서 제목 및 채널 정보 탐색
                const card = a.closest('ytd-compact-video-renderer, yt-lockup-view-model, ytd-video-renderer, div.style-scope.ytd-watch-next-secondary-results-renderer') || a.parentElement;
                if (!card) return;

                const titleEl = card.querySelector('#video-title, .yt-core-attributed-string, h3, a#video-title') || a;
                let title = (titleEl?.getAttribute('title') || titleEl?.textContent || '').trim();
                title = title.replace(/\s+/g, ' ');

                // 텍스트 길이가 너무 짧으면(예: '재생', 시간 등) 유효한 제목이 아님
                if (!title || title.length < 2 || title === 'Play' || title === 'Mix' || title === '재생') return;

                recordedIds.add('Related_' + vId);

                const chEl = card.querySelector('#channel-name a, ytd-channel-name a, #text.ytd-channel-name, .yt-core-attributed-string--link-inherit-color, [class*=""channel""]');
                const channelName = (chEl?.textContent || '').trim();
                const channelId = chEl?.getAttribute('href')?.replace(/^\//, '') || '';
                const hashtags = (title.match(/#[^\s#]+/g) || []).join(' ');

                items.push({
                    type: 'Related',
                    videoId: vId,
                    title: title,
                    channelName: channelName,
                    channelId: channelId,
                    thumbnailUrl: 'https://i.ytimg.com/vi/' + vId + '/maxresdefault.jpg',
                    audioTitle: null,
                    hashtags: hashtags || null,
                    timestamp: new Date().toISOString(),
                    dwellTimeSeconds: 0,
                    loopCount: 0
                });
            });
        }

        // [B] 홈 피드 화면 비디오 전수 조사
        const homeVideos = document.querySelectorAll('ytd-rich-item-renderer, ytd-video-renderer, yt-lockup-view-model');
        homeVideos.forEach(el => {
            const link = el.querySelector('a#thumbnail, a#video-title-link, a[href*=""/watch?v=""]');
            const href = link?.getAttribute('href') || '';
            const match = href.match(/[?&]v=([a-zA-Z0-9_-]{11})/);
            if (!match) return;

            const vId = match[1];
            if (recordedIds.has('HomeFeed_' + vId)) return;

            const titleEl = el.querySelector('#video-title, #video-title-link, .yt-core-attributed-string, h3');
            const title = (titleEl?.getAttribute('title') || titleEl?.textContent || '').trim();
            if (!title || title.length < 2) return;

            recordedIds.add('HomeFeed_' + vId);

            const chEl = el.querySelector('#channel-name a, ytd-channel-name a, #text.ytd-channel-name, [class*=""channel""]');
            const channelName = (chEl?.textContent || '').trim();
            const channelId = chEl?.getAttribute('href')?.replace(/^\//, '') || '';
            const hashtags = (title.match(/#[^\s#]+/g) || []).join(' ');

            items.push({
                type: 'HomeFeed',
                videoId: vId,
                title: title,
                channelName: channelName,
                channelId: channelId,
                thumbnailUrl: 'https://i.ytimg.com/vi/' + vId + '/maxresdefault.jpg',
                audioTitle: null,
                hashtags: hashtags || null,
                timestamp: new Date().toISOString(),
                dwellTimeSeconds: 0,
                loopCount: 0
            });
        });

        if (items.length > 0) {
            console.log('[YouTubeHomeTool] Scanned & sending ' + items.length + ' new items!');
            sendToServer(items);
        }
    }

    // ==========================================
    // 5. 네비게이션 & 타이머
    // ==========================================
    function handleNavigation() {
        const newShortId = getShortIdFromUrl();
        if (newShortId !== currentShortId) {
            flushCurrentShort();
            if (newShortId) {
                currentShortId = newShortId;
                shortStartTime = Date.now();
                loopCount = 0;
                lastVideoTime = 0;
                attachVideoListeners();
            }
        }

        const newWatchId = getWatchIdFromUrl();
        if (newWatchId !== currentWatchId) {
            flushCurrentWatch();
            if (newWatchId) {
                recordCurrentWatchInitial();
            }
        }

        setTimeout(scanVisibleElements, 800);
        setTimeout(scanVisibleElements, 2000);
        setTimeout(scanVisibleElements, 4000);
    }

    function attachVideoListeners() {
        if (videoAttachInterval) clearInterval(videoAttachInterval);
        videoAttachInterval = setInterval(() => {
            const videos = Array.from(document.querySelectorAll('ytd-reel-video-renderer[is-active] video, video'));
            const activeVideo = videos.find(v => !v.paused && v.duration > 0) || videos[0];
            if (activeVideo && !activeVideo.__archiverAttached) {
                activeVideo.__archiverAttached = true;
                activeVideo.addEventListener('ended', () => { loopCount++; });
                activeVideo.addEventListener('timeupdate', () => {
                    if (lastVideoTime > 1.5 && activeVideo.currentTime < 0.5) { loopCount++; }
                    lastVideoTime = activeVideo.currentTime;
                });
            }
        }, 500);
    }

    ['yt-navigate-finish', 'popstate'].forEach(evt => {
        window.addEventListener(evt, handleNavigation);
    });
    window.addEventListener('beforeunload', () => {
        flushCurrentShort();
        flushCurrentWatch();
    });

    // 2.5초 주기 지속 스캐너 (새로 스크롤되거나 나타나는 연관 추천 실시간 수집)
    setInterval(scanVisibleElements, 2500);

    handleNavigation();
})();
";
        }

        public static string GetUserScriptContent()
        {
            return @"// ==UserScript==
// @name         YouTube Home, Watch & Shorts Auto Archiver
// @namespace    https://github.com/hwayoungwang/youtube-home-tool
// @version      1.3.0
// @description  유튜브 홈 피드 추천, 시청 영상, 우측 연관 추천 및 쇼츠 체류시간/루프를 로컬 Avalonia 앱으로 실시간 전송합니다.
// @author       화영왕 (Hwa-young-wang)
// @match        https://www.youtube.com/*
// @grant        unsafeWindow
// @grant        GM_xmlhttpRequest
// @connect      127.0.0.1
// @connect      localhost
// @run-at       document-start
// ==/UserScript==
" + GetInjectionScript();
        }
    }
}
