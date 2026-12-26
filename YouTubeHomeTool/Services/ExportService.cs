using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using MiniExcelLibs;
using YouTubeHomeTool.Models;

namespace YouTubeHomeTool.Services
{
    public class ExportService
    {
        /// <summary>
        /// 엑셀 (.xlsx) 파일로 내보내기
        /// </summary>
        public async Task ExportToExcelAsync(string filePath, IEnumerable<ArchiveItem> items)
        {
            var exportRows = items.Select((item, index) => new
            {
                번호 = index + 1,
                구분 = item.TypeBadgeText,
                영상ID = item.VideoId,
                제목 = item.Title,
                채널명 = item.ChannelName,
                체류시간_초 = (item.ItemType == "Shorts" || item.ItemType == "Watch") && item.DwellTimeSeconds > 0 ? (object)Math.Round(item.DwellTimeSeconds, 1) : "-",
                루프횟수 = item.ItemType == "Shorts" ? (object)item.LoopCount : "-",
                음원 = item.AudioTitle ?? "-",
                해시태그 = item.Hashtags ?? "-",
                노출일시 = item.ExposureTimestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                영상링크 = item.VideoUrl,
                썸네일링크 = item.ThumbnailUrl,
                로컬썸네일 = item.LocalThumbnailPath ?? "-"
            }).ToList();

            await MiniExcel.SaveAsAsync(filePath, exportRows, overwriteFile: true);
        }

        /// <summary>
        /// 가독성 높은 TXT 리포트 파일로 내보내기
        /// </summary>
        public async Task ExportToTxtAsync(string filePath, IEnumerable<ArchiveItem> items)
        {
            var list = items.ToList();
            var sb = new StringBuilder();

            var homeCount = list.Count(x => x.ItemType == "HomeFeed");
            var shortsCount = list.Count(x => x.ItemType == "Shorts");
            var watchCount = list.Count(x => x.ItemType == "Watch");
            var relatedCount = list.Count(x => x.ItemType == "Related");
            var avgDwell = shortsCount > 0 ? list.Where(x => x.ItemType == "Shorts").Average(x => x.DwellTimeSeconds) : 0;

            sb.AppendLine("================================================================================");
            sb.AppendLine("              YouTube Home, Watch & Shorts 아카이브 리포트                      ");
            sb.AppendLine("================================================================================");
            sb.AppendLine($"[생성 일시] {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"[총 아카이브 건수] {list.Count}건 (홈 피드: {homeCount}건, 시청 영상: {watchCount}건, 쇼츠: {shortsCount}건, 연관 추천: {relatedCount}건)");
            if (shortsCount > 0)
            {
                sb.AppendLine($"[쇼츠 평균 체류 시간] {avgDwell.ToString("F1", CultureInfo.InvariantCulture)}초");
            }
            sb.AppendLine("================================================================================");
            sb.AppendLine();

            int index = 1;
            foreach (var item in list)
            {
                sb.AppendLine($"#{index:D3} [{item.TypeBadgeText}] {item.Title}");
                sb.AppendLine($"  - 채널: {item.ChannelName}");
                sb.AppendLine($"  - 일시: {item.ExposureTimestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
                sb.AppendLine($"  - 링크: {item.VideoUrl}");

                if (item.ItemType == "Shorts" || item.ItemType == "Watch")
                {
                    if (item.DwellTimeSeconds > 0)
                    {
                        sb.AppendLine($"  - 실제 체류(시청) 시간: {item.DwellTimeSeconds.ToString("F1", CultureInfo.InvariantCulture)}초");
                    }
                    if (item.ItemType == "Shorts" && item.LoopCount > 0)
                    {
                        sb.AppendLine($"  - 루프 시청 횟수: {item.LoopCount}회");
                    }
                }

                if (!string.IsNullOrWhiteSpace(item.AudioTitle))
                {
                    sb.AppendLine($"  - 사용 음원: {item.AudioTitle}");
                }

                if (!string.IsNullOrWhiteSpace(item.Hashtags))
                {
                    sb.AppendLine($"  - 해시태그: {item.Hashtags}");
                }

                if (!string.IsNullOrWhiteSpace(item.LocalThumbnailPath) && File.Exists(item.LocalThumbnailPath))
                {
                    sb.AppendLine($"  - 썸네일 파일: {item.LocalThumbnailPath}");
                }

                sb.AppendLine(new string('-', 80));
                index++;
            }

            await File.WriteAllTextAsync(filePath, sb.ToString(), Encoding.UTF8);
        }

        /// <summary>
        /// 원본 JSON 파일로 내보내기
        /// </summary>
        public async Task ExportToJsonAsync(string filePath, IEnumerable<ArchiveItem> items)
        {
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            var json = JsonSerializer.Serialize(items, options);
            await File.WriteAllTextAsync(filePath, json, Encoding.UTF8);
        }
    }
}
