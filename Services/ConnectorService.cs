using System.Diagnostics;
using System.Text.Json;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Models.Notification;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArkClassIsland.Services;

/// <summary>后台轮询服务：注册设备、周期心跳+性能上报、执行网页端下发的指令。</summary>
public class ConnectorService : BackgroundService
{
    private readonly ConnectorConfig _config;
    private readonly ServerClient _client;
    private readonly SettingsBridge _settings;
    private readonly IServiceProvider _services;

    // 运行状态（供 GUI 设置页展示）
    public static DateTimeOffset? LastHeartbeatOkUtc { get; private set; }
    public static string LastError { get; private set; } = "";
    public static bool IsRegistered { get; private set; }
    /// <summary>当前绑定的方舟账号；空 = 未绑定。</summary>
    public static string Owner { get; private set; } = "";
    public static bool IsBound => Owner.Length > 0;
    /// <summary>最近一次生成的授权地址（供设置页复制/重开）。</summary>
    public static string BindUrl { get; private set; } = "";
    /// <summary>设置页手动检测绑定状态后同步到静态状态。</summary>
    public static void SyncOwner(string owner) { Owner = owner ?? ""; }

    private DateTime _lastBindPromptUtc = DateTime.MinValue;

    public ConnectorService(ConnectorConfig config, ServerClient client, SettingsBridge settings, IServiceProvider services)
    {
        _config = config;
        _client = client;
        _settings = settings;
        _services = services;
    }

