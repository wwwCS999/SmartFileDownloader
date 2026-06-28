using System;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using SmartFileDownloader.Core;
using SmartFileDownloader.Services;

namespace SmartFileDownloader
{
    public class MainForm : Form
    {
        // ── 服务 ──────────────────────────────────────────
        private readonly DownloadService _downloadService;
        private readonly LogService _logService;
        private CancellationTokenSource? _cts;

        // ── 控件 ──────────────────────────────────────────
        private Label lblUrl = null!;
        private TextBox txtUrl = null!;
        private Label lblSavePath = null!;
        private TextBox txtSavePath = null!;
        private Button btnBrowse = null!;
        private Label lblFileName = null!;
        private TextBox txtFileName = null!;
        private ProgressBar progressBar = null!;
        private Label lblPercent = null!;
        private Label lblSpeed = null!;
        private Label lblSize = null!;
        private Button btnDownload = null!;
        private Button btnCancel = null!;
        private Label lblLog = null!;
        private RichTextBox rtbLog = null!;

        public MainForm()
        {
            _downloadService = new DownloadService();
            _logService = new LogService();

            InitializeComponent();
            WireEvents();

            _logService.Info("SmartFileDownloader 已启动，等待下载任务...");
        }

        // ── 界面初始化 ──────────────────────────────────────

