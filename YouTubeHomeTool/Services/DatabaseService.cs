using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using YouTubeHomeTool.Models;

namespace YouTubeHomeTool.Services
{
    public class DatabaseService
    {
        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "YouTubeHomeTool");

        public static string DatabasePath => Path.Combine(AppDataDir, "archive.db");
        public static string ThumbnailsDir => Path.Combine(AppDataDir, "thumbnails");

        private readonly string _connectionString;

        public DatabaseService()
        {
            if (!Directory.Exists(AppDataDir))
                Directory.CreateDirectory(AppDataDir);
            if (!Directory.Exists(ThumbnailsDir))
                Directory.CreateDirectory(ThumbnailsDir);

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate
            }.ToString();
        }

        public async Task InitializeAsync()
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();

            const string createTableSql = @"
                CREATE TABLE IF NOT EXISTS ArchiveItems (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ItemType TEXT NOT NULL,
                    VideoId TEXT NOT NULL,
                    Title TEXT,
                    ChannelName TEXT,
                    ChannelId TEXT,
                    ThumbnailUrl TEXT,
                    LocalThumbnailPath TEXT,
                    AudioTitle TEXT,
                    Hashtags TEXT,
                    ExposureTimestamp TEXT NOT NULL,
                    DwellTimeSeconds REAL DEFAULT 0,
                    LoopCount INTEGER DEFAULT 0
                );
                CREATE INDEX IF NOT EXISTS idx_archive_video_type ON ArchiveItems(VideoId, ItemType);
                CREATE INDEX IF NOT EXISTS idx_archive_time ON ArchiveItems(ExposureTimestamp DESC);
            ";

            using var cmd = new SqliteCommand(createTableSql, connection);
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>
        /// 대량 수신 데이터(연관 추천, 홈 피드)를 단일 SQLite 트랜잭션으로 고속 배치 저장합니다.
        /// 신규로 추가된 아이템 목록을 반환합니다.
        /// </summary>
        public async Task<List<ArchiveItem>> SaveItemsBatchAsync(IEnumerable<ArchiveItem> items)
        {
            var newlyAdded = new List<ArchiveItem>();
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = connection.BeginTransaction();

            const string checkSql = @"
                SELECT Id, DwellTimeSeconds, LoopCount 
                FROM ArchiveItems 
                WHERE VideoId = @VideoId AND ItemType = @ItemType 
                ORDER BY Id DESC LIMIT 1;
            ";

            const string updateSql = @"
                UPDATE ArchiveItems 
                SET DwellTimeSeconds = @DwellTime, LoopCount = @LoopCount 
                WHERE Id = @Id;
            ";

            const string insertSql = @"
                INSERT INTO ArchiveItems (
                    ItemType, VideoId, Title, ChannelName, ChannelId, ThumbnailUrl,
                    LocalThumbnailPath, AudioTitle, Hashtags, ExposureTimestamp, DwellTimeSeconds, LoopCount
                ) VALUES (
                    @ItemType, @VideoId, @Title, @ChannelName, @ChannelId, @ThumbnailUrl,
                    @LocalThumbnailPath, @AudioTitle, @Hashtags, @ExposureTimestamp, @DwellTimeSeconds, @LoopCount
                );
                SELECT last_insert_rowid();
            ";

            using var checkCmd = new SqliteCommand(checkSql, connection, transaction);
            checkCmd.Parameters.Add("@VideoId", SqliteType.Text);
            checkCmd.Parameters.Add("@ItemType", SqliteType.Text);

            using var updateCmd = new SqliteCommand(updateSql, connection, transaction);
            updateCmd.Parameters.Add("@DwellTime", SqliteType.Real);
            updateCmd.Parameters.Add("@LoopCount", SqliteType.Integer);
            updateCmd.Parameters.Add("@Id", SqliteType.Integer);

            using var insertCmd = new SqliteCommand(insertSql, connection, transaction);
            insertCmd.Parameters.Add("@ItemType", SqliteType.Text);
            insertCmd.Parameters.Add("@VideoId", SqliteType.Text);
            insertCmd.Parameters.Add("@Title", SqliteType.Text);
            insertCmd.Parameters.Add("@ChannelName", SqliteType.Text);
            insertCmd.Parameters.Add("@ChannelId", SqliteType.Text);
            insertCmd.Parameters.Add("@ThumbnailUrl", SqliteType.Text);
            insertCmd.Parameters.Add("@LocalThumbnailPath", SqliteType.Text);
            insertCmd.Parameters.Add("@AudioTitle", SqliteType.Text);
            insertCmd.Parameters.Add("@Hashtags", SqliteType.Text);
            insertCmd.Parameters.Add("@ExposureTimestamp", SqliteType.Text);
            insertCmd.Parameters.Add("@DwellTimeSeconds", SqliteType.Real);
            insertCmd.Parameters.Add("@LoopCount", SqliteType.Integer);

            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.VideoId)) continue;
                var itemType = string.IsNullOrWhiteSpace(item.ItemType) ? "HomeFeed" : item.ItemType;
                item.ItemType = itemType;

                checkCmd.Parameters["@VideoId"].Value = item.VideoId;
                checkCmd.Parameters["@ItemType"].Value = itemType;

                using var reader = await checkCmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    long existingId = reader.GetInt64(0);
                    double existingDwell = reader.GetDouble(1);
                    int existingLoop = reader.GetInt32(2);
                    reader.Close();

                    // 쇼츠 또는 시청 영상의 체류시간/루프 정보 갱신
                    if ((itemType == "Shorts" || itemType == "Watch") &&
                        (item.DwellTimeSeconds > existingDwell || item.LoopCount > existingLoop))
                    {
                        var mergedDwell = Math.Max(existingDwell, item.DwellTimeSeconds);
                        var mergedLoop = Math.Max(existingLoop, item.LoopCount);
                        updateCmd.Parameters["@DwellTime"].Value = mergedDwell;
                        updateCmd.Parameters["@LoopCount"].Value = mergedLoop;
                        updateCmd.Parameters["@Id"].Value = existingId;
                        await updateCmd.ExecuteNonQueryAsync();
                        item.Id = existingId;
                        item.DwellTimeSeconds = mergedDwell;
                        item.LoopCount = mergedLoop;
                    }
                    continue; // 기존 항목 스킵
                }
                reader.Close();

                // 신규 삽입
                insertCmd.Parameters["@ItemType"].Value = itemType;
                insertCmd.Parameters["@VideoId"].Value = item.VideoId;
                insertCmd.Parameters["@Title"].Value = item.Title ?? string.Empty;
                insertCmd.Parameters["@ChannelName"].Value = item.ChannelName ?? string.Empty;
                insertCmd.Parameters["@ChannelId"].Value = item.ChannelId ?? string.Empty;
                insertCmd.Parameters["@ThumbnailUrl"].Value = item.ThumbnailUrl ?? string.Empty;
                insertCmd.Parameters["@LocalThumbnailPath"].Value = (object?)item.LocalThumbnailPath ?? DBNull.Value;
                insertCmd.Parameters["@AudioTitle"].Value = (object?)item.AudioTitle ?? DBNull.Value;
                insertCmd.Parameters["@Hashtags"].Value = (object?)item.Hashtags ?? DBNull.Value;
                insertCmd.Parameters["@ExposureTimestamp"].Value = item.ExposureTimestamp.ToString("o", CultureInfo.InvariantCulture);
                insertCmd.Parameters["@DwellTimeSeconds"].Value = item.DwellTimeSeconds;
                insertCmd.Parameters["@LoopCount"].Value = item.LoopCount;

                var newId = await insertCmd.ExecuteScalarAsync();
                if (newId != null && long.TryParse(newId.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long idVal))
                {
                    item.Id = idVal;
                }
                newlyAdded.Add(item);
            }

            await transaction.CommitAsync();
            return newlyAdded;
        }

        public async Task<bool> SaveItemAsync(ArchiveItem item)
        {
            var added = await SaveItemsBatchAsync([item]);
            return added.Count > 0;
        }

        public async Task<List<ArchiveItem>> GetAllItemsAsync()
        {
            var list = new List<ArchiveItem>();
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();

            const string sql = @"
                SELECT Id, ItemType, VideoId, Title, ChannelName, ChannelId, ThumbnailUrl, 
                       LocalThumbnailPath, AudioTitle, Hashtags, ExposureTimestamp, DwellTimeSeconds, LoopCount 
                FROM ArchiveItems 
                ORDER BY Id DESC;
            ";

            using var cmd = new SqliteCommand(sql, connection);
            using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                var item = new ArchiveItem
                {
                    Id = reader.GetInt64(0),
                    ItemType = reader.GetString(1),
                    VideoId = reader.GetString(2),
                    Title = reader.IsDBNull(3) ? "" : reader.GetString(3),
                    ChannelName = reader.IsDBNull(4) ? "" : reader.GetString(4),
                    ChannelId = reader.IsDBNull(5) ? "" : reader.GetString(5),
                    ThumbnailUrl = reader.IsDBNull(6) ? "" : reader.GetString(6),
                    LocalThumbnailPath = reader.IsDBNull(7) ? null : reader.GetString(7),
                    AudioTitle = reader.IsDBNull(8) ? null : reader.GetString(8),
                    Hashtags = reader.IsDBNull(9) ? null : reader.GetString(9),
                    ExposureTimestamp = DateTime.TryParse(reader.GetString(10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt) ? dt : DateTime.Now,
                    DwellTimeSeconds = reader.IsDBNull(11) ? 0 : reader.GetDouble(11),
                    LoopCount = reader.IsDBNull(12) ? 0 : reader.GetInt32(12)
                };
                list.Add(item);
            }

            return list;
        }

        public async Task ClearAllAsync()
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            using var cmd = new SqliteCommand("DELETE FROM ArchiveItems;", connection);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
