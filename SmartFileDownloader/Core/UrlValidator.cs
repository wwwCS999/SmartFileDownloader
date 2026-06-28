using System;

namespace SmartFileDownloader.Core
{
    /// <summary>
    /// URL 验证器，提供下载链接的合法性校验与文件名解析。
    /// </summary>
    public static class UrlValidator
    {
        /// <summary>
        /// 校验 URL 是否合法且支持下载。
        /// </summary>
        /// <param name="url">待校验的 URL 字符串</param>
        /// <param name="errorMessage">校验失败时的错误描述</param>
        /// <returns>合法返回 true，否则返回 false</returns>
        public static bool IsValidUrl(string url, out string errorMessage)
        {
            errorMessage = string.Empty;

            // 1. 空值检查
            if (string.IsNullOrWhiteSpace(url))
            {
                errorMessage = "URL 不能为空。";
                return false;
            }

            // 2. 格式检查
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri))
            {
                errorMessage = "URL 格式不正确，请输入合法的网络地址。";
                return false;
            }

            // 3. 协议检查 —— 仅允许 HTTP/HTTPS
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                errorMessage = $"不支持的协议 \"{uri.Scheme}\"，仅支持 HTTP 和 HTTPS。";
                return false;
            }

            // 4. 主机名检查
            if (string.IsNullOrEmpty(uri.Host))
            {
                errorMessage = "URL 缺少主机名，无法定位服务器。";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 尝试从 URL 路径中提取文件名。
        /// 若路径不以文件名结尾（如纯域名或目录），返回 null。
        /// </summary>
        /// <param name="url">下载链接</param>
        /// <returns>解析出的文件名；无法解析时返回 null</returns>
        public static string? TryGetFileNameFromUrl(string url)
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri))
                return null;

            string path = uri.AbsolutePath;

            // 去掉末尾斜杠
            path = path.TrimEnd('/');

            if (string.IsNullOrEmpty(path))
                return null;

            int lastSlash = path.LastIndexOf('/');
            string segment = lastSlash >= 0 ? path.Substring(lastSlash + 1) : path;

            // 对 URL 编码的字符做解码（如 %20 → 空格）
            string decoded = Uri.UnescapeDataString(segment);

            return string.IsNullOrWhiteSpace(decoded) ? null : decoded;
        }

        /// <summary>
        /// 校验保存目录是否存在；不存在时尝试创建。
        /// </summary>
        /// <param name="directoryPath">目录路径</param>
        /// <param name="errorMessage">校验失败时的错误描述</param>
        /// <returns>目录可用返回 true，否则返回 false</returns>
        public static bool ValidateSaveDirectory(string directoryPath, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(directoryPath))
            {
                errorMessage = "保存目录不能为空，请先选择目标文件夹。";
                return false;
            }

            try
            {
                if (!System.IO.Directory.Exists(directoryPath))
                {
                    System.IO.Directory.CreateDirectory(directoryPath);
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = $"无法访问或创建保存目录: {ex.Message}";
                return false;
            }
        }
    }
}
