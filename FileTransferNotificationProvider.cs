using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;

namespace ArkClassIsland;

/// <summary>
/// 文件传输提醒渠道：方舟智慧服务下发的文件已保存到桌面时提醒。
/// 独立渠道，可在 ClassIsland 提醒设置中单独开关。
/// 图标为 Fluent System Icons 字形（folder / 文件夹）。
/// </summary>
[NotificationProviderInfo("2f6b8d40-91a5-4e37-8c0d-5a9e1b7f3c28", "ArkClassIsland 文件送达", "", "方舟智慧服务下发的文件已下载并保存到桌面时，发出此提醒。")]
public class FileTransferNotificationProvider : NotificationProviderBase
{
}
