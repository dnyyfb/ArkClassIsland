using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;

namespace ArkClassIsland;

/// <summary>
/// ArkClassIsland 强调通知提供方。
/// 通过 NotificationProviderInfo 特性向 ClassIsland 注册（必需，否则插件初始化会抛出
/// 「没有找到对应的提醒提供方」异常），基类自动完成元数据填充与注册。
/// 图标为 Fluent System Icons 字形（铃铛 Ringer）。
/// </summary>
[NotificationProviderInfo("9b1f6a54-2c7e-4a83-9f3d-1e5a7c0d8b21", "ArkClassIsland 强调通知", "", "由幻菌科技方舟智慧服务网页端远程下发的强调通知，支持自定义时长与语音朗读。")]
public class ConnectorNotificationProvider : NotificationProviderBase
{
}
