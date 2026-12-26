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
    public class ThumbnailDownloaderService : IDisposable
    {
        private static readonly HttpClient HttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(4)
        };

        private readonly SemaphoreSlim _throttle = new(4, 4);
        private bool _disposed;

        private static bool IsSafeVideoId(string videoId)
        {
            if (string.IsNullOrWhiteSpace(videoId) || videoId.Length > 64)
                return false;

            foreach (var ch in videoId)
            {
                if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_'))
                    return false;
            }
            return true;
        }

        public async Task DownloadBatchAsync(IEnumerable<ArchiveItem> items)
        {
            var tasks = items.Select(DownloadThumbnailAsync);
            await Task.WhenAll(tasks);
        }

        public async Task DownloadThumbnailAsync(ArchiveItem item)
        {
            if (_disposed || !IsSafeVideoId(item.VideoId))
                return;

            var fileName = $"{item.VideoId}.jpg";
            var savePath = Path.Combine(DatabaseService.ThumbnailsDir, fileName);

            if (File.Exists(savePath))
            {
                item.LocalThumbnailPath = savePath;
                return;
            }

            try
            {
                await _throttle.WaitAsync();
            }
            catch (ObjectDisposedException)
            {
                return;
            }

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
                                var tempPath = savePath + ".tmp";
                                try
                                {
                                    await File.WriteAllBytesAsync(tempPath, bytes);
                                    File.Move(tempPath, savePath, overwrite: true);
                                    item.LocalThumbnailPath = savePath;
                                    break;
                                }
                                finally
                                {
                                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                                }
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
                try
                {
                    if (!_disposed)
                        _throttle.Release();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _throttle.Dispose();
        }
    }
}
