using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;
using ClassIsland.Core.Models.Notification;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ArkClassIsland.Services;

namespace ArkClassIsland;

/// <summary>
/// 插件 GUI 设置页（ClassIsland 2.x / Avalonia，纯 C# 构建 UI）。
/// 采用 FluentAvalonia 的 SettingsExpander 卡片与开关，展示连接状态、账号绑定、设备信息、
/// 通知开关、提醒文案自定义与安全功能开关。
/// </summary>
[SettingsPageInfo("arkclassisland", "ArkClassIsland", "", "", SettingsPageCategory.External)]
public class ConnectorSettingsPage : SettingsPageBase
{
    private readonly ConnectorConfig _config;
    private readonly IServiceProvider _services;

    private TextBlock _status = null!;
    private Border _regPill = null!;
    private TextBlock _regText = null!;
    private TextBlock _hbText = null!;
    private TextBlock _errText = null!;
    private SettingsExpander _bindCard = null!;
    private Border _bindPill = null!;
    private TextBlock _bindPillText = null!;

    private ToggleSwitch _notifyAllSw = null!;
    private ToggleSwitch _remoteNotifySw = null!;
    private ToggleSwitch _bindingNotifySw = null!;
    private ToggleSwitch _fileNotifySw = null!;
    private ToggleSwitch _cameraNotifySw = null!;

    private TextBox _fileNotifyTitleBox = null!;
    private TextBox _fileNotifyBodyBox = null!;
    private TextBox _fileNotifyDurBox = null!;
    private TextBox _cameraNotifyTitleBox = null!;
    private TextBox _cameraNotifyBodyBox = null!;
    private TextBox _cameraNotifyDurBox = null!;

    private ToggleSwitch _cmdEnableSw = null!;
    private CheckBox _cmdConfirmChk = null!;
    private SettingsExpander _cmdConfirmCard = null!;
    private ToggleSwitch _cameraEnableSw = null!;
    private CheckBox _cameraConfirmChk = null!;
    private SettingsExpander _cameraConfirmCard = null!;

