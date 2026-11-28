using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace YTLauncher.Boot
{
    /// <summary>
    /// 引导程序：.NET Framework 4.8（Win10/11 自带）。
    /// 单个 exe，内嵌启动器本体；缺 .NET 桌面运行时时下载到 exe 同目录的 runtime/。
    /// </summary>
    internal static class Program
    {
        private const string EmbeddedApp = "YTLauncher.App.exe";
        private const string RuntimeFolder = "runtime";

        private const string DownloadPage = "https://dotnet.microsoft.com/download/dotnet/10.0";

        [STAThread]
        private static void Main()
        {
            EnableModernTls();

            var baseDir = AppDomain.CurrentDomain.BaseDirectory;

            // 运行时统一放用户目录，不放在 exe 旁边，避免污染程序目录、也避免权限问题
            var runtimeDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "YTLauncher", RuntimeFolder);

            string appPath;
            try
            {
                appPath = ExtractApp();
            }
            catch (Exception ex)
            {
                EnsureVisualStyles();
                MessageBox.Show("释放启动器失败：" + ex.Message,
                    "YT Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // 1. 系统装过就直接用
            var systemDotnet = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");

            if (HasDesktopRuntime(systemDotnet))
            {
                Launch(appPath, systemDotnet, baseDir);
                return;
            }

            // 2. 系统里或用户目录里都没有 → 询问安装方式
            if (!HasDesktopRuntime(runtimeDir))
            {
                EnsureVisualStyles();
                var arch = IsArm64() ? "arm64" : "x64";

                var choice = MessageBox.Show(
                    "启动器需要 .NET 10 桌面运行时（.NET 8 / 9 都不够）。\n\n" +
                    "【是】安装到系统\n" +
                    "    所有用户都能用，会出现在「应用和功能」里\n" +
                    "    需要管理员权限（会弹 UAC），约 60 MB\n\n" +
                    "【否】只给当前用户\n" +
                    "    解压到 " + runtimeDir + "\n" +
                    "    不需要管理员权限，约 40 MB，不写注册表\n\n" +
                    "【取消】退出",
                    "YT Launcher", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                if (choice == DialogResult.Cancel) return;

                if (choice == DialogResult.Yes)
                {
                    if (!TryInstallSystemWide(arch))
                    {
                        var fallback = MessageBox.Show(
                            "系统安装没有完成（可能取消了管理员授权）。\n要改为只给当前用户下载运行时吗？",
                            "YT Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                        if (fallback != DialogResult.Yes) return;
                        if (!DownloadAndExtract(runtimeDir, arch)) return;
                    }
                }
                else
                {
                    if (!DownloadAndExtract(runtimeDir, arch)) return;
                }
            }

            var dotnetRoot = HasDesktopRuntime(systemDotnet) ? systemDotnet : runtimeDir;
            Launch(appPath, dotnetRoot, baseDir);
        }

        /// <summary>
        /// .NET Framework 4.8 默认协议随系统设置，部分机器只开了 TLS 1.0/1.1，
        /// 连 aka.ms 会直接报「未能创建 SSL/TLS 安全通道」。这里强制开 1.2 / 1.3。
        /// </summary>
        private static void EnableModernTls()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch (Exception) { }

            try
            {
                // TLS 1.3 在 net48 的枚举里没有，用数值加进去
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)0x3000;
            }
            catch (Exception) { }
        }

        // ---------------- 运行时管理 ----------------

        private static bool HasDesktopRuntime(string dotnetRoot)
        {
            var shared = Path.Combine(dotnetRoot, "shared", "Microsoft.WindowsDesktop.App");
            if (!Directory.Exists(shared)) return false;

            foreach (var dir in Directory.GetDirectories(shared))
            {
                Version v;
                if (Version.TryParse(Path.GetFileName(dir), out v) && v.Major >= 10)
                    return true;
            }

            return false;
        }

        /// <summary>解压后的完整性校验：hostfxr + WPF 程序集缺一不可。</summary>
        private static bool VerifyRuntime(string dir)
        {
            var fxrDir = Path.Combine(dir, "host", "fxr");
            var hasHostFxr = Directory.Exists(fxrDir) &&
                             Directory.GetFiles(fxrDir, "hostfxr.dll", SearchOption.AllDirectories).Length > 0;

            var wpfDir = Path.Combine(dir, "shared", "Microsoft.WindowsDesktop.App");
            var hasWpf = Directory.Exists(wpfDir) && Directory.GetDirectories(wpfDir).Any(d =>
                File.Exists(Path.Combine(d, "PresentationFramework.dll")));

            return hasHostFxr && hasWpf;
        }

        /// <summary>下载官方安装包并以管理员权限静默安装（会弹 UAC）。窗口全程不关。</summary>
        private static bool TryInstallSystemWide(string arch)
        {
            var url = "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-" + arch + ".exe";
            var temp = Path.Combine(Path.GetTempPath(), "yt-dotnet-runtime-" + arch + ".exe");

            var error = "";

            using (var form = new ProgressForm("正在下载 .NET 运行时安装包…"))
            {
                form.Show();
                Application.DoEvents();

                if (!DownloadFileWithProgress(url, temp, form, out error))
                {
                    if (form.Cancelled) return false;
                }
                else
                {
                    form.SetBusy("正在安装，可能会弹出管理员授权…");

                    try
                    {
                        var psi = new ProcessStartInfo(temp, "/install /quiet /norestart")
                        {
                            UseShellExecute = true,
                            Verb = "runas"
                        };

                        using (var process = Process.Start(psi))
                        {
                            if (process == null)
                            {
                                error = "安装程序没有启动";
                            }
                            else
                            {
                                process.WaitForExit(300000);
                                var code = process.HasExited ? process.ExitCode : -1;

                                try { File.Delete(temp); } catch (Exception) { }

                                // 0 = 成功，3010 = 需要重启
                                if (code == 0 || code == 3010) return true;

                                error = "安装程序退出码 " + code;
                            }
                        }
                    }
                    catch (System.ComponentModel.Win32Exception ex)
                    {
                        // 1223 = 用户在 UAC 里点了「否」
                        error = ex.NativeErrorCode == 1223 ? "" : ex.Message;
                    }
                    catch (Exception ex)
                    {
                        error = ex.Message;
                    }
                }
            }

            if (!string.IsNullOrEmpty(error)) ShowError(error, DownloadPage);
            return false;
        }

        private static bool DownloadFileWithProgress(string url, string dest, ProgressForm form, out string error)
        {
            error = "";

            try
            {
                using (var client = new WebClient())
                {
                    client.DownloadProgressChanged += (s, e) =>
                        form.SetProgress(e.ProgressPercentage, e.BytesReceived, e.TotalBytesToReceive);

                    var failed = "";
                    client.DownloadFileCompleted += (s, e) =>
                    {
                        if (e.Cancelled) return;
                        if (e.Error != null) failed = e.Error.Message;
                    };

                    client.DownloadFileAsync(new Uri(url), dest);

                    while (client.IsBusy)
                    {
                        Application.DoEvents();

                        if (form.Cancelled)
                        {
                            try { client.CancelAsync(); } catch (Exception) { }
                        }

                        Thread.Sleep(50);
                    }

                    if (form.Cancelled) return false;

                    if (!string.IsNullOrEmpty(failed))
                    {
                        error = failed;
                        return false;
                    }

                    return File.Exists(dest) && new FileInfo(dest).Length > 1024 * 1024;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool DownloadAndExtract(string runtimeDir, string arch)
        {
            // 想用镜像的话，设置环境变量 YT_DOTNET_URL 指向完整 zip 地址
            var url = Environment.GetEnvironmentVariable("YT_DOTNET_URL");
            if (string.IsNullOrWhiteSpace(url))
                url = "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-" + arch + ".zip";

            var tempZip = Path.Combine(Path.GetTempPath(), "yt-dotnet-runtime.zip");
            var tempDir = runtimeDir + ".tmp";

            try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch (Exception) { }

            var error = "";

            using (var form = new ProgressForm("正在下载 .NET 运行时…"))
            {
                form.Show();
                Application.DoEvents();

                if (!DownloadFileWithProgress(url, tempZip, form, out error))
                {
                    if (form.Cancelled) return false;
                }
                else
                {
                    form.SetBusy("正在解压并校验…");

                    try
                    {
                        if (new FileInfo(tempZip).Length < 30L * 1024 * 1024)
                            throw new InvalidDataException("下载的文件不完整（体积异常小），可能网络中断了");

                        if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                        Directory.CreateDirectory(tempDir);
                        ZipFile.ExtractToDirectory(tempZip, tempDir);

                        if (!VerifyRuntime(tempDir))
                            throw new InvalidDataException("解压后缺少关键文件（hostfxr.dll 或 WPF 程序集），下载可能已损坏");

                        // 校验通过才替换，避免留下半成品
                        if (Directory.Exists(runtimeDir)) Directory.Delete(runtimeDir, true);
                        Directory.Move(tempDir, runtimeDir);

                        try { File.Delete(tempZip); } catch (Exception) { }
                        return true;
                    }
                    catch (Exception ex)
                    {
                        try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch (Exception) { }
                        error = ex is InvalidDataException ? ex.Message : "解压失败：" + ex.Message;
                    }
                }
            }

            return ShowError(error, url);
        }

        private static bool ShowError(string message, string url)
        {
            var answer = MessageBox.Show(
                "下载运行时失败：" + message + "\n\n" +
                "可以手动安装后再打开启动器：\n" + DownloadPage + "\n\n" +
                "要现在打开下载页面吗？",
                "YT Launcher", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

            if (answer == DialogResult.Yes)
            {
                try { Process.Start(DownloadPage); }
                catch (Exception) { }
            }

            return false;
        }

        private static bool _visualStyles;

        /// <summary>只有需要弹窗时才初始化 WinForms 视觉样式；正常启动路径不加载 WinForms。</summary>
        private static void EnsureVisualStyles()
        {
            if (_visualStyles) return;
            _visualStyles = true;
            try { Application.EnableVisualStyles(); } catch (Exception) { }
        }

        private static string ExtractApp()
        {
            var cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "YTLauncher", "app");
            Directory.CreateDirectory(cacheDir);

            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedApp))
            {
                if (stream == null) throw new InvalidOperationException("exe 里没有找到启动器本体");

                var length = stream.Length;

                // 缓存里已有同样大小的副本就直接复用：不读资源、不哈希、不写盘
                try
                {
                    foreach (var cached in Directory.GetFiles(cacheDir, "YTLauncher.App-*.exe"))
                    {
                        if (new FileInfo(cached).Length == length) return cached;
                    }
                }
                catch (Exception)
                {
                    // 枚举失败就当没有缓存，继续走完整流程
                }

                // 没有缓存才流式哈希命名（不再整块读进内存再 ToArray 双拷贝）
                string hash;

                using (var sha = SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "")
                        .Substring(0, 12).ToLowerInvariant();

                var target = Path.Combine(cacheDir, "YTLauncher.App-" + hash + ".exe");
                if (File.Exists(target)) return target;

                var temp = target + ".tmp";

                stream.Position = 0;
                using (var output = File.Create(temp))
                    stream.CopyTo(output);

                // net48 的 File.Move 没有覆盖重载
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);

                CleanupOldCopies(cacheDir, Path.GetFileName(target));
                return target;
            }
        }

        /// <summary>清掉旧版本的副本，正在运行的会被系统锁住，忽略即可。</summary>
        private static void CleanupOldCopies(string cacheDir, string keep)
        {
            try
            {
                foreach (var file in Directory.GetFiles(cacheDir, "YTLauncher.App-*.exe"))
                {
                    if (string.Equals(Path.GetFileName(file), keep, StringComparison.OrdinalIgnoreCase))
                        continue;

                    try { File.Delete(file); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }

        private static bool IsArm64()
        {
            var arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "";
            return arch.Equals("ARM64", StringComparison.OrdinalIgnoreCase);
        }

        private static void Launch(string appPath, string runtimeDir, string baseDir)
        {
            try
            {
                var psi = new ProcessStartInfo(appPath)
                {
                    UseShellExecute = false,
                    WorkingDirectory = baseDir
                };

                psi.EnvironmentVariables["DOTNET_ROOT"] = runtimeDir;

                // 让 app 把崩溃日志写到启动器 exe 旁边，而不是 AppData
                psi.EnvironmentVariables["YT_LAUNCHER_HOME"] = baseDir;
                psi.EnvironmentVariables["PATH"] = runtimeDir + ";" +
                    (Environment.GetEnvironmentVariable("PATH") ?? "");

                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动失败：" + ex.Message,
                    "YT Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>进度窗口：百分比 + 已下载/总大小。</summary>
        private sealed class ProgressForm : Form
        {
            private readonly Label _label;
            private readonly ProgressBar _bar;
            private readonly Button _cancel;

            public bool HasError { get; private set; }
            public bool Cancelled { get; private set; }
            public string ErrorMessage { get; private set; }

            public ProgressForm(string text)
            {
                Text = "YT Launcher";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                StartPosition = FormStartPosition.CenterScreen;
                ClientSize = new Size(400, 148);
                ControlBox = false;
                TopMost = true;

                _label = new Label
                {
                    Text = text,
                    AutoSize = false,
                    Bounds = new Rectangle(16, 16, 368, 24)
                };

                _bar = new ProgressBar
                {
                    Bounds = new Rectangle(16, 52, 368, 20),
                    Minimum = 0,
                    Maximum = 100
                };

                _cancel = new Button
                {
                    Text = "取消",
                    Bounds = new Rectangle(316, 84, 68, 28),
                    FlatStyle = FlatStyle.System
                };

                _cancel.Click += (s, e) =>
                {
                    Cancelled = true;
                    _label.Text = "正在取消…";
                    _cancel.Enabled = false;
                };

                Controls.Add(_label);
                Controls.Add(_bar);
                Controls.Add(_cancel);
            }

            public void SetProgress(int percent, long received, long total)
            {
                if (percent > _bar.Value) _bar.Value = Math.Min(percent, 100);

                var receivedMb = received / 1048576d;
                var text = total > 0
                    ? string.Format("正在下载 .NET 运行时… {0}%（{1:0.0} / {2:0.0} MB）",
                        percent, receivedMb, total / 1048576d)
                    : string.Format("正在下载 .NET 运行时… {0:0.0} MB", receivedMb);

                _label.Text = text;
            }

            public void SetStatus(string text)
            {
                _label.Text = text;
                Application.DoEvents();
            }

            /// <summary>安装/解压阶段：进度条改成来回滚动，并禁用取消。</summary>
            public void SetBusy(string text)
            {
                _label.Text = text;
                _bar.Style = ProgressBarStyle.Marquee;
                _cancel.Enabled = false;
                Application.DoEvents();
            }

            public void Fail(string message)
            {
                HasError = true;
                ErrorMessage = message;
            }
        }
    }
}
