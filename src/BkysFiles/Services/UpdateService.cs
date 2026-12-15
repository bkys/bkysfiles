using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace BkysFiles.Services;

public sealed class ReleaseInfo
{
    public Version Version { get; init; } = new(0, 0);

    public string Tag { get; init; } = string.Empty;

    public string Notes { get; init; } = string.Empty;

    public string HtmlUrl { get; init; } = string.Empty;

    public string AssetUrl { get; init; } = string.Empty;

    public string AssetName { get; init; } = string.Empty;

    public long AssetSize { get; init; }
}

/// <summary>GitHub 发布页版本检测、更新包下载与替换重启。</summary>
public sealed class UpdateService
{
    private const string OwnerRepo = "bkys/bkysfiles";

    /// <summary>GitHub 加速代理，在原始链接前拼接即可加速下载。</summary>
    private const string AccelPrefix = "https://gh-proxy.com/";

    private static readonly HttpClient Client = CreateClient();

    private static readonly HttpClient DownloadClient = CreateDownloadClient();

    public static Version CurrentVersion =>
        typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 5, 0);

    public static string CurrentVersionText
    {
        get
        {
            var version = CurrentVersion;
            return new Version(version.Major, version.Minor, Math.Max(version.Build, 0)).ToString();
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("bkysfiles-updater");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static HttpClient CreateDownloadClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("bkysfiles-updater");
        return client;
    }

    /// <summary>查询 GitHub 最新正式发布版本，失败返回 null。</summary>
    public static async Task<ReleaseInfo?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await Client.GetAsync(
                $"https://api.github.com/repos/{OwnerRepo}/releases/latest", cancellationToken);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = document.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagElement)
                ? tagElement.GetString() ?? string.Empty
                : string.Empty;

            var versionText = tag.TrimStart('v', 'V');
            if (!Version.TryParse(versionText, out var parsed)) return null;

            var version = new Version(
                parsed.Major,
                parsed.Minor,
                Math.Max(parsed.Build, 0),
                Math.Max(parsed.Revision, 0));

            var notes = root.TryGetProperty("body", out var bodyElement)
                ? bodyElement.GetString() ?? string.Empty
                : string.Empty;

            var htmlUrl = root.TryGetProperty("html_url", out var htmlElement)
                ? htmlElement.GetString() ?? string.Empty
                : string.Empty;

            var assetUrl = string.Empty;
            var assetName = string.Empty;
            long assetSize = 0;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var nameElement)
                        ? nameElement.GetString() ?? string.Empty
                        : string.Empty;
                    if (name.Length == 0) continue;

                    var isZip = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                    var isExe = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                    if (!isZip && !isExe) continue;

                    var url = asset.TryGetProperty("browser_download_url", out var urlElement)
                        ? urlElement.GetString() ?? string.Empty
                        : string.Empty;
                    if (url.Length == 0) continue;

                    assetUrl = url;
                    assetName = name;
                    if (asset.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var size))
                    {
                        assetSize = size;
                    }

                    // 优先选择 Windows 更新包
                    if (isZip) break;
                }
            }

            return new ReleaseInfo
            {
                Version = version,
                Tag = tag,
                Notes = notes,
                HtmlUrl = htmlUrl,
                AssetUrl = assetUrl,
                AssetName = assetName,
                AssetSize = assetSize
            };
        }
        catch
        {
            return null;
        }
    }

    private static async Task DownloadToFileAsync(
        string url,
        string path,
        long knownSize,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await DownloadClient.GetAsync(
            url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? knownSize;

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = File.Create(path);

        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            if (total > 0) progress?.Report(Math.Min(100, received * 100.0 / total));
        }
    }

    /// <summary>下载更新包并返回可执行文件路径（zip 会自动解压）。</summary>
    public static async Task<string> DownloadAsync(
        ReleaseInfo release,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(release.AssetUrl))
        {
            throw new InvalidOperationException("发布页未提供可下载的更新包");
        }

        var folder = Path.Combine(Path.GetTempPath(), "bkysfiles_update");
        Directory.CreateDirectory(folder);

        var assetName = string.IsNullOrEmpty(release.AssetName)
            ? $"bkysfiles-{release.Tag}.zip"
            : release.AssetName;
        var assetPath = Path.Combine(folder, assetName);

        // 优先使用加速代理，失败后回退到 GitHub 原始地址
        var acceleratedUrl = AccelPrefix + release.AssetUrl;
        Exception? lastError = null;

        foreach (var url in new[] { acceleratedUrl, release.AssetUrl })
        {
            try
            {
                await DownloadToFileAsync(url, assetPath, release.AssetSize, progress, cancellationToken);
                lastError = null;
                break;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                try
                {
                    if (File.Exists(assetPath)) File.Delete(assetPath);
                }
                catch
                {
                    // 删除残留文件失败时忽略
                }
            }
        }

        if (lastError is not null) throw lastError;

        progress?.Report(100);

        if (!assetPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return assetPath;

        var extractFolder = Path.Combine(folder, "extracted");
        if (Directory.Exists(extractFolder)) Directory.Delete(extractFolder, true);
        ZipFile.ExtractToDirectory(assetPath, extractFolder, true);

        var exe = Directory.EnumerateFiles(extractFolder, "*.exe", SearchOption.AllDirectories)
            .OrderBy(path => string.Equals(
                Path.GetFileName(path), "bkysfiles.exe", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .FirstOrDefault();

        return exe ?? throw new InvalidOperationException("更新包中未找到可执行文件");
    }

    /// <summary>退出当前进程后由后台脚本替换可执行文件并重新启动。</summary>
    public static void ApplyUpdate(string newExePath)
    {
        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(currentExe) || !File.Exists(newExePath)) return;

        var folder = Path.Combine(Path.GetTempPath(), "bkysfiles_update");
        Directory.CreateDirectory(folder);

        // 只等待当前实例退出（避免其他同名实例导致永远等待），
        // 复制失败时重试并记录日志，方便定位权限或杀毒软件占用问题。
        var script =
            "$ErrorActionPreference = 'Continue'\n" +
            $"$logDir = '{Escape(folder)}'\n" +
            "New-Item -ItemType Directory -Path $logDir -Force | Out-Null\n" +
            "$log = Join-Path $logDir 'update.log'\n" +
            "function Write-Log($message) {\n" +
            "    Add-Content -LiteralPath $log -Value (\"[{0}] {1}\" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $message)\n" +
            "}\n" +
            $"$pidToWait = {Environment.ProcessId}\n" +
            "Write-Log ('更新程序启动，等待进程退出 PID=' + $pidToWait)\n" +
            "for ($i = 0; $i -lt 240; $i++) {\n" +
            "    if ($null -eq (Get-Process -Id $pidToWait -ErrorAction SilentlyContinue)) { break }\n" +
            "    Start-Sleep -Milliseconds 500\n" +
            "}\n" +
            "Start-Sleep -Milliseconds 800\n" +
            $"$source = '{Escape(newExePath)}'\n" +
            $"$target = '{Escape(currentExe)}'\n" +
            "Write-Log ('源文件=' + $source)\n" +
            "Write-Log ('目标文件=' + $target)\n" +
            "Write-Log ('源文件存在=' + (Test-Path -LiteralPath $source))\n" +
            "try { Write-Log ('原版本=' + (Get-Item -LiteralPath $target).VersionInfo.FileVersion) } catch { }\n" +
            "try { Write-Log ('新版本=' + (Get-Item -LiteralPath $source).VersionInfo.FileVersion) } catch { }\n" +
            "$copied = $false\n" +
            "$lastError = ''\n" +
            "for ($i = 0; $i -lt 40; $i++) {\n" +
            "    try {\n" +
            "        Copy-Item -LiteralPath $source -Destination $target -Force -ErrorAction Stop\n" +
            "        $copied = $true\n" +
            "        break\n" +
            "    } catch {\n" +
            "        $lastError = $_.Exception.Message\n" +
            "        Start-Sleep -Milliseconds 750\n" +
            "    }\n" +
            "}\n" +
            "if ($copied) {\n" +
            "    Write-Log '复制完成，准备重启'\n" +
            "    for ($i = 0; $i -lt 10; $i++) {\n" +
            "        try {\n" +
            "            Start-Process -FilePath $target -WorkingDirectory (Split-Path -LiteralPath $target) -ErrorAction Stop\n" +
            "            Write-Log '已重新启动'\n" +
            "            break\n" +
            "        } catch {\n" +
            "            Write-Log ('重启失败：' + $_.Exception.Message)\n" +
            "            Start-Sleep -Milliseconds 700\n" +
            "        }\n" +
            "    }\n" +
            "} else {\n" +
            "    Write-Log ('复制失败：' + $lastError)\n" +
            "    try {\n" +
            "        Add-Type -AssemblyName System.Windows.Forms\n" +
            "        [System.Windows.Forms.MessageBox]::Show(\"自动更新失败：$lastError`n`n请关闭程序后手动替换，或以管理员身份运行后重试。\", 'bkysfiles 更新', 'OK', 'Error') | Out-Null\n" +
            "    } catch { }\n" +
            "}\n";

        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand {encoded}")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }

    private static string Escape(string value) => value.Replace("'", "''");
}
