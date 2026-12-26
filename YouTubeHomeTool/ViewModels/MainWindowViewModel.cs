using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YouTubeHomeTool.Models;
using YouTubeHomeTool.Services;

namespace YouTubeHomeTool.ViewModels
{
    public partial class MainWindowViewModel : ViewModelBase, IDisposable
    {
        private readonly DatabaseService _dbService;
        private readonly ThumbnailDownloaderService _thumbService;
        private readonly ExportService _exportService;
        private readonly ArchiveReceiverServer _server;
        private volatile bool _disposed;

        [ObservableProperty]
        private string _serverStatusText = "🟢 수신 대기 중 (포트 5210)";

        [ObservableProperty]
        private bool _isServerRunning = true;

        [ObservableProperty]
        private bool _isBrowserViewActive = true;

        [ObservableProperty]
        private string _statusMessage = "앱 내장 브라우저로 유튜브를 시청하시면 모든 홈 피드, 시청 영상, 추천이 자동 기록됩니다.";

        [ObservableProperty]
        private int _totalCount = 0;

        [ObservableProperty]
        private int _homeFeedCount = 0;

        [ObservableProperty]
        private int _shortsCount = 0;

        [ObservableProperty]
        private int _watchCount = 0;

        [ObservableProperty]
        private int _relatedCount = 0;

        [ObservableProperty]
        private string _avgShortsDwellTime = "0.0초";

        [ObservableProperty]
        private string _searchQuery = string.Empty;

        [ObservableProperty]
        private int _selectedFilterIndex = 0; // 0: 전체, 1: 홈 피드, 2: 쇼츠, 3: 시청 영상, 4: 연관 추천

        [ObservableProperty]
        private ArchiveItem? _selectedItem;

        [ObservableProperty]
        private string _exportDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads", "YouTube_Archives");

        public ObservableCollection<ArchiveItem> Items { get; } = [];
        public ObservableCollection<ArchiveItem> FilteredItems { get; } = [];

