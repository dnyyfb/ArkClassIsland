using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ArkClassIsland.Services;

namespace ArkClassIsland;

[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        // 连接配置（持久化在插件配置目录 config.json）
        var config = ConnectorConfig.Load(PluginConfigFolder);
        ArkTextStore.Init(config.UiText);
        services.AddSingleton(config);
        services.AddSingleton<ServerClient>();
        services.AddSingleton<SettingsBridge>();
        // 后台轮询服务：心跳/性能上报/指令执行
        services.AddHostedService<ConnectorService>();
        // 通知提供方（拆分为独立提醒渠道，可在 ClassIsland 提醒设置中分别开关）
        services.AddNotificationProvider<ConnectorNotificationProvider>();   // 网页端远程通知
        services.AddNotificationProvider<BindingNotificationProvider>();      // 账号绑定提示
        services.AddNotificationProvider<FileTransferNotificationProvider>(); // 文件送达提示
        services.AddNotificationProvider<CameraNotificationProvider>();       // 摄像头抓拍提示
        // 插件 GUI 设置页（设备信息 / 连接状态 / 配置编辑）
        services.AddSettingsPage<ConnectorSettingsPage>();
        // 主界面文字组件（内容由方舟端「文字组件」页下发）
        services.AddComponent<ConnectorTextComponent>();
    }
}
