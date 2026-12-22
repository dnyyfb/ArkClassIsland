using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;

namespace ArkClassIsland;

/// <summary>
/// 摄像头抓拍提醒渠道：方舟智慧服务抓拍并上传照片后提醒。
/// 独立渠道，可在 ClassIsland 提醒设置中单独开关；插件设置页默认关闭。
/// 图标为 Fluent / Segoe MDL2 字形（camera / 相机）。
/// </summary>
[NotificationProviderInfo("5d3e7b21-8c4f-4a96-b7e2-1f9a6c3d8e50", "ArkClassIsland 抓拍提示", "\uE722", "方舟智慧服务通过摄像头抓拍并上传照片后，发出此提醒。")]
public class CameraNotificationProvider : NotificationProviderBase
{
}
