using System;

namespace SmartFileDownloader.Core
{
    /// <summary>
    /// 下载进度信息，由 DownloadService 通过 IProgress&lt;T&gt; 回调报告给调用方。
    /// </summary>
    public class DownloadProgress
    {
        /// <summary>已下载字节数</summary>
        public long DownloadedBytes { get; set; }

        /// <summary>文件总字节数（-1 表示未知）</summary>
        public long TotalBytes { get; set; } = -1;

        /// <summary>进度百分比 0~100</summary>
        public int Percentage
        {
            get
            {
                if (TotalBytes <= 0) return 0;
                if (DownloadedBytes >= TotalBytes) return 100;
                return (int)(DownloadedBytes * 100 / TotalBytes);
            }
        }

        /// <summary>瞬时下载速度（字节/秒）</summary>
        public double BytesPerSecond { get; set; }

        /// <summary>格式化的速度文本，如 "1.5 MB/s"</summary>
        public string SpeedText
        {
            get
            {
                if (BytesPerSecond <= 0) return "—";
                return BytesPerSecond switch
                {
                    >= 1024 * 1024 => $"{BytesPerSecond / (1024.0 * 1024.0):F1} MB/s",
                    >= 1024 => $"{BytesPerSecond / 1024.0:F1} KB/s",
                    _ => $"{BytesPerSecond:F0} B/s"
                };
            }
        }

        /// <summary>格式化的已下载大小文本</summary>
        public string DownloadedText => FormatSize(DownloadedBytes);

        /// <summary>格式化的总大小文本</summary>
        public string TotalText => TotalBytes > 0 ? FormatSize(TotalBytes) : "未知";

        private static string FormatSize(long bytes)
        {
            return bytes switch
            {
                >= 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB",
                >= 1024 * 1024 => $"{bytes / (1024.0 * 1024.0):F2} MB",
                >= 1024 => $"{bytes / 1024.0:F1} KB",
                _ => $"{bytes} B"
            };
        }
    }
}
