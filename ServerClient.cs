using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace ArkClassIsland;

/// <summary>与方舟智慧服务 /iot/classisland/api.php 的 HTTP JSON 通信封装。</summary>
public class ServerClient
{
    private readonly ConnectorConfig _config;
    private readonly HttpClient _http;

    public ServerClient(ConnectorConfig config)
    {
        _config = config;
        var handler = new HttpClientHandler();
        if (config.AllowInsecureTls)
        {
            handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
        }
        // 截图上传体积较大（可达数 MB），统一放宽到 30s；心跳为串行循环，不会堆积请求
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }

    private string Api(string action) => $"{ConnectorConfig.DefaultServerUrl}/iot/classisland/api.php?action={action}";

    private async Task<JsonElement?> PostAsync(string action, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync(Api(action), content);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement.Clone();
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("ok", out var ok) && ok.GetInt32() == 1)
            return root;
        return null;
    }

    public async Task<bool> RegisterAsync()
    {
        var r = await PostAsync("register", new { deviceId = _config.DeviceId, name = _config.DeviceName, pluginVersion = ArkClassIsland.Services.PluginUpdater.LocalVersion, cmdEnabled = _config.CmdExecEnabled, cameraEnabled = _config.CameraEnabled });
        if (r == null) return false;
        if (r.Value.TryGetProperty("token", out var t))
        {
            _config.Token = t.GetString() ?? "";
        }
        if (r.Value.TryGetProperty("owner", out var o) && o.ValueKind == JsonValueKind.String)
        {
            _config.Owner = o.GetString() ?? "";
        }
        _config.Save();
        return _config.Token.Length > 0;
    }

    /// <summary>发起账号绑定：服务端生成一次性 state，返回需要用户在浏览器打开的授权地址。</summary>
    public async Task<string?> BindInitAsync()
    {
        var r = await PostAsync("bind-init", new { deviceId = _config.DeviceId, token = _config.Token });
        if (r == null) return null;
        if (!r.Value.TryGetProperty("authorizePath", out var p)) return null;
        var path = p.GetString() ?? "";
        if (path.Length == 0) return null;
        return ConnectorConfig.DefaultServerUrl + path;
    }

    /// <summary>查询当前绑定账号；返回 null 表示请求失败。</summary>
    public async Task<string?> BindStatusAsync()
    {
        var r = await PostAsync("bind-status", new { deviceId = _config.DeviceId, token = _config.Token });
        if (r == null) return null;
        return r.Value.TryGetProperty("owner", out var o) && o.ValueKind == JsonValueKind.String
            ? o.GetString() ?? ""
            : null;
    }

    public async Task<JsonElement?> HeartbeatAsync(object? perf)
    {
        return await PostAsync("heartbeat", new
        {
            deviceId = _config.DeviceId,
            token = _config.Token,
            perf,
            pluginVersion = ArkClassIsland.Services.PluginUpdater.LocalVersion,
            cmdEnabled = _config.CmdExecEnabled,
            cameraEnabled = _config.CameraEnabled
        });
    }

    public async Task<bool> ReportHardwareAsync(object hardware)
    {
        var r = await PostAsync("report-hardware", new { deviceId = _config.DeviceId, token = _config.Token, hardware });
        return r != null;
    }

    public async Task AckAsync(long commandId, bool ok, string result)
    {
        await PostAsync("ack", new { deviceId = _config.DeviceId, token = _config.Token, commandId, ok, result });
    }

    /// <summary>下载方舟端下发的文件（凭一次性令牌）。返回 (文件名字节解码后的名称, 内容)。</summary>
    public async Task<(string Name, byte[] Bytes)> DownloadFileAsync(string url, int maxBytes = 104857600)
    {
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        // 文件名：优先 X-Ark-File-Name（rawurlencode），其次 Content-Disposition
        var name = "";
        if (resp.Headers.TryGetValues("X-Ark-File-Name", out var arkNames))
        {
            var raw = arkNames.FirstOrDefault() ?? "";
            try { name = Uri.UnescapeDataString(raw); } catch { name = raw; }
        }
        if (string.IsNullOrEmpty(name))
        {
            var cd = resp.Content.Headers.ContentDisposition?.FileNameStar
                     ?? resp.Content.Headers.ContentDisposition?.FileName ?? "";
            name = cd.Trim('"');
        }
        if (string.IsNullOrEmpty(name)) name = "downloaded-file";
        var limit = Math.Max(1, maxBytes);
        using var ms = new MemoryStream();
        using var stream = await resp.Content.ReadAsStreamAsync();
        var buf = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buf, 0, buf.Length)) > 0)
        {
            if (ms.Length + read > limit) throw new InvalidOperationException("文件超过 100 MB 上限");
            await ms.WriteAsync(buf, 0, read);
        }
        return (name, ms.ToArray());
    }

    /// <summary>上传一张截图（PNG 字节），返回服务端截图 ID；失败抛异常。</summary>
    public async Task<long> UploadScreenshotAsync(byte[] png)
    {
        var r = await PostAsync("upload-screenshot", new
        {
            deviceId = _config.DeviceId,
            token = _config.Token,
            imageBase64 = Convert.ToBase64String(png)
        });
        if (r != null && r.Value.TryGetProperty("shotId", out var id))
            return id.GetInt64();
        throw new InvalidOperationException("截图上传失败：服务器未接受");
    }

    /// <summary>上传一张摄像头抓拍照片（JPEG/PNG 字节），返回服务端照片 ID；失败抛异常。</summary>
    public async Task<long> UploadCameraAsync(byte[] image)
    {
        var r = await PostAsync("upload-camera", new
        {
            deviceId = _config.DeviceId,
            token = _config.Token,
            imageBase64 = Convert.ToBase64String(image)
        });
        if (r != null && r.Value.TryGetProperty("shotId", out var id))
            return id.GetInt64();
        throw new InvalidOperationException("抓拍照片上传失败：服务器未接受（可能本机未开启摄像头抓拍功能）");
    }
}