        public MainWindowViewModel()
        {
            _dbService = new DatabaseService();
            _thumbService = new ThumbnailDownloaderService();
            _exportService = new ExportService();
            _server = new ArchiveReceiverServer(5210);

            _server.ItemsReceived += OnItemsReceived;
            _server.LogReceived += OnLogReceived;
            _server.StateChanged += OnServerStateChanged;

            if (!Directory.Exists(ExportDirectory))
            {
                try { Directory.CreateDirectory(ExportDirectory); }
                catch (Exception ex) { Debug.WriteLine($"[YouTubeHomeTool] CreateDirectory error: {ex.Message}"); }
            }

            _ = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            try
            {
                await _dbService.InitializeAsync();
                var savedItems = await _dbService.GetAllItemsAsync();

                Dispatcher.UIThread.Post(() =>
                {
                    if (_disposed) return;
                    Items.Clear();
                    foreach (var item in savedItems)
                    {
                        Items.Add(item);
                    }
                    UpdateStats();
                    ApplyFilter();
                    StatusMessage = $"데이터베이스 로드 완료. (총 {Items.Count}건 아카이브)";
                });

                if (!_disposed)
                    _server.Start();
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_disposed)
                        StatusMessage = $"초기화 오류: {ex.Message}";
                });
            }
        }

        private void OnItemsReceived(List<ArchiveItem> newItems)
        {
            if (_disposed) return;
            _ = ProcessReceivedItemsAsync(newItems);
        }

        private async Task ProcessReceivedItemsAsync(List<ArchiveItem> newItems)
        {
            try
            {
                // UI 스레드를 막지 않도록 백그라운드에서 SQLite 트랜잭션 배치 저장 수행
                var addedItems = await _dbService.SaveItemsBatchAsync(newItems).ConfigureAwait(false);

                // 썸네일 백그라운드 배치 다운로드 (동시성 제한 적용)
                if (addedItems.Count > 0 && !_disposed)
                {
                    _ = _thumbService.DownloadBatchAsync(addedItems);
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (_disposed) return;

                    // 신규 추가된 아이템들 UI에 반영
                    foreach (var item in addedItems)
                    {
                        Items.Insert(0, item);
                    }

                    // 기존 항목 중 체류시간/루프 갱신 처리
                    foreach (var item in newItems.Where(x => x.ItemType is "Shorts" or "Watch" && (x.DwellTimeSeconds > 0 || x.LoopCount > 0)))
                    {
                        var existing = Items.FirstOrDefault(x =>
                            (item.Id > 0 && x.Id == item.Id) ||
                            (x.VideoId == item.VideoId && x.ItemType == item.ItemType));
                        if (existing != null)
                        {
                            existing.DwellTimeSeconds = Math.Max(existing.DwellTimeSeconds, item.DwellTimeSeconds);
                            existing.LoopCount = Math.Max(existing.LoopCount, item.LoopCount);
                        }
                    }

                    UpdateStats();
                    ApplyFilter();
                    StatusMessage = $"⚡ 방금 {newItems.Count}건의 피드/시청/추천 정보를 수신하여 기록했습니다. (신규: {addedItems.Count}건)";
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[YouTubeHomeTool] OnItemsReceived error: {ex}");
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_disposed)
                        StatusMessage = $"데이터 수신 처리 오류: {ex.Message}";
                });
            }
        }

        private void OnLogReceived(string log)
        {
            if (_disposed) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                StatusMessage = log;
            });
        }

        private void OnServerStateChanged(bool running)
        {
            if (_disposed) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                IsServerRunning = running;
                ServerStatusText = running ? "🟢 수신 대기 중 (포트 5210)" : "🔴 수신 서버 중지됨";
            });
        }

        partial void OnSearchQueryChanged(string value) => ApplyFilter();
        partial void OnSelectedFilterIndexChanged(int value) => ApplyFilter();

        private void ApplyFilter()
        {
            var query = SearchQuery?.Trim().ToLowerInvariant() ?? "";
            var filterType = SelectedFilterIndex switch
            {
                1 => "HomeFeed",
                2 => "Shorts",
                3 => "Watch",
                4 => "Related",
                _ => "All"
            };

            var filtered = Items.Where(item =>
            {
                bool matchesType = filterType == "All" || item.ItemType == filterType;
                if (!matchesType) return false;

                if (string.IsNullOrEmpty(query)) return true;

                return (item.Title?.ToLowerInvariant().Contains(query) ?? false) ||
                       (item.ChannelName?.ToLowerInvariant().Contains(query) ?? false) ||
                       (item.Hashtags?.ToLowerInvariant().Contains(query) ?? false) ||
                       (item.AudioTitle?.ToLowerInvariant().Contains(query) ?? false);
            }).ToList();

            FilteredItems.Clear();
            foreach (var item in filtered)
            {
                FilteredItems.Add(item);
            }
        }

        private void UpdateStats()
        {
            TotalCount = Items.Count;
            HomeFeedCount = Items.Count(x => x.ItemType == "HomeFeed");
            ShortsCount = Items.Count(x => x.ItemType == "Shorts");
            WatchCount = Items.Count(x => x.ItemType == "Watch");
            RelatedCount = Items.Count(x => x.ItemType == "Related");

            var shortsList = Items.Where(x => x.ItemType == "Shorts" && x.DwellTimeSeconds > 0).ToList();
            AvgShortsDwellTime = shortsList.Count > 0
                ? $"{shortsList.Average(x => x.DwellTimeSeconds).ToString("F1", CultureInfo.InvariantCulture)}초"
                : "0.0초";
        }

        [RelayCommand]
        private void SwitchToBrowserView() => IsBrowserViewActive = true;

        [RelayCommand]
        private void SwitchToDashboardView() => IsBrowserViewActive = false;

        [RelayCommand]
        private void ToggleServer()
        {
            if (_disposed) return;
            if (IsServerRunning) _server.Stop();
            else _server.Start();
        }

        [RelayCommand]
        private async Task ExportExcelAsync()
        {
            if (EnsureHasDataToExport())
            {
                var fileName = $"YouTube_Archive_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.xlsx";
                var filePath = Path.Combine(ExportDirectory, fileName);
                await ExecuteExportAsync("엑셀 파일(.xlsx)", fileName, () => _exportService.ExportToExcelAsync(filePath, FilteredItems));
            }
        }

        [RelayCommand]
        private async Task ExportTxtAsync()
        {
            if (EnsureHasDataToExport())
            {
                var fileName = $"YouTube_Archive_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.txt";
                var filePath = Path.Combine(ExportDirectory, fileName);
                await ExecuteExportAsync("TXT 리포트", fileName, () => _exportService.ExportToTxtAsync(filePath, FilteredItems));
            }
        }

        [RelayCommand]
        private async Task ExportJsonAsync()
        {
            if (EnsureHasDataToExport())
            {
                var fileName = $"YouTube_Archive_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.json";
                var filePath = Path.Combine(ExportDirectory, fileName);
                await ExecuteExportAsync("JSON 원본", fileName, () => _exportService.ExportToJsonAsync(filePath, FilteredItems));
            }
        }

        private bool EnsureHasDataToExport()
        {
            if (FilteredItems.Count == 0)
            {
                StatusMessage = "⚠️ 내보낼 아카이브 데이터가 없습니다.";
                return false;
            }
            return true;
        }

        private async Task ExecuteExportAsync(string formatName, string fileName, Func<Task> exportAction)
        {
            try
            {
                StatusMessage = $"📊 {formatName} 생성 중...";
                await exportAction();
                StatusMessage = $"✅ {formatName} 내보내기 완료: {fileName}";
                OpenFolder(ExportDirectory);
            }
            catch (Exception ex)
            {
                StatusMessage = $"❌ {formatName} 저장 실패: {ex.Message}";
            }
        }

        [RelayCommand]
        private async Task CopyScriptAsync()
        {
            try
            {
                var scriptText = ArchiverScriptHelper.GetUserScriptContent();
                if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
                {
                    var clipboard = desktop.MainWindow?.Clipboard;
                    if (clipboard != null)
                    {
                        await clipboard.SetTextAsync(scriptText);
                        StatusMessage = "📋 템퍼몽키 유저스크립트 코드가 클립보드에 복사되었습니다! 브라우저에 붙여넣기하세요.";
                    }
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"클립보드 복사 오류: {ex.Message}";
            }
        }

        [RelayCommand]
        private void OpenThumbnailsFolder() => OpenFolder(DatabaseService.ThumbnailsDir);

        [RelayCommand]
        private void OpenExportFolder() => OpenFolder(ExportDirectory);

        [RelayCommand]
        private async Task ClearAllAsync()
        {
            try
            {
                await _dbService.ClearAllAsync();
                Items.Clear();
                FilteredItems.Clear();
                UpdateStats();
                StatusMessage = "🗑️ 모든 아카이브 기록이 초기화되었습니다.";
            }
            catch (Exception ex)
            {
                StatusMessage = $"❌ 아카이브 초기화 실패: {ex.Message}";
                Debug.WriteLine($"[YouTubeHomeTool] ClearAllAsync error: {ex}");
            }
        }

        private void OpenFolder(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    using var _ = Process.Start(new ProcessStartInfo
                    {
                        FileName = path,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                StatusMessage = $"❌ 폴더 열기 실패: {ex.Message}";
                Debug.WriteLine($"[YouTubeHomeTool] OpenFolder error: {ex}");
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            _server.ItemsReceived -= OnItemsReceived;
            _server.LogReceived -= OnLogReceived;
            _server.StateChanged -= OnServerStateChanged;
            _server.Dispose();
            _thumbService.Dispose();
        }
    }
}