    public ConnectorSettingsPage(ConnectorConfig config, IServiceProvider services)
    {
        _config = config;
        _services = services;

        var root = new StackPanel { Spacing = 8 };

        root.Children.Add(BuildHeader());
        root.Children.Add(BuildBetaNotice());

        root.Children.Add(SectionHeading("连接与账号"));
        root.Children.Add(BuildConnectionRows());
        root.Children.Add(BuildBindingRows());

        root.Children.Add(SectionHeading("设备信息"));
        root.Children.Add(BuildDeviceInfoRows());

        root.Children.Add(SectionHeading("连接配置"));
        root.Children.Add(BuildConnectionConfigRows(out var nameInput, out var hbInput));

        root.Children.Add(SectionHeading("通知设置"));
        root.Children.Add(BuildNotificationRows());

        root.Children.Add(SectionHeading("提醒文案自定义（文件送达 / 抓拍提示）"));
        root.Children.Add(BuildNotifyTemplateRows());

        root.Children.Add(SectionHeading("安全功能"));
        root.Children.Add(BuildSecurityRows());

        // ---- 操作按钮 ----
        var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(2, 10, 0, 0) };
        var saveBtn = new Button
        {
            Content = "保存设置", Padding = new Thickness(18, 8),
            Background = Res("AccentFillColorDefaultBrush", "#0A59F7"),
            Foreground = Brushes.White, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(6),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var regBtn = new Button { Content = "保存并重新注册", Padding = new Thickness(16, 8), CornerRadius = new CornerRadius(6) };
        var testBtn = new Button { Content = "发送测试通知", Padding = new Thickness(16, 8), CornerRadius = new CornerRadius(6) };
        btnPanel.Children.Add(saveBtn);
        btnPanel.Children.Add(regBtn);
        btnPanel.Children.Add(testBtn);
        root.Children.Add(btnPanel);

        _status = new TextBlock { Text = "", Foreground = Brushes.Green, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 0, 0) };
        root.Children.Add(_status);
        root.Children.Add(new TextBlock
        {
            Text = "设备 ID 与令牌保存在插件配置目录 config.json；设备名称与心跳间隔随下一次心跳生效。",
            Foreground = Res("TextFillColorSecondaryBrush", "#7A8599"), FontSize = 12, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 6, 0, 4)
        });

        Content = new ScrollViewer
        {
            Background = Brushes.Transparent,
            Content = new Border { Padding = new Thickness(20, 16, 20, 24), Child = root },
            VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };

        saveBtn.Click += (_, _) => SaveOnly(nameInput, hbInput, false);
        regBtn.Click += async (_, _) => SaveOnly(nameInput, hbInput, true);
        testBtn.Click += async (_, _) => await SendTestNotification();
    }

    private const string AdminUrl = ConnectorConfig.DefaultServerUrl + "/iot/classisland/";
    private const string RepoUrl = "https://github.com/dnyyfb/ArkClassIsland";
    private const string DocsUrl = "https://wiki.magicjun.cn/arkclassisland";
    private const string IssueUrl = "https://github.com/dnyyfb/ArkClassIsland/issues";
    private const string QqGroupUrl = "https://qm.qq.com/q/bbCaE0DAXY";
    private const string EmailAddr = "dnyyfb@qq.com";

    // Material Design 图标路径（外链 / GitHub / 文档 / 反馈）
    private const string IconExternal = "M14,3V5H17.59L7.76,14.83L9.17,16.24L19,6.41V10H21V3M19,19H5V5H12V3H5C3.89,3 3,3.9 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V12H19V19Z";
    private const string IconGithub = "M12,2A10,10 0 0,0 2,12C2,16.42 4.87,20.17 8.84,21.5C9.34,21.58 9.5,21.27 9.5,21C9.5,20.77 9.5,20.14 9.5,19.31C6.73,19.91 6.14,17.97 6.14,17.97C5.68,16.81 5.03,16.5 5.03,16.5C4.12,15.88 5.1,15.9 5.1,15.9C6.1,15.97 6.63,16.93 6.63,16.93C7.5,18.45 8.97,18 9.54,17.76C9.63,17.11 9.89,16.67 10.17,16.42C7.95,16.17 5.62,15.31 5.62,11.5C5.62,10.39 6,9.5 6.65,8.79C6.55,8.54 6.2,7.5 6.75,6.15C6.75,6.15 7.59,5.88 9.5,7.17C10.29,6.95 11.15,6.84 12,6.84C12.85,6.84 13.71,6.95 14.5,7.17C16.41,5.88 17.25,6.15 17.25,6.15C17.8,7.5 17.45,8.54 17.35,8.79C18,9.5 18.38,10.39 18.38,11.5C18.38,15.32 16.04,16.17 13.81,16.41C14.17,16.72 14.5,17.33 14.5,18.26C14.5,19.6 14.5,20.68 14.5,21C14.5,21.27 14.66,21.59 15.17,21.5C19.14,20.16 22,16.42 22,12A10,10 0 0,0 12,2Z";
    private const string IconBook = "M18,2H6A2,2 0 0,0 4,4V20A2,2 0 0,0 6,22H18A2,2 0 0,0 20,20V4A2,2 0 0,0 18,2M6,4H11V12L8.5,10.5L6,12V4Z";
    private const string IconChat = "M17,12V3A1,1 0 0,0 16,2H3A1,1 0 0,0 2,3V17L6,13H16A1,1 0 0,0 17,12M21,6H19V15H6V17A1,1 0 0,0 7,18H18L22,22V7A1,1 0 0,0 21,6Z";

    private static string PluginVersion
    {
        get
        {
            var v = typeof(ConnectorSettingsPage).Assembly.GetName().Version;
            return v == null ? "" : v.ToString(4);
        }
    }

    /// <summary>读取当前主题资源，取不到时回退到浅色配色的固定值。</summary>
    private static IBrush Res(string key, string fallback)
    {
        try
        {
            if (global::Avalonia.Application.Current is { } app && app.TryFindResource(key, out var value) && value is IBrush brush)
                return brush;
        }
        catch { }
        return new SolidColorBrush(Color.Parse(fallback));
    }

    private static TextBlock SectionHeading(string text) => new()
    {
        Text = text,
        FontSize = 13,
        FontWeight = FontWeight.SemiBold,
        Foreground = Res("TextFillColorSecondaryBrush", "#6B7686"),
        Margin = new Thickness(6, 10, 0, 2)
    };

    private static TextBlock Note(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = Res("TextFillColorSecondaryBrush", "#7A8599"),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(6, 2, 6, 4)
    };

    private static SymbolIconSource Icon(Symbol symbol) => new() { Symbol = symbol };

    /// <summary>单行设置卡片：图标 + 标题/说明 + 右侧控件。</summary>
    private static SettingsExpander Row(Symbol symbol, string header, string description, object? footer = null) => new()
    {
        Header = new TextBlock { Text = header, FontSize = 15, FontWeight = FontWeight.Medium },
        Description = description,
        IconSource = Icon(symbol),
        Footer = footer
    };

    private static ToggleSwitch Switch(bool isOn) => new()
    {
        IsChecked = isOn,
        OnContent = "开",
        OffContent = "关",
        VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBox FooterBox(string? value, double width) => new()
    {
        Text = value ?? "",
        Width = width,
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Border MakePill(TextBlock text, string background) => new()
    {
        Background = new SolidColorBrush(Color.Parse(background)),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(12, 4, 12, 5),
        VerticalAlignment = VerticalAlignment.Center,
        Child = text
    };

    private static TextBlock PillText(string text, string foreground) => new()
    {
        Text = text,
        FontSize = 12,
        FontWeight = FontWeight.Medium,
        Foreground = new SolidColorBrush(Color.Parse(foreground))
    };

    private static void SetPill(Border pill, TextBlock text, string value, string foreground, string background)
    {
        text.Text = value;
        text.Foreground = new SolidColorBrush(Color.Parse(foreground));
        pill.Background = new SolidColorBrush(Color.Parse(background));
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    /// <summary>页头卡片：插件图标 + 标题/版本 + 副标题 + 右侧快捷图标按钮。</summary>
    private Control BuildHeader()
    {
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom };
        title.Children.Add(new TextBlock { Text = "ArkClassIsland", FontSize = 24, FontWeight = FontWeight.SemiBold });
        title.Children.Add(new TextBlock
        {
            Text = PluginVersion, FontSize = 13, Foreground = Res("TextFillColorSecondaryBrush", "#7A8599"),
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4)
        });

        var info = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 12, 0) };
        info.Children.Add(title);
        info.Children.Add(new TextBlock
        {
            Text = "远程管理 ClassIsland 的通知、课表、屏幕 / 摄像头抓拍与设置",
            Foreground = Res("TextFillColorSecondaryBrush", "#6B7686"), FontSize = 13, TextWrapping = TextWrapping.Wrap
        });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Top };
        actions.Children.Add(IconButton(IconExternal, "打开管理后台", AdminUrl));
        actions.Children.Add(IconButton(IconGithub, "GitHub 仓库", RepoUrl));
        actions.Children.Add(IconButton(IconBook, "使用文档", DocsUrl));
        actions.Children.Add(IconButton(IconChat, "QQ 群 / 反馈", QqGroupUrl));

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        grid.Children.Add(BuildAppIcon());
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        return Card(grid, new Thickness(16, 14, 10, 14));
    }

    private static Border Card(Control child, Thickness padding) => new()
    {
        Background = Res("ExpanderHeaderBackground", "#FFFFFF"),
        BorderBrush = Res("ExpanderHeaderBorderBrush", "#E3E8F0"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = padding,
        Child = child
    };

    /// <summary>插件图标（从插件目录 icon.png 读取，失败时回退为纯色字母块）。</summary>
    private static Control BuildAppIcon()
    {
        Control inner;
        try
        {
            var dir = System.IO.Path.GetDirectoryName(typeof(ConnectorSettingsPage).Assembly.Location) ?? "";
            var path = System.IO.Path.Combine(dir, "icon.png");
            if (System.IO.File.Exists(path))
            {
                using var fs = System.IO.File.OpenRead(path);
                using var ms = new System.IO.MemoryStream();
                fs.CopyTo(ms);
                ms.Position = 0;
                inner = new Image { Source = new Bitmap(ms), Width = 56, Height = 56, Stretch = Stretch.Uniform };
            }
            else inner = FallbackIcon();
        }
        catch { inner = FallbackIcon(); }

        return new Border
        {
            Width = 60, Height = 60, CornerRadius = new CornerRadius(13), ClipToBounds = true,
            Background = new SolidColorBrush(Color.Parse("#EEF2F8")), Child = inner
        };
    }

    private static Control FallbackIcon() => new Border
    {
        Width = 56, Height = 56, Background = new SolidColorBrush(Color.Parse("#0A59F7")),
        Child = new TextBlock
        {
            Text = "A", Foreground = Brushes.White, FontSize = 28, FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }
    };

    /// <summary>公开测试阶段提示条（InfoBar，带可点击反馈按钮）。</summary>
    private static Control BuildBetaNotice()
    {
        var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        links.Children.Add(NoticeButton("建立 Issue", IssueUrl));
        links.Children.Add(NoticeButton("发送邮件", "mailto:" + EmailAddr));
        links.Children.Add(NoticeButton("加入 QQ 群", QqGroupUrl));

        return new InfoBar
        {
            IsOpen = true,
            Severity = InfoBarSeverity.Informational,
            Message = "ArkClassIsland 插件目前处于公开测试阶段，如遇问题欢迎通过以下方式反馈，感谢支持！",
            ActionButton = links,
            IsClosable = true,
            Margin = new Thickness(0, 2, 0, 2)
        };
    }

    private static Button NoticeButton(string text, string url)
    {
        var b = new Button
        {
            Content = text, Padding = new Thickness(10, 4), FontSize = 12, CornerRadius = new CornerRadius(6),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        b.Click += (_, _) => OpenUrl(url);
        return b;
    }

    private static Button IconButton(string path, string tip, string url)
    {
        var b = new Button
        {
            Width = 36, Height = 36, Padding = new Thickness(8), Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(6),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = new PathIcon
            {
                Data = Geometry.Parse(path), Width = 17, Height = 17,
                Foreground = Res("TextFillColorPrimaryBrush", "#4A5568")
            }
        };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => OpenUrl(url);
        return b;
    }

    /// <summary>连接状态、最近心跳与最后错误。</summary>
    private Control BuildConnectionRows()
    {
        var panel = new StackPanel { Spacing = 8 };

        _regText = PillText(ConnectorService.IsRegistered ? "已注册" : "未注册 / 连接中",
            ConnectorService.IsRegistered ? "#1A7F37" : "#8A6D3B");
        _regPill = MakePill(_regText, ConnectorService.IsRegistered ? "#E3F5E4" : "#FDEFD8");
        panel.Children.Add(Row(Symbol.Cloud, "连接状态", "方舟智慧服务注册状态", _regPill));

        _hbText = new TextBlock
        {
            Text = ConnectorService.LastHeartbeatOkUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "尚未成功",
            FontSize = 13, Foreground = Res("TextFillColorSecondaryBrush", "#6B7686"), VerticalAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(Row(Symbol.Clock, "最近心跳", "设备最近一次心跳成功时间", _hbText));

        if (!string.IsNullOrWhiteSpace(ConnectorService.LastError))
        {
            _errText = new TextBlock
            {
                Text = ConnectorService.LastError, FontSize = 13, Foreground = Brushes.OrangeRed,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
            };
            panel.Children.Add(Row(Symbol.Alert, "最后错误", "最近一次通信错误", _errText));
        }
        else
        {
            _errText = new TextBlock { FontSize = 13, Foreground = Brushes.OrangeRed };
        }

        var adminActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var openBtn = new Button { Content = "打开管理后台", Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(6) };
        var copyBtn = new Button { Content = "复制地址", Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(6) };
        openBtn.Click += (_, _) =>
        {
            OpenUrl(AdminUrl);
            _status.Foreground = Brushes.Green;
            _status.Text = "已在浏览器打开管理后台。";
        };
        copyBtn.Click += async (_, _) =>
        {
            try
            {
                var top = TopLevel.GetTopLevel(this);
                if (top?.Clipboard != null) await top.Clipboard.SetTextAsync(AdminUrl);
                _status.Foreground = Brushes.Green;
                _status.Text = "管理后台地址已复制：" + AdminUrl;
            }
            catch (Exception ex)
            {
                _status.Foreground = Brushes.OrangeRed;
                _status.Text = "复制失败：" + ex.Message;
            }
        };
        adminActions.Children.Add(openBtn);
        adminActions.Children.Add(copyBtn);
        panel.Children.Add(Row(Symbol.Globe, "管理后台", AdminUrl, adminActions));

        return panel;
    }

    /// <summary>账号绑定状态与授权操作。</summary>
    private Control BuildBindingRows()
    {
        var panel = new StackPanel { Spacing = 8 };

        _bindPillText = PillText("", "#6B7686");
        _bindPill = MakePill(_bindPillText, "#EBEEF3");
        _bindCard = Row(Symbol.Contact, "账号绑定", "", _bindPill);
        panel.Children.Add(_bindCard);

        var bindPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var bindBtn = new Button { Content = "打开浏览器完成授权", Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(6) };
        var checkBtn = new Button { Content = "我已授权，检测状态", Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(6) };
        bindPanel.Children.Add(bindBtn);
        bindPanel.Children.Add(checkBtn);
        panel.Children.Add(Row(Symbol.Link, "账号授权",
            "首次启用必须完成授权：设备会绑定到你在幻菌科技智舟通行证（账号）中授权的账号。未绑定智舟通行证账号时，设备不能接收网页端下发的任何指令。",
            bindPanel));

        bindBtn.Click += async (_, _) => await StartBinding();
        checkBtn.Click += async (_, _) => await CheckBinding();
        RefreshBindText();
        return panel;
    }

    /// <summary>设备信息（只读）。</summary>
    private Control BuildDeviceInfoRows()
    {
        var panel = new StackPanel { Spacing = 8 };

        var idPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        idPanel.Children.Add(new TextBlock
        {
            Text = _config.DeviceId, FontSize = 12, Foreground = Res("TextFillColorSecondaryBrush", "#6B7686"),
            VerticalAlignment = VerticalAlignment.Center
        });
        var copyIdBtn = new Button { Content = "复制", Padding = new Thickness(10, 4), FontSize = 12, CornerRadius = new CornerRadius(6) };
        copyIdBtn.Click += async (_, _) =>
        {
            try
            {
                var top = TopLevel.GetTopLevel(this);
                if (top?.Clipboard != null) await top.Clipboard.SetTextAsync(_config.DeviceId);
                _status.Foreground = Brushes.Green;
                _status.Text = "设备 ID 已复制。";
            }
            catch (Exception ex)
            {
                _status.Foreground = Brushes.OrangeRed;
                _status.Text = "复制失败：" + ex.Message;
            }
        };
        idPanel.Children.Add(copyIdBtn);
        panel.Children.Add(Row(Symbol.Pin, "设备 ID", "绑定凭据，请勿泄露给他人", idPanel));

        panel.Children.Add(Row(Symbol.ContactInfo, "电脑名", "当前计算机名称",
            ValueText(Environment.MachineName)));
        panel.Children.Add(Row(Symbol.Code, "插件版本", "ClassIsland 2.x · SDK 2.1.0.1",
            ValueText(PluginVersion)));
        panel.Children.Add(Row(Symbol.Help, "ClassIsland 版本", "当前运行的 ClassIsland 版本",
            ValueText(AppBase.AppVersion)));

        return panel;
    }

    private static TextBlock ValueText(string value) => new()
    {
        Text = value, FontSize = 13, Foreground = Res("TextFillColorSecondaryBrush", "#4A5568"),
        VerticalAlignment = VerticalAlignment.Center
    };

    /// <summary>设备名称与心跳间隔。</summary>
    private Control BuildConnectionConfigRows(out TextBox nameInput, out TextBox hbInput)
    {
        var panel = new StackPanel { Spacing = 8 };

        nameInput = FooterBox(_config.DeviceName, 260);
        panel.Children.Add(Row(Symbol.Rename, "设备名称", "显示在网页设备列表", nameInput));

        hbInput = FooterBox(_config.HeartbeatSeconds.ToString(), 80);
        var hbPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        hbPanel.Children.Add(hbInput);
        hbPanel.Children.Add(new TextBlock
        {
            Text = "秒", FontSize = 13, Foreground = Res("TextFillColorSecondaryBrush", "#6B7686"),
            VerticalAlignment = VerticalAlignment.Center
        });
        panel.Children.Add(Row(Symbol.Sync, "心跳间隔", "2-60 秒，随下一次心跳生效", hbPanel));

        return panel;
    }

    /// <summary>通知总开关与四类分类开关。</summary>
    private Control BuildNotificationRows()
    {
        var panel = new StackPanel { Spacing = 8 };

        _notifyAllSw = Switch(_config.NotificationsEnabled);
        _remoteNotifySw = Switch(_config.RemoteNotificationEnabled);
        _bindingNotifySw = Switch(_config.BindingNotificationEnabled);
        _fileNotifySw = Switch(_config.FileNotificationEnabled);
        _cameraNotifySw = Switch(_config.CameraNotificationEnabled);

        panel.Children.Add(Row(Symbol.AlertOn, "启用 ArkClassIsland 提醒", "总开关；关闭后全部远程提醒静默", _notifyAllSw));
        panel.Children.Add(Row(Symbol.Send, "远程通知", "网页端下发的强调通知", _remoteNotifySw));
        panel.Children.Add(Row(Symbol.Link, "绑定提醒", "绑定成功 / 解绑 / 账号变更 / 授权引导", _bindingNotifySw));
        panel.Children.Add(Row(Symbol.Document, "文件送达", "文件已保存到桌面时提醒", _fileNotifySw));
        panel.Children.Add(Row(Symbol.Camera, "抓拍提示", "已抓拍照片时提醒（默认关闭）", _cameraNotifySw));
        panel.Children.Add(Note("关闭只影响提醒弹窗，不影响功能本身（例如下发的文件仍会保存到桌面）。文件送达与抓拍提示的标题、正文和显示时长可在下方修改，记得点击「保存设置」生效。"));

        return panel;
    }

    /// <summary>文件送达与抓拍提示的标题、正文、显示时长自定义。</summary>
    private Control BuildNotifyTemplateRows()
    {
        var panel = new StackPanel { Spacing = 8 };

        _fileNotifyTitleBox = FooterBox(_config.FileNotifyTitle, 340);
        _fileNotifyBodyBox = FooterBox(_config.FileNotifyBody, 340);
        _fileNotifyDurBox = FooterBox(_config.FileNotifyDurationSeconds.ToString(), 80);
        _cameraNotifyTitleBox = FooterBox(_config.CameraNotifyTitle, 340);
        _cameraNotifyBodyBox = FooterBox(_config.CameraNotifyBody, 340);
        _cameraNotifyDurBox = FooterBox(_config.CameraNotifyDurationSeconds.ToString(), 80);

        panel.Children.Add(Row(Symbol.Document, "文件送达 · 标题", "留空使用默认文案「" + ConnectorConfig.DefaultFileNotifyTitle + "」", _fileNotifyTitleBox));
        panel.Children.Add(Row(Symbol.Document, "文件送达 · 正文", "占位符：{filename} 文件名，{size} 大小 KB；留空使用默认文案", _fileNotifyBodyBox));
        panel.Children.Add(Row(Symbol.Document, "文件送达 · 显示时长", "1-300 秒；留空默认 " + ConnectorConfig.DefaultFileNotifyDurationSeconds + " 秒", DurationPanel(_fileNotifyDurBox)));

        panel.Children.Add(Row(Symbol.Camera, "抓拍提示 · 标题", "留空使用默认文案「" + ConnectorConfig.DefaultCameraNotifyTitle + "」", _cameraNotifyTitleBox));
        panel.Children.Add(Row(Symbol.Camera, "抓拍提示 · 正文", "占位符：{id} 照片编号，{size} 大小 KB；留空使用默认文案", _cameraNotifyBodyBox));
        panel.Children.Add(Row(Symbol.Camera, "抓拍提示 · 显示时长", "1-300 秒；留空默认 " + ConnectorConfig.DefaultCameraNotifyDurationSeconds + " 秒", DurationPanel(_cameraNotifyDurBox)));

        panel.Children.Add(Note("以上文案与时长仅保存在本机 config.json，点击「保存设置」生效。默认文案 — 文件送达标题「" + ConnectorConfig.DefaultFileNotifyTitle + "」、正文「" + ConnectorConfig.DefaultFileNotifyBody + "」；抓拍提示标题「" + ConnectorConfig.DefaultCameraNotifyTitle + "」、正文「" + ConnectorConfig.DefaultCameraNotifyBody + "」。"));
        return panel;
    }

    private static Control DurationPanel(TextBox box)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        p.Children.Add(box);
        p.Children.Add(new TextBlock
        {
            Text = "秒", FontSize = 13, Foreground = Res("TextFillColorSecondaryBrush", "#6B7686"),
            VerticalAlignment = VerticalAlignment.Center
        });
        return p;
    }

    /// <summary>远程命令与摄像头抓拍（默认关闭，需手动确认）。</summary>
    private Control BuildSecurityRows()
    {
        var panel = new StackPanel { Spacing = 8 };

        _cmdEnableSw = Switch(_config.CmdExecEnabled);
        _cmdConfirmChk = new CheckBox { Content = "我已了解风险", IsChecked = _config.CmdExecEnabled, VerticalAlignment = VerticalAlignment.Center };
        _cmdConfirmCard = Row(Symbol.Alert, "风险确认",
            "我已了解风险：方舟智慧服务被他人登录后可直接在这台电脑上执行任意命令。", _cmdConfirmChk);
        _cmdConfirmCard.IsVisible = _config.CmdExecEnabled;
        var cmdWasOn = _config.CmdExecEnabled;
        _cmdEnableSw.IsCheckedChanged += (_, _) =>
        {
            var on = _cmdEnableSw.IsChecked == true;
            if (on == cmdWasOn) return;
            cmdWasOn = on;
            if (on) _cmdConfirmChk.IsChecked = false;
            _cmdConfirmCard.IsVisible = on;
        };
        panel.Children.Add(Row(Symbol.Code, "远程命令", "允许网页端在本机执行 cmd 命令（高风险，默认关闭）。命令以当前登录用户权限通过 cmd.exe 执行，建议先在方舟智慧服务开启两步验证。", _cmdEnableSw));
        panel.Children.Add(_cmdConfirmCard);

        _cameraEnableSw = Switch(_config.CameraEnabled);
        _cameraConfirmChk = new CheckBox { Content = "我已了解风险", IsChecked = _config.CameraEnabled, VerticalAlignment = VerticalAlignment.Center };
        _cameraConfirmCard = Row(Symbol.Alert, "风险确认",
            "我已了解风险：摄像头可能拍到他人与周围环境，方舟智慧服务被他人登录后也可发起抓拍。", _cameraConfirmChk);
        _cameraConfirmCard.IsVisible = _config.CameraEnabled;
        var cameraWasOn = _config.CameraEnabled;
        _cameraEnableSw.IsCheckedChanged += (_, _) =>
        {
            var on = _cameraEnableSw.IsChecked == true;
            if (on == cameraWasOn) return;
            cameraWasOn = on;
            if (on) _cameraConfirmChk.IsChecked = false;
            _cameraConfirmCard.IsVisible = on;
        };
        panel.Children.Add(Row(Symbol.Camera, "摄像头抓拍", "允许网页端调用本机摄像头抓拍照片（涉及隐私，默认关闭）。仅在网页端点击「立即抓拍」时调用默认摄像头拍一张并上传，不会自动抓拍；请勿在私密场所或与教学管理无关的场景开启。", _cameraEnableSw));
        panel.Children.Add(_cameraConfirmCard);

        panel.Children.Add(Note("以上功能默认关闭，需在此开启开关、勾选「我已了解风险」并点击「保存设置」后，网页端才可使用；关闭后插件也会拒绝执行。"));
        return panel;
    }

    /// <summary>解析提醒显示时长：留空用默认值，非空则须为 1-300 的整数。</summary>
    private static bool TryParseNotifyDuration(string? text, int fallback, out int seconds) =>
        NotifyTemplate.TryParseDuration(text, fallback, out seconds);

    private void SaveOnly(TextBox nameInput, TextBox hbInput, bool reRegister)
    {
        if (!int.TryParse(hbInput.Text, out var hb) || hb < 2 || hb > 60)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "心跳间隔须为 2-60 之间的整数。";
            return;
        }
        var wantCmd = _cmdEnableSw.IsChecked == true;
        if (wantCmd && _cmdConfirmChk.IsChecked != true)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "开启远程命令前，请先勾选「我已了解风险」确认项。";
            return;
        }
        var wantCam = _cameraEnableSw.IsChecked == true;
        if (wantCam && _cameraConfirmChk.IsChecked != true)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "开启摄像头抓拍前，请先勾选「我已了解风险」确认项。";
            return;
        }
        if (!TryParseNotifyDuration(_fileNotifyDurBox.Text, ConnectorConfig.DefaultFileNotifyDurationSeconds, out var fileDur))
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "文件送达提醒显示时长须为 1-300 之间的整数（留空使用默认 10 秒）。";
            return;
        }
        if (!TryParseNotifyDuration(_cameraNotifyDurBox.Text, ConnectorConfig.DefaultCameraNotifyDurationSeconds, out var cameraDur))
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "抓拍提示显示时长须为 1-300 之间的整数（留空使用默认 10 秒）。";
            return;
        }
        _config.DeviceName = string.IsNullOrWhiteSpace(nameInput.Text) ? Environment.MachineName : nameInput.Text.Trim();
        _config.HeartbeatSeconds = hb;
        _config.NotificationsEnabled = _notifyAllSw.IsChecked == true;
        _config.RemoteNotificationEnabled = _remoteNotifySw.IsChecked == true;
        _config.BindingNotificationEnabled = _bindingNotifySw.IsChecked == true;
        _config.FileNotificationEnabled = _fileNotifySw.IsChecked == true;
        _config.CameraNotificationEnabled = _cameraNotifySw.IsChecked == true;
        _config.FileNotifyTitle = (_fileNotifyTitleBox.Text ?? "").Trim();
        _config.FileNotifyBody = (_fileNotifyBodyBox.Text ?? "").Trim();
        _config.FileNotifyDurationSeconds = fileDur;
        _config.CameraNotifyTitle = (_cameraNotifyTitleBox.Text ?? "").Trim();
        _config.CameraNotifyBody = (_cameraNotifyBodyBox.Text ?? "").Trim();
        _config.CameraNotifyDurationSeconds = cameraDur;
        _config.CmdExecEnabled = wantCmd;
        _config.CameraEnabled = wantCam;
        _config.Save();
        _status.Foreground = Brushes.Green;
        _status.Text = "设置已保存。" + (reRegister ? "正在重新注册……" : "");

        if (reRegister)
        {
            System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    var client = _services.GetRequiredService<ServerClient>();
                    await client.RegisterAsync();
                    await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        SetPill(_regPill, _regText, "已注册", "#1A7F37", "#E3F5E4");
                        _status.Foreground = Brushes.Green;
                        _status.Text = "设置已保存，重新注册成功。";
                    });
                }
                catch (Exception ex)
                {
                    await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        _status.Foreground = Brushes.OrangeRed;
                        _status.Text = "重新注册失败：" + ex.Message;
                    });
                }
            });
        }
    }

    private void RefreshBindText()
    {
        if (ConnectorService.IsBound)
        {
            _bindCard.Description = "已绑定到智舟通行证账号：" + ConnectorService.Owner;
            SetPill(_bindPill, _bindPillText, "已绑定", "#1A7F37", "#E3F5E4");
        }
        else
        {
            _bindCard.Description = "尚未绑定智舟通行证账号 —— 设备当前无法接收网页端指令，请完成授权。";
            SetPill(_bindPill, _bindPillText, "未绑定", "#B54708", "#FDEFD8");
        }
    }

    private async System.Threading.Tasks.Task StartBinding()
    {
        try
        {
            var client = _services.GetRequiredService<ServerClient>();
            var url = await client.BindInitAsync();
            if (string.IsNullOrEmpty(url))
            {
                _status.Foreground = Brushes.OrangeRed;
                _status.Text = "无法生成授权链接，请确认设备已注册且服务器地址正确。";
                return;
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            _status.Foreground = Brushes.Green;
            _status.Text = "已在浏览器打开智舟通行证授权页：登录后点「授权」，再回来点「我已授权，检测状态」。";
        }
        catch (Exception ex)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "打开授权页失败：" + ex.Message;
        }
    }

    private async System.Threading.Tasks.Task CheckBinding()
    {
        try
        {
            var client = _services.GetRequiredService<ServerClient>();
            var owner = await client.BindStatusAsync();
            if (owner == null)
            {
                _status.Foreground = Brushes.OrangeRed;
                _status.Text = "检测失败：服务器未返回绑定状态。";
                return;
            }
            _config.Owner = owner;
            _config.Save();
            ConnectorService.SyncOwner(owner);
            RefreshBindText();
            _status.Foreground = owner.Length > 0 ? Brushes.Green : Brushes.OrangeRed;
            _status.Text = owner.Length > 0 ? "已检测到绑定账号：" + owner : "仍未检测到绑定，请确认授权页已点「授权」并返回。";
        }
        catch (Exception ex)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "检测失败：" + ex.Message;
        }
    }

    private async System.Threading.Tasks.Task SendTestNotification()
    {
        try
        {
            var provider = _services.GetServices<IHostedService>().OfType<ConnectorNotificationProvider>().FirstOrDefault();
            if (provider == null) { _status.Text = "通知提供方尚未就绪。"; return; }
            var req = new global::ClassIsland.Core.Models.Notification.NotificationRequest
            {
                MaskContent = NotificationContent.CreateTwoIconsMask("ArkClassIsland", "", "", false, c =>
                {
                    c.Duration = TimeSpan.FromSeconds(8);
                    c.IsSpeechEnabled = true;
                    c.SpeechContent = "ArkClassIsland 测试通知";
                }),
                OverlayContent = NotificationContent.CreateSimpleTextContent("这是一条来自ArkClassIsland插件设置页的测试通知。如果你看到它，说明通知通道工作正常。")
            };
            await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => provider.ShowNotification(req));
            _status.Foreground = Brushes.Green;
            _status.Text = "测试通知已发送，请查看屏幕上的强调通知。";
        }
        catch (Exception ex)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "测试通知发送失败：" + ex.Message;
        }
    }
}
