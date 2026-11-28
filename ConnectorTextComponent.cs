using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;

namespace ArkClassIsland;

/// <summary>
/// 跨线程共享的文字内容：由方舟网页端下发（指令 set-text），插件持久化到 config.json，
/// 主界面上的 ConnectorTextComponent 订阅本类事件实时刷新。
/// </summary>
public static class ArkTextStore
{
    private static readonly object Gate = new();
    private static string _text = "";

    public static event Action<string>? Changed;

    public static string Text
    {
        get { lock (Gate) return _text; }
    }

    /// <summary>启动时从配置恢复，不触发事件。</summary>
    public static void Init(string? text)
    {
        lock (Gate) _text = Normalize(text);
    }

    /// <summary>方舟端下发新文字；内容变化时通知所有组件实例。</summary>
    public static void Set(string? text)
    {
        var value = Normalize(text);
        lock (Gate)
        {
            if (_text == value) return;
            _text = value;
        }
        try { Changed?.Invoke(value); } catch { /* 订阅方异常不影响心跳 */ }
    }

    /// <summary>主界面行高固定，按单行显示：把换行/连续空白折叠成单个空格。</summary>
    private static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new System.Text.StringBuilder(text.Length);
        var lastSpace = false;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!lastSpace) sb.Append(' ');
                lastSpace = true;
            }
            else
            {
                sb.Append(ch);
                lastSpace = false;
            }
        }
        return sb.ToString().Trim();
    }
}

/// <summary>
/// 主界面文字组件：显示方舟智慧服务网页端下发的文字。
/// 纯展示组件（无实例级设置），文字内容由网页端统一控制；
/// 未设置时显示浅色占位提示，方便老师确认组件已添加。
/// </summary>
[ComponentInfo(
    "7f3d2c19-5a4b-4e8d-9c61-2f7b8a3d5e10",
    "ArkClassIsland 文字",
    "由幻菌科技方舟智慧服务网页端下发，可在后台「文字组件」页随时修改")]
public class ConnectorTextComponent : ComponentBase
{
    private readonly TextBlock _text = new()
    {
        // ClassIsland 主窗口的「行」有固定行高，多行文字会被裁剪；
        // 因此按单行显示，超长用省略号，避免出现看不见的被截断内容。
        TextWrapping = TextWrapping.NoWrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    public ConnectorTextComponent()
    {
        Content = _text;
        Apply(ArkTextStore.Text);
    }

    private void OnChanged(string text) => Dispatcher.UIThread.Post(() => Apply(text));

    private void Apply(string text)
    {
        // 留空时组件完全空白，不显示任何占位文字
        _text.Text = string.IsNullOrWhiteSpace(text) ? "" : text;
        _text.FontSize = 20;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ArkTextStore.Changed -= OnChanged;
        ArkTextStore.Changed += OnChanged;
        Apply(ArkTextStore.Text);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ArkTextStore.Changed -= OnChanged;
        base.OnDetachedFromVisualTree(e);
    }
}