    /// <summary>延迟解析指定类型的通知提供方（避免与 IHostedService 启动序列产生循环依赖）。</summary>
    private T? GetProvider<T>() where T : NotificationProviderBase =>
        _services.GetServices<IHostedService>().OfType<T>().FirstOrDefault();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(8), stoppingToken); // 等待主程序完成启动

        // 注册（失败则持续重试）
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await _client.RegisterAsync()) { IsRegistered = true; LastError = ""; break; }
                LastError = "注册失败：服务器未返回有效响应";
            }
            catch (Exception ex) { LastError = "注册异常：" + ex.Message; }
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
        }

        // 启动后主动上报一次硬件信息
        _ = Task.Run(async () =>
        {
            try { await _client.ReportHardwareAsync(HardwareInfo.Collect()); } catch { }
        }, stoppingToken);

        // 账号绑定：首次启用 / 被解绑后，引导用户用方舟账号完成 OAuth 授权
        Owner = _config.Owner;
        if (!IsBound) await PromptBindingAsync(openBrowser: true);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var resp = await _client.HeartbeatAsync(HardwareInfo.GetPerfSnapshot());
                if (resp != null)
                {
                    LastHeartbeatOkUtc = DateTimeOffset.Now;
                    LastError = "";
                    await ApplyOwnerAsync(resp.Value);
                    // 未绑定设备服务端不会下发指令，本地同样不执行
                    if (IsBound) await HandleCommandsAsync(resp.Value);
                }
                else
                {
                    LastError = "心跳失败：服务器返回错误（可能令牌失效，可尝试在设置页重新注册）";
                }
            }
            catch (Exception ex) { LastError = "心跳异常：" + ex.Message; }

            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(2, _config.HeartbeatSeconds)), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>从心跳/注册响应同步绑定账号，并在状态变化时提示用户。</summary>
    private async Task ApplyOwnerAsync(JsonElement resp)
    {
        if (!resp.TryGetProperty("owner", out var o) || o.ValueKind != JsonValueKind.String) return;
        var owner = o.GetString() ?? "";
        if (owner == Owner) return;

        var firstBind = Owner.Length == 0 && owner.Length > 0;
        Owner = owner;
        _config.Owner = owner;
        _config.Save();

        if (firstBind)
        {
            await NotifyAsync("账号绑定成功", $"本机已绑定到方舟账号 {owner}，现在可以在方舟后台管理这台设备。");
        }
        else if (owner.Length == 0)
        {
            await NotifyAsync("设备已解绑", "管理员解除了本机的账号绑定，需要重新用方舟账号授权后才能继续接收指令。");
            await PromptBindingAsync(openBrowser: false);
        }
        else
        {
            await NotifyAsync("账号已变更", $"本机现在绑定到方舟账号 {owner}。");
        }
    }

    /// <summary>引导用户完成 OAuth 授权：生成授权链接并提醒；首次自动打开浏览器。</summary>
    private async Task PromptBindingAsync(bool openBrowser)
    {
        if (IsBound) return;
        if ((DateTime.UtcNow - _lastBindPromptUtc).TotalMinutes < 5) return;
        _lastBindPromptUtc = DateTime.UtcNow;
        try
        {
            var url = await _client.BindInitAsync();
            if (!string.IsNullOrEmpty(url)) BindUrl = url;
        }
        catch (Exception ex)
        {
            LastError = "绑定引导失败：" + ex.Message;
            return;
        }
        await NotifyAsync("需要绑定方舟账号", "这台电脑还没有绑定账号。请打开浏览器，用你的方舟账号完成授权；之后可在插件设置页里重新发起。");
        if (openBrowser && !_config.BindPrompted && BindUrl.Length > 0)
        {
            try
            {
                Process.Start(new ProcessStartInfo(BindUrl) { UseShellExecute = true });
                _config.BindPrompted = true;
                _config.Save();
            }
            catch { /* 打不开浏览器时用户可去设置页手动点 */ }
        }
    }

    /// <summary>默认内部提示走「账号绑定」渠道。受总开关与绑定提醒开关控制。</summary>
    private async Task NotifyAsync(string title, string body)
    {
        if (!_config.NotificationsEnabled || !_config.BindingNotificationEnabled) return;
        try { await ShowNotificationAsync<BindingNotificationProvider>(title, body, 10, false); } catch { }
    }

    private async Task HandleCommandsAsync(JsonElement resp)
    {
        if (!resp.TryGetProperty("commands", out var cmds) || cmds.ValueKind != JsonValueKind.Array) return;
        foreach (var cmd in cmds.EnumerateArray())
        {
            var id = cmd.GetProperty("id").GetInt64();
            var type = cmd.GetProperty("type").GetString() ?? "";
            var payload = cmd.TryGetProperty("payload", out var pl) && pl.ValueKind == JsonValueKind.String
                ? pl.GetString() ?? "{}" : "{}";
            try
            {
                var result = await ExecuteCommandAsync(type, payload);
                await SafeAck(id, true, result);
            }
            catch (Exception ex)
            {
                await SafeAck(id, false, ex.Message);
            }
        }
    }

    private async Task SafeAck(long id, bool ok, string result)
    {
        try { await _client.AckAsync(id, ok, result); } catch { }
    }

    /// <summary>构建强调通知请求（Core.NotificationRequest，由提供方实例发送以携带 ProviderGuid）。</summary>
    public static NotificationRequest BuildEmphasisRequest(string title, string body, int durationSeconds, bool speech)
    {
        var duration = TimeSpan.FromSeconds(Math.Clamp(durationSeconds, 1, 300));
        var speechText = string.IsNullOrWhiteSpace(body) ? title : $"{title}。{body}";
        return new NotificationRequest
        {
            MaskContent = NotificationContent.CreateTwoIconsMask(title,
                "", "", false, c =>
                {
                    c.Duration = duration;
                    c.IsSpeechEnabled = speech;
                    c.SpeechContent = speechText;
                }),
            OverlayContent = NotificationContent.CreateSimpleTextContent(body, c =>
            {
                c.Duration = duration;
                c.IsSpeechEnabled = speech;
                c.SpeechContent = speechText;
            })
        };
    }

    private async Task<string> ExecuteCommandAsync(string type, string payloadJson)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson);
        var p = doc.RootElement;

        switch (type)
        {
            case "notify":
            {
                var title = p.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                var body = p.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                var duration = p.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetInt32() : 10;
                var speech = p.TryGetProperty("speech", out var s) && s.ValueKind == JsonValueKind.True;
                await ShowEmphasisNotificationAsync(title, body, duration, speech);
                return "已显示强调通知";
            }
            case "get-hardware":
            {
                var hw = HardwareInfo.Collect();
                await _client.ReportHardwareAsync(hw);
                return "已上报硬件信息";
            }
            case "get-perf":
                return JsonSerializer.Serialize(HardwareInfo.GetPerfSnapshot());
            case "screenshot":
            {
                // 仅网页端点击「立即截图」产生此指令；绝不在心跳中自动截图
                var png = await Task.Run(() => ScreenCapture.CapturePng());
                var shotId = await _client.UploadScreenshotAsync(png);
                return $"截图已上传（#{shotId}，{png.Length / 1024} KB）";
            }
            case "set-text":
            {
                var text = p.TryGetProperty("text", out var tx) && tx.ValueKind == JsonValueKind.String
                    ? tx.GetString() ?? "" : "";
                if (text.Length > 2000) text = text.Substring(0, 2000);
                ArkTextStore.Set(text);
                _config.UiText = text;
                _config.Save();
                return string.IsNullOrWhiteSpace(text) ? "文字已清空" : "文字已更新";
            }
            case "send-file":
            {
                // 网页端上传的文件：凭一次性令牌下载，保存到当前用户桌面。
                var token = p.TryGetProperty("token", out var pt) && pt.ValueKind == JsonValueKind.String
                    ? pt.GetString() ?? "" : "";
                var relUrl = p.TryGetProperty("url", out var pu) && pu.ValueKind == JsonValueKind.String
                    ? pu.GetString() ?? "" : "";
                if (token.Length == 0 || relUrl.Length == 0)
                    throw new InvalidOperationException("文件指令缺少下载令牌");
                // 只接受本服务端域名下的相对路径，避免指令被诱导去访问任意 URL
                if (!relUrl.StartsWith("/iot/classisland/file.php", StringComparison.Ordinal))
                    throw new InvalidOperationException("文件下载地址非法");
                var url = ConnectorConfig.DefaultServerUrl + relUrl;
                var (name, bytes) = await _client.DownloadFileAsync(url);
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(desktop)) desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                if (string.IsNullOrEmpty(desktop)) throw new InvalidOperationException("无法定位桌面目录");
                Directory.CreateDirectory(desktop);
                var safeName = SanitizeFileName(name);
                var target = Path.Combine(desktop, safeName);
                // 重名处理：name (1).ext、name (2).ext …
                var baseName = Path.GetFileNameWithoutExtension(safeName);
                var ext = Path.GetExtension(safeName);
                var i = 1;
                while (File.Exists(target))
                {
                    target = Path.Combine(desktop, $"{baseName} ({i}){ext}");
                    i++;
                    if (i > 999) throw new InvalidOperationException("桌面同名文件过多");
                }
                File.WriteAllBytes(target, bytes);
                if (_config.NotificationsEnabled && _config.FileNotificationEnabled)
                {
                    try { await ShowNotificationAsync<FileTransferNotificationProvider>("文件已送达桌面", $"已保存：{Path.GetFileName(target)}（{bytes.Length / 1024} KB）", 10, false); } catch { }
                }
                return $"已保存到桌面：{Path.GetFileName(target)}（{bytes.Length / 1024} KB）";
            }
            case "get-plan":
                return JsonSerializer.Serialize(TimetableService.GetToday(_services));
            case "swap-lessons":
            {
                var a = p.TryGetProperty("a", out var pa) && pa.ValueKind == JsonValueKind.Number ? pa.GetInt32() : -1;
                var b = p.TryGetProperty("b", out var pb) && pb.ValueKind == JsonValueKind.Number ? pb.GetInt32() : -1;
                var permanent = p.TryGetProperty("permanent", out var pp) && pp.ValueKind == JsonValueKind.True;
                if (a < 0 || b < 0) throw new InvalidOperationException("缺少要调换的两节课序号");
                return JsonSerializer.Serialize(TimetableService.Swap(_services, a, b, permanent));
            }
            case "clear-overlay":
                return JsonSerializer.Serialize(TimetableService.Clear(_services));
            case "replace-lesson":
            {
                var idx = p.TryGetProperty("index", out var pi) && pi.ValueKind == JsonValueKind.Number ? pi.GetInt32() : -1;
                var subjectId = p.TryGetProperty("subjectId", out var ps) && ps.ValueKind == JsonValueKind.String
                    ? ps.GetString() ?? "" : "";
                var permanent = p.TryGetProperty("permanent", out var pr) && pr.ValueKind == JsonValueKind.True;
                if (idx < 0) throw new InvalidOperationException("缺少要替换的课程序号");
                if (subjectId == "") throw new InvalidOperationException("缺少目标课程");
                return JsonSerializer.Serialize(TimetableService.Replace(_services, idx, subjectId, permanent));
            }
            case "get-settings":
                return JsonSerializer.Serialize(_settings.ReadAll());
            case "set-setting":
            {
                var name = p.GetProperty("name").GetString()!;
                var value = p.GetProperty("value");
                await Dispatcher.UIThread.InvokeAsync(() => _settings.SetOverlay(name, value));
                return $"已通过设置叠层修改 {name}";
            }
            case "reset-setting":
            {
                var name = p.GetProperty("name").GetString()!;
                await Dispatcher.UIThread.InvokeAsync(() => _settings.RemoveOverlay(name));
                return $"已恢复 {name} 为本地设置";
            }
            case "update-plugin":
            {
                // 网页端点击「升级插件」：调用 ClassIsland 自带的插件更新流程
                var ver = p.TryGetProperty("version", out var pv) && pv.ValueKind == JsonValueKind.String
                    ? pv.GetString() ?? "" : "";
                return await PluginUpdater.TriggerAsync(_services, ver);
            }
            case "power":
            {
                var act = p.TryGetProperty("action", out var pa) ? pa.GetString() ?? "" : "";
                if (act != "restart-computer" && act != "shutdown-computer" && act != "restart-app")
                    throw new InvalidOperationException("未知电源操作 " + act);
                SchedulePower(act);
                return act switch
                {
                    "restart-app" => "指令已接收，ClassIsland 将在约 3 秒后重启",
                    "restart-computer" => "指令已接收，电脑将在约 8 秒后重启",
                    _ => "指令已接收，电脑将在约 8 秒后关机"
                };
            }
            default:
                throw new InvalidOperationException($"未知指令类型 {type}");
        }
    }

    /// <summary>经指定提醒渠道在 ClassIsland 主界面弹出强调通知。</summary>
    private async Task ShowNotificationAsync<T>(string title, string body, int durationSeconds, bool speech)
        where T : NotificationProviderBase
    {
        var provider = GetProvider<T>() ?? throw new InvalidOperationException("提醒渠道不可用：" + typeof(T).Name);
        var request = BuildEmphasisRequest(title, body, durationSeconds, speech);
        await Dispatcher.UIThread.InvokeAsync(() => provider.ShowNotification(request));
    }

    /// <summary>网页端远程下发的强调通知走「远程通知」渠道。受总开关与远程通知开关控制。</summary>
    private async Task ShowEmphasisNotificationAsync(string title, string body, int durationSeconds, bool speech)
    {
        if (!_config.NotificationsEnabled || !_config.RemoteNotificationEnabled) return;
        await ShowNotificationAsync<ConnectorNotificationProvider>(title, body, durationSeconds, speech);
    }

    /// <summary>清洗下载文件名：去路径分隔符与非法字符，防目录穿越，限制长度。</summary>
    private static string SanitizeFileName(string name)
    {
        name = (name ?? "").Replace('\\', '/');
        var slash = name.LastIndexOf('/');
        if (slash >= 0) name = name.Substring(slash + 1);
        name = name.Trim().TrimStart('.');
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new System.Text.StringBuilder();
        foreach (var ch in name)
            sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);
        var result = sb.ToString().Trim();
        if (string.IsNullOrEmpty(result)) result = "downloaded-file";
        if (result.Length > 120) result = result.Substring(0, 120);
        return result;
    }

    /// <summary>先回执再延迟执行电源动作，确保网页端能看到指令成功状态。</summary>
    private void SchedulePower(string action)
    {
        Task.Run(async () =>
        {
            await Task.Delay(3000);
            try
            {
                switch (action)
                {
                    case "restart-computer":
                        Process.Start(new ProcessStartInfo("shutdown.exe",
                            "/r /f /t 5 /c \"幻菌科技方舟智慧服务：远程重启电脑\"")
                        { CreateNoWindow = true, UseShellExecute = false });
                        break;
                    case "shutdown-computer":
                        Process.Start(new ProcessStartInfo("shutdown.exe",
                            "/s /f /t 5 /c \"幻菌科技方舟智慧服务：远程关机\"")
                        { CreateNoWindow = true, UseShellExecute = false });
                        break;
                    case "restart-app":
                        await Dispatcher.UIThread.InvokeAsync(() => AppBase.Current.Restart(true));
                        break;
                }
            }
            catch { /* 执行阶段异常无法回传，忽略 */ }
        });
    }
}
