using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SmartFileDownloader.Core
{
    /// <summary>
    /// 异步文件下载引擎，封装 HttpClient 实现分块下载、进度上报与错误处理。
    /// 适合在 WinForm 项目中通过 async/await + IProgress&lt;T&gt; 调用。
    /// </summary>
    public class DownloadService : IDisposable
    {
        /// <summary>下载缓冲区大小: 8 KB</summary>
        private const int BufferSize = 8192;

        /// <summary>进度上报间隔（字节），避免过频回调 UI</summary>
        private const long ReportInterval = 65536; // 64 KB

        private readonly HttpClient _httpClient;
        private readonly bool _ownsClient;

        /// <summary>
        /// 使用默认配置创建下载引擎。内部使用兼容性 Handler，可处理自签名/过期
        /// SSL 证书（仅适用于下载工具体验，生产环境请勿跳过证书校验）。
        /// </summary>
        public DownloadService()
        {
            HttpClientHandler handler = new HttpClientHandler
            {
                // 下载器场景：允许所有 SSL 证书（自签名、过期等），避免因证书问题下载失败
                ServerCertificateCustomValidationCallback = (sender, cert, chain, errors) => true,
                // 允许自动跟随重定向
                AllowAutoRedirect = true,
                // 最大重定向次数
                MaxAutomaticRedirections = 10
            };

            // 确保支持多种 TLS 版本（兼容老旧服务器）
            if (System.Net.ServicePointManager.SecurityProtocol.HasFlag(
                    System.Net.SecurityProtocolType.Tls13))
            {
                System.Net.ServicePointManager.SecurityProtocol |=
                    System.Net.SecurityProtocolType.Tls13;
            }

            _httpClient = new HttpClient(handler);
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) SmartFileDownloader/1.0");
            _ownsClient = true;
        }

        /// <summary>
        /// 注入外部 HttpClient（便于测试或全局复用）。
        /// </summary>
        /// <param name="httpClient">外部 HttpClient 实例</param>
        public DownloadService(HttpClient httpClient)
        {
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _ownsClient = false;
        }

        /// <summary>
        /// 异步下载文件到指定路径。
        /// </summary>
        /// <param name="url">文件下载链接</param>
        /// <param name="savePath">保存文件的完整路径（含文件名）</param>
        /// <param name="progress">进度回调，可传 null 表示不需要进度</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <exception cref="ArgumentNullException">url 或 savePath 为空</exception>
        /// <exception cref="InvalidOperationException">URL 格式无效</exception>
        /// <exception cref="HttpRequestException">HTTP 请求失败（网络不通、404 等）</exception>
        /// <exception cref="TaskCanceledException">下载被取消</exception>
        /// <exception cref="IOException">文件写入失败（磁盘满、权限不足等）</exception>
        public async Task DownloadAsync(
            string url,
            string savePath,
            IProgress<DownloadProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentNullException(nameof(url), "下载链接不能为空。");
            if (string.IsNullOrWhiteSpace(savePath))
                throw new ArgumentNullException(nameof(savePath), "保存路径不能为空。");

            // 校验 URL
            if (!UrlValidator.IsValidUrl(url, out string validationError))
                throw new InvalidOperationException(validationError);

            // 确保目标目录存在
            string? directory = Path.GetDirectoryName(savePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            DownloadProgress currentProgress = new DownloadProgress();

            try
            {
                using HttpResponseMessage response = await _httpClient.GetAsync(
                    url,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken).ConfigureAwait(false);

                response.EnsureSuccessStatusCode();

                long totalBytes = response.Content.Headers.ContentLength ?? -1;
                currentProgress.TotalBytes = totalBytes;

                // 命名管道方案: 先用临时文件写入，完成后重命名
                string tempPath = savePath + ".tmp";

                try
                {
                    await DownloadToFileAsync(
                        response, tempPath, currentProgress, progress, cancellationToken)
                        .ConfigureAwait(false);

                    // 原子替换: 删除旧文件（如果存在），重命名临时文件
                    if (File.Exists(savePath))
                        File.Delete(savePath);

                    File.Move(tempPath, savePath);

                    currentProgress.DownloadedBytes = Math.Max(currentProgress.DownloadedBytes, totalBytes);
                    currentProgress.BytesPerSecond = 0;
                }
                catch
                {
                    // 下载中断时清理临时文件
                    if (File.Exists(tempPath))
                    {
                        try { File.Delete(tempPath); } catch { /* 清理失败不抛异常 */ }
                    }
                    throw;
                }
            }
            catch (HttpRequestException ex)
            {
                string details = UnwrapException(ex);
                throw new HttpRequestException($"网络请求失败: {details}", ex);
            }
            catch (TaskCanceledException)
            {
                throw; // 直接抛出，让上层区分“取消”与“超时”
            }
            catch (IOException ex)
            {
                throw new IOException($"文件写入失败: {ex.Message}", ex);
            }

            // 最后报告一次 100% 进度
            progress?.Report(currentProgress);
        }

        /// <summary>
        /// 从 HTTP 响应流分块读取并写入文件，同时上报进度与速度。
        /// </summary>
        private static async Task DownloadToFileAsync(
            HttpResponseMessage response,
            string filePath,
            DownloadProgress progressInfo,
            IProgress<DownloadProgress>? progress,
            CancellationToken cancellationToken)
        {
            using Stream contentStream = await response.Content.ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);

            using FileStream fileStream = new FileStream(
                filePath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                useAsync: true);

            byte[] buffer = new byte[BufferSize];
            long totalRead = 0;
            long lastReported = 0;

            Stopwatch sw = Stopwatch.StartNew();
            long speedWindowBytes = 0;
            const long SpeedCalcInterval = 524288; // 每 512 KB 重算一次速度

            int bytesRead;
            while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)
                        .ConfigureAwait(false)) > 0)
            {
                await fileStream.WriteAsync(buffer, 0, bytesRead, cancellationToken)
                    .ConfigureAwait(false);

                totalRead += bytesRead;
                speedWindowBytes += bytesRead;

                // 速度计算: 每 512 KB 或每秒更新一次
                if (speedWindowBytes >= SpeedCalcInterval || sw.ElapsedMilliseconds >= 1000)
                {
                    double elapsedSec = sw.Elapsed.TotalSeconds;
                    progressInfo.BytesPerSecond = elapsedSec > 0 ? totalRead / elapsedSec : 0;
                    speedWindowBytes = 0;
                }

                // 进度上报: 每 64 KB 上报一次（降低 UI 刷新频率）
                if (totalRead - lastReported >= ReportInterval)
                {
                    progressInfo.DownloadedBytes = totalRead;
                    progress?.Report(progressInfo);
                    lastReported = totalRead;
                }
            }

            sw.Stop();

            // 下载完成，更新最终状态
            progressInfo.DownloadedBytes = totalRead;
            progressInfo.BytesPerSecond = 0;
        }

        /// <summary>
        /// 通过 HTTP HEAD 请求获取文件大小。
        /// </summary>
        /// <param name="url">文件链接</param>
        /// <returns>文件字节数，获取失败返回 -1</returns>
        public async Task<long> GetFileSizeAsync(string url)
        {
            try
            {
                using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Head, url);
                using HttpResponseMessage response = await _httpClient.SendAsync(request)
                    .ConfigureAwait(false);

                response.EnsureSuccessStatusCode();
                return response.Content.Headers.ContentLength ?? -1;
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>
        /// 解析下载文件名。优先使用响应头 Content-Disposition，其次从 URL 路径提取，
        /// 最后回退到 "download"。
        /// </summary>
        /// <param name="url">文件链接</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>解析出的文件名</returns>
        public async Task<string> ResolveFileNameAsync(
            string url,
            CancellationToken cancellationToken = default)
        {
            // 优先从 URL 路径解析
            string? urlFileName = UrlValidator.TryGetFileNameFromUrl(url);

            // 尝试通过 HEAD 请求获取 Content-Disposition
            try
            {
                using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Head, url);
                using HttpResponseMessage response = await _httpClient.SendAsync(
                    request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (response.IsSuccessStatusCode &&
                    response.Content.Headers.ContentDisposition != null)
                {
                    string? dispFileName = response.Content.Headers.ContentDisposition.FileName;
                    if (!string.IsNullOrWhiteSpace(dispFileName))
                    {
                        // Content-Disposition 文件名可能带引号
                        return dispFileName.Trim('"');
                    }
                }
            }
            catch
            {
                // HEAD 请求失败时回退到 URL 解析
            }

            // 回退: URL 解析结果，或默认名
            return !string.IsNullOrWhiteSpace(urlFileName) ? urlFileName : "download";
        }

        /// <summary>
        /// 释放 HttpClient（仅释放内部创建的实例）。
        /// </summary>
        public void Dispose()
        {
            if (_ownsClient)
                _httpClient?.Dispose();
        }

        /// <summary>
        /// 展开异常链，返回 "外层 → 内层 → 最内层" 的完整消息。
        /// </summary>
        private static string UnwrapException(Exception ex)
        {
            List<string> messages = new(4);
            Exception? current = ex;
            while (current != null)
            {
                string msg = current.Message;
                if (messages.Count == 0 || messages[^1] != msg)
                    messages.Add(msg);

                current = current.InnerException;
            }
            return string.Join(" → ", messages);
        }
    }
}