        private void InitializeComponent()
        {
            SuspendLayout();

            // 窗体
            Text = "SmartFileDownloader - 网络文件同步下载器";
            Size = new Size(740, 540);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(245, 245, 245);

            // URL 行
            lblUrl = NewLabel("URL:", new Point(14, 18), new Size(46, 24));
            txtUrl = new TextBox
            {
                Location = new Point(62, 16),
                Size = new Size(650, 24),
                PlaceholderText = "请输入 HTTP/HTTPS 下载链接...",
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
            };

            // 保存路径行
            lblSavePath = NewLabel("保存到:", new Point(14, 52), new Size(48, 24));
            txtSavePath = new TextBox
            {
                Location = new Point(62, 50),
                Size = new Size(558, 24),
                PlaceholderText = "选择保存目录...",
                ReadOnly = true,
                BackColor = Color.White,
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
            };
            btnBrowse = NewButton("浏览...", new Point(626, 49), new Size(86, 26));

            // 文件名行
            lblFileName = NewLabel("文件名:", new Point(14, 86), new Size(48, 24));
            txtFileName = new TextBox
            {
                Location = new Point(62, 84),
                Size = new Size(650, 24),
                ReadOnly = true,
                BackColor = Color.FromArgb(235, 235, 235),
                Text = "文件名将在下载时自动解析",
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
            };

            // 进度条区域
            progressBar = new ProgressBar
            {
                Location = new Point(14, 120),
                Size = new Size(590, 22),
                Style = ProgressBarStyle.Blocks,
                Minimum = 0,
                Maximum = 100,
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right
            };
            lblPercent = NewLabel("0%", new Point(612, 120), new Size(100, 22));

            lblSpeed = NewLabel("速度: —", new Point(14, 150), new Size(280, 20));
            lblSize = NewLabel("大小: — / —", new Point(300, 150), new Size(400, 20));

            // 按钮行
            btnDownload = new Button
            {
                Text = "开始下载",
                Location = new Point(14, 180),
                Size = new Size(120, 32),
                BackColor = Color.FromArgb(0, 122, 204),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnDownload.FlatAppearance.BorderSize = 0;

            btnCancel = new Button
            {
                Text = "取消",
                Location = new Point(144, 180),
                Size = new Size(90, 32),
                Enabled = false,
                Cursor = Cursors.Hand
            };

            // 日志区域
            lblLog = NewLabel("日志输出:", new Point(14, 222), new Size(70, 20));
            rtbLog = new RichTextBox
            {
                Location = new Point(14, 244),
                Size = new Size(700, 248),
                ReadOnly = true,
                BackColor = Color.FromArgb(30, 30, 30),
                ForeColor = Color.FromArgb(220, 220, 220),
                Font = new Font("Consolas", 9F),
                BorderStyle = BorderStyle.None,
                DetectUrls = false,
                WordWrap = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom
            };

            // 添加到窗体
            Controls.AddRange(new Control[]
            {
                lblUrl, txtUrl,
                lblSavePath, txtSavePath, btnBrowse,
                lblFileName, txtFileName,
                progressBar, lblPercent,
                lblSpeed, lblSize,
                btnDownload, btnCancel,
                lblLog, rtbLog
            });

            ResumeLayout(false);
            PerformLayout();
        }

        // ── 事件绑定 ────────────────────────────────────────

        private void WireEvents()
        {
            _logService.OnLogAdded += OnLogAdded;
            btnBrowse.Click += BtnBrowse_Click;
            btnDownload.Click += BtnDownload_Click;
            btnCancel.Click += BtnCancel_Click;
            FormClosing += MainForm_FormClosing;
        }

        // ── 按钮事件 ────────────────────────────────────────

        private void BtnBrowse_Click(object? sender, EventArgs e)
        {
            using FolderBrowserDialog dialog = new FolderBrowserDialog
            {
                Description = "选择文件保存目录",
                UseDescriptionForTitle = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                txtSavePath.Text = dialog.SelectedPath;
                _logService.Info($"保存目录已选择: {dialog.SelectedPath}");
            }
        }

        private async void BtnDownload_Click(object? sender, EventArgs e)
        {
            string url = txtUrl.Text.Trim();
            string saveDir = txtSavePath.Text.Trim();

            // 校验 URL
            if (!UrlValidator.IsValidUrl(url, out string urlError))
            {
                _logService.Error(urlError);
                MessageBox.Show(urlError, "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 校验保存目录
            if (!UrlValidator.ValidateSaveDirectory(saveDir, out string dirError))
            {
                _logService.Error(dirError);
                MessageBox.Show(dirError, "路径错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 解析文件名
            string fileName = await _downloadService.ResolveFileNameAsync(url);
            txtFileName.Text = fileName;

            string savePath = Path.Combine(saveDir, fileName);

            // 检查文件是否已存在
            if (File.Exists(savePath))
            {
                DialogResult result = MessageBox.Show(
                    $"文件 \"{fileName}\" 已存在，是否覆盖?", "文件已存在",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                if (result != DialogResult.Yes) return;
            }

            // 开始下载
            _cts = new CancellationTokenSource();
            SetUiState(true);
            ResetProgress();

            _logService.Info($"开始下载: {url}");
            _logService.Info($"保存路径: {savePath}");

            try
            {
                IProgress<DownloadProgress> progress = new Progress<DownloadProgress>(OnProgressChanged);

                await _downloadService.DownloadAsync(url, savePath, progress, _cts.Token);

                progressBar.Value = 100;
                lblPercent.Text = "100%";
                lblSpeed.Text = "速度: 完成";

                _logService.Success($"下载完成! 文件已保存至: {savePath}");
                MessageBox.Show($"文件下载成功!\n\n保存位置:\n{savePath}",
                    "下载完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (TaskCanceledException)
            {
                _logService.Info("下载已被用户取消。");
                lblSpeed.Text = "速度: 已取消";
                MessageBox.Show("下载已取消。", "取消",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (HttpRequestException ex)
            {
                _logService.Error($"网络错误: {ex.Message}");
                MessageBox.Show($"网络请求失败:\n{ex.Message}", "网络错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (IOException ex)
            {
                _logService.Error($"文件写入失败: {ex.Message}");
                MessageBox.Show($"文件写入失败:\n{ex.Message}\n\n请检查磁盘空间和权限。",
                    "写入错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                _logService.Error($"未知错误: {ex.Message}");
                MessageBox.Show($"发生未预期的错误:\n{ex.Message}", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
                SetUiState(false);
            }
        }

        private void BtnCancel_Click(object? sender, EventArgs e)
        {
            if (_cts != null && !_cts.IsCancellationRequested)
            {
                _cts.Cancel();
                btnCancel.Enabled = false;
                _logService.Info("正在取消下载...");
            }
        }

        private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            // 下载中关闭窗口时，先取消下载
            if (_cts != null && !_cts.IsCancellationRequested)
            {
                _cts.Cancel();
                // 给一点时间让异步操作收尾
                System.Threading.Thread.Sleep(200);
            }
            _downloadService.Dispose();
        }

        // ── 进度回调 ────────────────────────────────────────

        private void OnProgressChanged(DownloadProgress p)
        {
            if (progressBar.IsDisposed) return;

            progressBar.Value = Math.Min(p.Percentage, 100);
            lblPercent.Text = $"{p.Percentage}%";
            lblSpeed.Text = $"速度: {p.SpeedText}";
            lblSize.Text = $"大小: {p.DownloadedText} / {p.TotalText}";
        }

        // ── 日志回调 (跨线程安全) ────────────────────────────

        private void OnLogAdded(string line)
        {
            if (rtbLog.IsDisposed) return;

            if (rtbLog.InvokeRequired)
            {
                rtbLog.BeginInvoke(() => AppendLog(line));
            }
            else
            {
                AppendLog(line);
            }
        }

        private void AppendLog(string line)
        {
            rtbLog.AppendText(line + Environment.NewLine);
            // 自动滚动到底部
            rtbLog.SelectionStart = rtbLog.TextLength;
            rtbLog.ScrollToCaret();
        }

        // ── 辅助方法 ────────────────────────────────────────

        private void SetUiState(bool isDownloading)
        {
            txtUrl.Enabled = !isDownloading;
            btnBrowse.Enabled = !isDownloading;
            btnDownload.Enabled = !isDownloading;
            btnCancel.Enabled = isDownloading;
            if (!isDownloading) txtFileName.Text = string.Empty;
        }

        private void ResetProgress()
        {
            progressBar.Value = 0;
            lblPercent.Text = "0%";
            lblSpeed.Text = "速度: —";
            lblSize.Text = "大小: — / —";
        }

        // ── 控件工厂方法 ─────────────────────────────────────

        private static Label NewLabel(string text, Point location, Size size)
        {
            return new Label
            {
                Text = text,
                Location = location,
                Size = size,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(50, 50, 50)
            };
        }

        private static Button NewButton(string text, Point location, Size size)
        {
            return new Button
            {
                Text = text,
                Location = location,
                Size = size,
                Cursor = Cursors.Hand
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _downloadService?.Dispose();
                _cts?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
