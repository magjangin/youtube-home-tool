using System;
using System.Globalization;
using System.Text.Json.Serialization;

namespace YouTubeHomeTool.Models
{
    public class ArchiveItem
    {
        public long Id { get; set; }

        [JsonPropertyName("type")]
        public string ItemType { get; set; } = "HomeFeed"; // "HomeFeed" | "Shorts"

        [JsonPropertyName("videoId")]
        public string VideoId { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("channelName")]
        public string ChannelName { get; set; } = string.Empty;

        [JsonPropertyName("channelId")]
        public string ChannelId { get; set; } = string.Empty;

        [JsonPropertyName("thumbnailUrl")]
        public string ThumbnailUrl { get; set; } = string.Empty;

        public string? LocalThumbnailPath { get; set; }

        [JsonPropertyName("audioTitle")]
        public string? AudioTitle { get; set; }

        [JsonPropertyName("hashtags")]
        public string? Hashtags { get; set; }

        [JsonPropertyName("timestamp")]
        public DateTime ExposureTimestamp { get; set; } = DateTime.Now;

        [JsonPropertyName("dwellTimeSeconds")]
        public double DwellTimeSeconds { get; set; } = 0.0;

        [JsonPropertyName("loopCount")]
        public int LoopCount { get; set; } = 0;

        // UI & Export Helper Properties
        [JsonIgnore]
        public string VideoUrl => ItemType == "Shorts"
            ? $"https://www.youtube.com/shorts/{Uri.EscapeDataString(VideoId ?? string.Empty)}"
            : $"https://www.youtube.com/watch?v={Uri.EscapeDataString(VideoId ?? string.Empty)}";

        [JsonIgnore]
        public string FormattedExposure => ExposureTimestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        [JsonIgnore]
        public string FormattedDwellTime => (ItemType == "Shorts" || ItemType == "Watch") && DwellTimeSeconds > 0
            ? $"{DwellTimeSeconds.ToString("F1", CultureInfo.InvariantCulture)}초"
            : "-";

        [JsonIgnore]
        public string FormattedLoopCount => ItemType == "Shorts" && LoopCount > 0
            ? $"{LoopCount}회"
            : "-";

        [JsonIgnore]
        public string TypeBadgeText => ItemType switch
        {
            "Shorts" => "⚡ 쇼츠",
            "Watch" => "▶ 시청 영상",
            "Related" => "🔗 연관 추천",
            _ => "📺 홈 피드"
        };

        [JsonIgnore]
        public string TypeBadgeBackground => ItemType switch
        {
            "Shorts" => "#9333EA",
            "Watch" => "#E50914",
            "Related" => "#0D9488",
            _ => "#2563EB"
        };
    }
}
