using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using YouTubeHomeTool.Models;

namespace YouTubeHomeTool.Services
{
    public class ArchiveReceiverServer : IDisposable
    {
        private const int MaxRequestBodyBytes = 10 * 1024 * 1024; // 10 MB

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private HttpListener? _listener;
        private CancellationTokenSource? _cts;
        private volatile bool _disposed;
        private readonly object _lifecycleLock = new();

        public int Port { get; }

        public bool IsRunning => _listener?.IsListening ?? false;

        public event Action<List<ArchiveItem>>? ItemsReceived;
        public event Action<string>? LogReceived;
        public event Action<bool>? StateChanged;

        public ArchiveReceiverServer(int port = 5210)
        {
            Port = port;
        }

        public void Start()
        {
            lock (_lifecycleLock)
            {
                if (_disposed || IsRunning) return;

                HttpListener? listener = null;
                CancellationTokenSource? cts = null;
                try
                {
                    listener = new HttpListener();
                    listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
                    listener.Start();

                    cts = new CancellationTokenSource();
                    _listener = listener;
                    _cts = cts;
                }
                catch (Exception ex)
                {
                    cts?.Dispose();
                    try { listener?.Close(); } catch { }
                    _listener = null;
                    _cts = null;
                    LogReceived?.Invoke($"[서버 오류] 시작 실패: {ex.Message}");
                    StateChanged?.Invoke(false);
                    return;
                }

                var token = cts.Token;
                StateChanged?.Invoke(true);
                LogReceived?.Invoke($"[서버 시작] 로컬 수신 대기 중: http://127.0.0.1:{Port}/");

                _ = Task.Run(() => ListenLoopAsync(listener, token));
            }
        }

        public void Stop()
        {
            HttpListener? listener;
            CancellationTokenSource? cts;
            lock (_lifecycleLock)
            {
                listener = _listener;
                cts = _cts;
                _listener = null;
                _cts = null;
            }

            if (listener == null && cts == null)
                return;

            try
            {
                cts?.Cancel();
                listener?.Stop();
                listener?.Close();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ArchiveReceiverServer] Stop error: {ex.Message}");
            }
            finally
            {
                cts?.Dispose();
                StateChanged?.Invoke(false);
                LogReceived?.Invoke("[서버 중지] 로컬 수신 서버가 중지되었습니다.");
            }
        }

        private async Task ListenLoopAsync(HttpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested && listener.IsListening)
            {
                try
                {
                    var context = await listener.GetContextAsync();
                    _ = Task.Run(() => HandleRequestAsync(context));
                }
                catch (HttpListenerException) when (token.IsCancellationRequested)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    LogReceived?.Invoke($"[수신 루프 예외] {ex.Message}");
                }
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext context)
        {
            var req = context.Request;
            var res = context.Response;

            try
            {
                // CORS 설정
                res.AddHeader("Access-Control-Allow-Origin", "*");
                res.AddHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
                res.AddHeader("Access-Control-Allow-Headers", "Content-Type");

                if (req.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
                {
                    res.StatusCode = (int)HttpStatusCode.OK;
                    return;
                }

                var path = req.Url?.AbsolutePath.ToLowerInvariant();

                switch (req.HttpMethod.ToUpperInvariant())
                {
                    case "GET" when path == "/api/status":
                        await WriteJsonResponseAsync(res, HttpStatusCode.OK, new { status = "ok", server = "YouTubeHomeTool" });
                        return;

                    case "POST" when path == "/api/archive":
                        if (req.ContentLength64 > MaxRequestBodyBytes)
                        {
                            await WriteJsonResponseAsync(res, HttpStatusCode.RequestEntityTooLarge, new { error = "Payload too large" });
                            return;
                        }

                        var body = await ReadBodyWithLimitAsync(req.InputStream, MaxRequestBodyBytes);
                        if (body == null)
                        {
                            await WriteJsonResponseAsync(res, HttpStatusCode.RequestEntityTooLarge, new { error = "Payload too large" });
                            return;
                        }

                        if (!string.IsNullOrWhiteSpace(body))
                        {
                            var items = new List<ArchiveItem>();
                            if (body.TrimStart().StartsWith("["))
                            {
                                var parsed = JsonSerializer.Deserialize<List<ArchiveItem>>(body, JsonOptions);
                                if (parsed != null) items.AddRange(parsed);
                            }
                            else
                            {
                                var single = JsonSerializer.Deserialize<ArchiveItem>(body, JsonOptions);
                                if (single != null) items.Add(single);
                            }

                            if (items.Count > 0)
                            {
                                ItemsReceived?.Invoke(items);
                            }
                        }

                        await WriteJsonResponseAsync(res, HttpStatusCode.OK, new { result = "success" });
                        return;

                    default:
                        res.StatusCode = (int)HttpStatusCode.NotFound;
                        return;
                }
            }
            catch (Exception ex)
            {
                try
                {
                    await WriteJsonResponseAsync(res, HttpStatusCode.InternalServerError, new { error = ex.Message });
                }
                catch (Exception innerEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[ArchiveReceiverServer] Error response write failed: {innerEx.Message}");
                }
                LogReceived?.Invoke($"[요청 처리 오류] {ex.Message}");
            }
            finally
            {
                try { res.Close(); } catch { }
            }
        }

        private static async Task<string?> ReadBodyWithLimitAsync(Stream inputStream, int maxBytes)
        {
            using var ms = new MemoryStream();
            var buffer = new byte[8192];
            int totalRead = 0;

            using (inputStream)
            {
                while (true)
                {
                    var read = await inputStream.ReadAsync(buffer);
                    if (read == 0)
                        break;

                    totalRead += read;
                    if (totalRead > maxBytes)
                        return null;

                    ms.Write(buffer, 0, read);
                }
            }

            return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
        }

        private static async Task WriteJsonResponseAsync(HttpListenerResponse res, HttpStatusCode code, object payload)
        {
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
            res.ContentType = "application/json; charset=utf-8";
            res.ContentLength64 = bytes.Length;
            res.StatusCode = (int)code;
            await res.OutputStream.WriteAsync(bytes);
        }

        public void Dispose()
        {
            lock (_lifecycleLock)
            {
                if (_disposed)
                    return;
                _disposed = true;
            }
            Stop();
        }
    }
}
