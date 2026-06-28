using System;

namespace SmartFileDownloader.Services
{
    /// <summary>
    /// 日志服务：记录操作日志并通过事件通知 UI 刷新。
    /// 线程安全，可从任意线程调用。
    /// </summary>
    public class LogService
    {
        private readonly object _lock = new object();

        /// <summary>
        /// 有新日志时触发，参数为格式化后的单行日志字符串。
        /// UI 侧通过 Control.Invoke 安全更新控件。
        /// </summary>
        public event Action<string>? OnLogAdded;

        public void Info(string message) => Append("[INFO]", message);
        public void Success(string message) => Append("[OK]", message);
        public void Error(string message) => Append("[ERROR]", message);

        private void Append(string level, string message)
        {
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {level}  {message}";

            // 线程安全: 加锁防止并发写乱序
            // 事件在锁外触发，避免死锁
            Action<string>? handler;
            lock (_lock)
            {
                handler = OnLogAdded;
            }

            handler?.Invoke(line);
        }
    }
}
