using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using YouTubeHomeTool.Models;

namespace YouTubeHomeTool.Services
{
    public class ThumbnailDownloaderService
    {
        private static readonly HttpClient HttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(4)
        };

        private readonly SemaphoreSlim _throttle = new(4, 4);

        public async Task DownloadBatchAsync(IEnumerable<ArchiveItem> items)
        {
            var tasks = items.Select(DownloadThumbnailAsync);
            await Task.WhenAll(tasks);
        }

        public async Task DownloadThumbnailAsync(ArchiveItem item)
        {
            if (string.IsNullOrEmpty(item.VideoId))
                return;

            var fileName = $"{item.VideoId}.jpg";
            var savePath = Path.Combine(DatabaseService.ThumbnailsDir, fileName);

            if (File.Exists(savePath))
            {
                item.LocalThumbnailPath = savePath;
                return;
            }

            await _throttle.WaitAsync();
            try
            {
                // 고화질 썸네일 우선 시도 (maxresdefault -> hqdefault -> 전달받은 ThumbnailUrl)
                string[] candidateUrls =
                [
                    $"https://i.ytimg.com/vi/{item.VideoId}/maxresdefault.jpg",
                    item.ThumbnailUrl,
                    $"https://i.ytimg.com/vi/{item.VideoId}/hqdefault.jpg"
                ];

                foreach (var url in candidateUrls)
                {
                    if (string.IsNullOrEmpty(url)) continue;

                    try
                    {
                        using var response = await HttpClient.GetAsync(url);
                        if (response.IsSuccessStatusCode)
                        {
                            var bytes = await response.Content.ReadAsByteArrayAsync();
                            // 1KB 이하는 플레이스홀더 이미지일 확률이 높음
                            if (bytes.Length > 1024)
                            {
                                await File.WriteAllBytesAsync(savePath, bytes);
                                item.LocalThumbnailPath = savePath;
                                break;
                            }
                        }
                    }
                    catch
                    {
                        // 다음 후보 URL 시도
                    }
                }
            }
            finally
            {
                _throttle.Release();
            }
        }
    }
}
