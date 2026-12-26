using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using YouTubeHomeTool.Services;
using YouTubeHomeTool.ViewModels;

namespace YouTubeHomeTool.Views
{
    public partial class MainWindow : Window
    {
        private bool _isClosed;

        public MainWindow()
        {
            InitializeComponent();

            // WebView 네비게이션 완료 시 아카이버 스크립트 1회 자동 주입 (이벤트 등록 후 초기 Source 설정)
            if (YoutubeWebView != null)
            {
                YoutubeWebView.NavigationCompleted += OnNavigationCompleted;
                YoutubeWebView.Source = new Uri("https://www.youtube.com");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _isClosed = true;
            if (YoutubeWebView != null)
            {
                YoutubeWebView.NavigationCompleted -= OnNavigationCompleted;
            }
            base.OnClosed(e);
        }

        private async void OnNavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
        {
            if (_isClosed) return;
            try
            {
                await InjectArchiverScriptAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[YouTubeHomeTool] OnNavigationCompleted error: {ex.Message}");
            }
        }

        private async System.Threading.Tasks.Task InjectArchiverScriptAsync()
        {
            if (_isClosed || YoutubeWebView == null) return;
            try
            {
                var script = ArchiverScriptHelper.GetInjectionScript();
                await YoutubeWebView.InvokeScript(script);
            }
            catch (Exception ex)
            {
                // 페이지 로딩 중이거나 전환 중일 때 예외 안전 무시
                Debug.WriteLine($"[YouTubeHomeTool] InjectArchiverScriptAsync error: {ex.Message}");
            }
        }

        private void OnGoBackClick(object? sender, RoutedEventArgs e)
        {
            if (YoutubeWebView.CanGoBack)
                YoutubeWebView.GoBack();
        }

        private void OnGoForwardClick(object? sender, RoutedEventArgs e)
        {
            if (YoutubeWebView.CanGoForward)
                YoutubeWebView.GoForward();
        }

        private void OnRefreshClick(object? sender, RoutedEventArgs e)
        {
            YoutubeWebView.Refresh();
        }

        private void OnGoHomeClick(object? sender, RoutedEventArgs e)
        {
            YoutubeWebView.Navigate(new Uri("https://www.youtube.com"));
        }

        private void OnGoShortsClick(object? sender, RoutedEventArgs e)
        {
            YoutubeWebView.Navigate(new Uri("https://www.youtube.com/shorts"));
        }

        private void OnDataGridDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
        {
            if (_isClosed || YoutubeWebView == null) return;
            if (DataContext is MainWindowViewModel vm &&
                vm.SelectedItem != null &&
                Uri.TryCreate(vm.SelectedItem.VideoUrl, UriKind.Absolute, out var uri) &&
                uri.Scheme == Uri.UriSchemeHttps)
            {
                try
                {
                    YoutubeWebView.Navigate(uri);
                    vm.IsBrowserViewActive = true;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[YouTubeHomeTool] OnDataGridDoubleTapped error: {ex.Message}");
                }
            }
        }
    }
}