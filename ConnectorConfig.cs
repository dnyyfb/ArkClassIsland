using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArkClassIsland;

/// <summary>连接器配置，持久化到插件配置目录 config.json。</summary>
public class ConnectorConfig
{
    /// <summary>内置方舟服务器地址。</summary>
    public const string DefaultServerUrl = "https://ark.magicjun.cn:59565";
    public string DeviceId { get; set; } = "";
    public string DeviceName { get; set; } = Environment.MachineName;
    public string Token { get; set; } = "";
    public bool AllowInsecureTls { get; set; } = false;
    /// <summary>心跳间隔（秒），同时是指令轮询与性能上报周期。</summary>
    public int HeartbeatSeconds { get; set; } = 5;
    /// <summary>主界面文字组件当前显示的文字（由方舟端下发，此处仅用于重启后恢复）。</summary>
    public string UiText { get; set; } = "";
    /// <summary>已绑定的方舟账号；空 = 未绑定，插件会引导用户完成 OAuth 授权。</summary>
    public string Owner { get; set; } = "";
    /// <summary>是否已自动打开过浏览器引导授权（只自动打开一次，之后由设置页手动发起）。</summary>
    public bool BindPrompted { get; set; } = false;
    /// <summary>插件提醒总开关；关闭后各类提醒一律不发送。默认 true，兼容缺少该字段的旧配置。</summary>
    public bool NotificationsEnabled { get; set; } = true;
    /// <summary>网页端远程下发的强调通知是否启用。</summary>
    public bool RemoteNotificationEnabled { get; set; } = true;
    /// <summary>账号绑定/解绑/变更/授权引导提醒是否启用。</summary>
    public bool BindingNotificationEnabled { get; set; } = true;
    /// <summary>文件送达桌面提醒是否启用。</summary>
    public bool FileNotificationEnabled { get; set; } = true;
    /// <summary>摄像头抓拍提示是否启用。默认 false：抓拍成功时默认不弹提醒。</summary>
    public bool CameraNotificationEnabled { get; set; } = false;

    // ---- 文件送达 / 抓拍提示的本地自定义文案与持续时间 ----
    // 正文支持占位符：文件送达 {filename}、{size}；抓拍提示 {id}、{size}。留空则回退到默认值。
    public const string DefaultFileNotifyTitle = "文件已送达桌面";
    public const string DefaultFileNotifyBody = "已保存：{filename}（{size} KB）";
    public const int DefaultFileNotifyDurationSeconds = 10;
    public const string DefaultCameraNotifyTitle = "摄像头已抓拍照片";
    public const string DefaultCameraNotifyBody = "方舟智慧服务刚刚抓拍了 1 张照片（#{id}，{size} KB）。如非本人操作，请立即检查账号安全。";
    public const int DefaultCameraNotifyDurationSeconds = 10;

    /// <summary>文件送达提醒标题（支持 {filename}、{size}）。</summary>
    public string FileNotifyTitle { get; set; } = DefaultFileNotifyTitle;
    /// <summary>文件送达提醒正文（支持 {filename}、{size}）。</summary>
    public string FileNotifyBody { get; set; } = DefaultFileNotifyBody;
    /// <summary>文件送达提醒显示时长（秒，1-300）。</summary>
    public int FileNotifyDurationSeconds { get; set; } = DefaultFileNotifyDurationSeconds;
    /// <summary>摄像头抓拍提示标题（支持 {id}、{size}）。</summary>
    public string CameraNotifyTitle { get; set; } = DefaultCameraNotifyTitle;
    /// <summary>摄像头抓拍提示正文（支持 {id}、{size}）。</summary>
    public string CameraNotifyBody { get; set; } = DefaultCameraNotifyBody;
    /// <summary>摄像头抓拍提示显示时长（秒，1-300）。</summary>
    public int CameraNotifyDurationSeconds { get; set; } = DefaultCameraNotifyDurationSeconds;
    /// <summary>是否允许网页端远程执行 cmd 命令。默认 false：新装或更新插件后必须在设置页手动确认开启。</summary>
    public bool CmdExecEnabled { get; set; } = false;
    /// <summary>是否允许网页端调用本机摄像头抓拍照片。默认 false：新装或更新插件后必须在设置页手动确认开启。</summary>
    public bool CameraEnabled { get; set; } = false;

    [JsonIgnore] public string ConfigDir { get; private set; } = "";

    public static ConnectorConfig Load(string configDir)
    {
        var cfg = new ConnectorConfig { ConfigDir = configDir };
        try
        {
            var file = Path.Combine(configDir, "config.json");
            if (File.Exists(file))
            {
                var loaded = JsonSerializer.Deserialize<ConnectorConfig>(File.ReadAllText(file));
                if (loaded != null)
                {
                    loaded.ConfigDir = configDir;
                    cfg = loaded;
                }
            }
        }
        catch { /* 配置损坏时使用默认值 */ }
        if (string.IsNullOrWhiteSpace(cfg.DeviceId))
        {
            cfg.DeviceId = Guid.NewGuid().ToString("D");
            cfg.Save();
        }
        return cfg;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(Path.Combine(ConfigDir, "config.json"),
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* 忽略写入失败，内存配置仍可用 */ }
    }
}
