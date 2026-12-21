using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;

namespace ArkClassIsland;

/// <summary>
/// 账号绑定提醒渠道：绑定成功、解绑、账号变更与引导授权提示。
/// 独立渠道，可在 ClassIsland 提醒设置中单独开关。
/// 图标为 Fluent System Icons 字形（person / 账户）。
/// </summary>
[NotificationProviderInfo("c7e2a9d1-4b83-4f6a-9e21-3d8c5f0a7b64", "ArkClassIsland 绑定提醒", "", "方舟智慧服务账号绑定、解绑、账号变更与授权引导提示。")]
public class BindingNotificationProvider : NotificationProviderBase
{
}
