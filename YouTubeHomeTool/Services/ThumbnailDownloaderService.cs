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
        private readonly CancellationTokenSource _disposeCts = new();
        private volatile bool _disposed;

        private static readonly HashSet<string> ReservedWindowsDeviceNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        private static bool IsSafeVideoId(string videoId)
        {
            if (string.IsNullOrWhiteSpace(videoId) || videoId.Length > 64)
                return false;

            var trimmed = videoId.TrimEnd('.', ' ');
            if (trimmed.Length != videoId.Length || ReservedWindowsDeviceNames.Contains(trimmed))
                return false;

            foreach (var ch in videoId)
            {
                if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_'))
                    return false;
            }
            return true;
        }

        private static bool IsAllowedThumbnailUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
                return false;

            if (uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback)
                return false;

            var host = uri.Host;
            return host.Equals("ytimg.com", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".ytimg.com", StringComparison.OrdinalIgnoreCase) ||
                   host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase) ||
                   host.Equals("ggpht.com", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".ggpht.com", StringComparison.OrdinalIgnoreCase) ||
                   host.Equals("googleusercontent.com", StringComparison.OrdinalIgnoreCase) ||
                   host.EndsWith(".googleusercontent.com", StringComparison.OrdinalIgnoreCase);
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

            CancellationToken token;
            try
            {
                token = _disposeCts.Token;
                await _throttle.WaitAsync(token);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or OperationCanceledException)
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
                    if (_disposed || token.IsCancellationRequested)
                        break;

                    if (string.IsNullOrEmpty(url) || !IsAllowedThumbnailUrl(url))
                        continue;

                    try
                    {
                        using var response = await HttpClient.GetAsync(url, token);
                        if (response.IsSuccessStatusCode)
                        {
                            var bytes = await response.Content.ReadAsByteArrayAsync(token);
                            // 1KB 이하는 플레이스홀더 이미지일 확률이 높음
                            if (bytes.Length > 1024 && !_disposed && !token.IsCancellationRequested)
                            {
                                var tempPath = $"{savePath}.{Guid.NewGuid():N}.tmp";
                                try
                                {
                                    await File.WriteAllBytesAsync(tempPath, bytes, token);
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
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        break;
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
            try { _disposeCts.Cancel(); } catch { }
            _disposeCts.Dispose();
            _throttle.Dispose();
        }
    }
}
