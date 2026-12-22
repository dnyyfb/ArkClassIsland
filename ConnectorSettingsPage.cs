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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ArkClassIsland.Services;

namespace ArkClassIsland;

/// <summary>
/// 插件 GUI 设置页（ClassIsland 2.x / Avalonia，纯 C# 构建 UI）。
/// 展示当前设备信息与连接状态，可编辑配置、重新注册、发送测试通知。
/// 图标为 Fluent System Icons 字形（齿轮 Setting）。
/// </summary>
[SettingsPageInfo("arkclassisland", "ArkClassIsland", "", "", SettingsPageCategory.External)]
public class ConnectorSettingsPage : SettingsPageBase
{
    private readonly ConnectorConfig _config;
    private readonly IServiceProvider _services;
    private readonly TextBlock _status;
    private readonly TextBlock _hbText;
    private readonly TextBlock _regText;
    private readonly TextBlock _errText;
    private readonly TextBlock _bindText;
    private readonly CheckBox _notifyAllChk;
    private readonly CheckBox _remoteNotifyChk;
    private readonly CheckBox _bindingNotifyChk;
    private readonly CheckBox _fileNotifyChk;
    private readonly CheckBox _cameraNotifyChk;
    private readonly CheckBox _cmdEnableChk;
    private readonly CheckBox _cmdConfirmChk;
    private readonly CheckBox _cameraEnableChk;
    private readonly CheckBox _cameraConfirmChk;
    private readonly TextBox _fileNotifyTitleBox;
    private readonly TextBox _fileNotifyBodyBox;
    private readonly TextBox _fileNotifyDurBox;
    private readonly TextBox _cameraNotifyTitleBox;
    private readonly TextBox _cameraNotifyBodyBox;
    private readonly TextBox _cameraNotifyDurBox;

    public ConnectorSettingsPage(ConnectorConfig config, IServiceProvider services)
    {
        _config = config;
        _services = services;

        var root = new StackPanel { Margin = new global::Avalonia.Thickness(4), Spacing = 8 };

        root.Children.Add(BuildHeader());
        root.Children.Add(BuildBetaNotice());

        // ---- 连接状态 ----
        root.Children.Add(SectionTitle("连接状态"));
        _regText = new TextBlock { Text = "方舟智慧服务注册状态：" + (ConnectorService.IsRegistered ? "已注册" : "未注册 / 连接中") };
        _hbText = new TextBlock { Text = "最近心跳：" + (ConnectorService.LastHeartbeatOkUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "尚未成功") };
        _errText = new TextBlock { Text = "最后错误：" + ConnectorService.LastError, Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_regText);
        root.Children.Add(_hbText);
        root.Children.Add(_errText);
        root.Children.Add(BuildAdminLinkRow());

        // ---- 账号绑定（OAuth） ----
        root.Children.Add(SectionTitle("账号绑定"));
        _bindText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_bindText);
        var bindPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new global::Avalonia.Thickness(0, 6, 0, 0) };
        var bindBtn = new Button { Content = "打开浏览器完成授权", Padding = new global::Avalonia.Thickness(16, 8) };
        var checkBtn = new Button { Content = "我已授权，检测状态", Padding = new global::Avalonia.Thickness(16, 8) };
        bindPanel.Children.Add(bindBtn);
        bindPanel.Children.Add(checkBtn);
        root.Children.Add(bindPanel);
        root.Children.Add(new TextBlock
        {
            Text = "首次启用必须完成授权：设备会绑定到你在幻菌科技智舟通行证（账号）中授权的账号。未绑定智舟通行证账号时，设备不能接收网页端下发的任何指令。",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 4, 0, 0)
        });
        RefreshBindText();

        // ---- 设备信息 ----
        root.Children.Add(SectionTitle("设备信息"));
        root.Children.Add(LabeledReadOnly("设备 ID（绑定凭据，勿泄露）", _config.DeviceId));
        root.Children.Add(LabeledReadOnly("电脑名", Environment.MachineName));
        root.Children.Add(LabeledReadOnly("插件版本", PluginVersion + "（ClassIsland 2.x / SDK 2.1.0.1）"));
        root.Children.Add(LabeledReadOnly("ClassIsland 版本", AppBase.AppVersion));

        // ---- 配置 ----
        root.Children.Add(SectionTitle("连接配置"));
        var nameBox = LabeledInput("设备名称（显示在网页设备列表）", _config.DeviceName, out var nameInput);
        var hbBox = LabeledInput("心跳间隔（秒，2-60）", _config.HeartbeatSeconds.ToString(), out var hbInput);
        root.Children.Add(nameBox);
        root.Children.Add(hbBox);

        // ---- 通知设置 ----
        root.Children.Add(SectionTitle("通知设置"));
        _notifyAllChk = new CheckBox
        {
            Content = "启用 ArkClassIsland 提醒（总开关）",
            IsChecked = _config.NotificationsEnabled,
            Margin = new global::Avalonia.Thickness(0, 0, 0, 2)
        };
        _remoteNotifyChk = new CheckBox
        {
            Content = "远程通知 — 网页端下发的强调通知",
            IsChecked = _config.RemoteNotificationEnabled,
            Margin = new global::Avalonia.Thickness(18, 0, 0, 2)
        };
        _bindingNotifyChk = new CheckBox
        {
            Content = "绑定提醒 — 绑定成功 / 解绑 / 账号变更 / 授权引导",
            IsChecked = _config.BindingNotificationEnabled,
            Margin = new global::Avalonia.Thickness(18, 0, 0, 2)
        };
        _fileNotifyChk = new CheckBox
        {
            Content = "文件送达 — 文件已保存到桌面",
            IsChecked = _config.FileNotificationEnabled,
            Margin = new global::Avalonia.Thickness(18, 0, 0, 2)
        };
        _cameraNotifyChk = new CheckBox
        {
            Content = "抓拍提示 — 已抓拍照片（默认关闭）",
            IsChecked = _config.CameraNotificationEnabled,
            Margin = new global::Avalonia.Thickness(18, 0, 0, 2)
        };
        root.Children.Add(_notifyAllChk);
        root.Children.Add(_remoteNotifyChk);
        root.Children.Add(_bindingNotifyChk);
        root.Children.Add(_fileNotifyChk);
        root.Children.Add(_cameraNotifyChk);
        root.Children.Add(new TextBlock
        {
            Text = "关闭某类开关后，插件不再发送该类提醒（不影响功能本身，例如下发的文件仍会保存到桌面）。关闭总开关则全部提醒静默。文件送达与抓拍提示的标题、正文和显示时长可在下方「提醒文案自定义」中修改。记得点击「保存设置」生效。",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 2, 0, 0)
        });

        // ---- 提醒文案自定义（文件送达 / 抓拍提示） ----
        root.Children.Add(SectionTitle("提醒文案自定义（文件送达 / 抓拍提示）"));
        _fileNotifyTitleBox = NewNotifyBox(_config.FileNotifyTitle);
        _fileNotifyBodyBox = NewNotifyBox(_config.FileNotifyBody);
        _fileNotifyDurBox = NewNotifyBox(_config.FileNotifyDurationSeconds.ToString());
        _cameraNotifyTitleBox = NewNotifyBox(_config.CameraNotifyTitle);
        _cameraNotifyBodyBox = NewNotifyBox(_config.CameraNotifyBody);
        _cameraNotifyDurBox = NewNotifyBox(_config.CameraNotifyDurationSeconds.ToString());
        root.Children.Add(LabeledControl("文件送达提醒 — 标题（留空则使用默认文案）", _fileNotifyTitleBox));
        root.Children.Add(LabeledControl("文件送达提醒 — 正文（占位符：{filename} 文件名，{size} 大小 KB；留空则使用默认文案）", _fileNotifyBodyBox));
        root.Children.Add(LabeledControl("文件送达提醒 — 显示时长（秒，1-300；留空则默认 10 秒）", _fileNotifyDurBox));
        root.Children.Add(LabeledControl("抓拍提示 — 标题（留空则使用默认文案）", _cameraNotifyTitleBox));
        root.Children.Add(LabeledControl("抓拍提示 — 正文（占位符：{id} 照片编号，{size} 大小 KB；留空则使用默认文案）", _cameraNotifyBodyBox));
        root.Children.Add(LabeledControl("抓拍提示 — 显示时长（秒，1-300；留空则默认 10 秒）", _cameraNotifyDurBox));
        root.Children.Add(new TextBlock
        {
            Text = "以上文案与时长仅保存在本机 config.json，修改后点「保存设置」生效。文件送达默认：标题「" + ConnectorConfig.DefaultFileNotifyTitle + "」，正文「" + ConnectorConfig.DefaultFileNotifyBody + "」；抓拍提示默认：标题「" + ConnectorConfig.DefaultCameraNotifyTitle + "」，正文「" + ConnectorConfig.DefaultCameraNotifyBody + "」。",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 2, 0, 0)
        });

        // ---- 远程命令（默认关闭：更新或新装后需手动确认开启） ----
        root.Children.Add(SectionTitle("远程命令（默认关闭）"));
        _cmdEnableChk = new CheckBox
        {
            Content = "允许网页端在本机执行 cmd 命令（高风险）",
            IsChecked = _config.CmdExecEnabled,
            Margin = new global::Avalonia.Thickness(0, 0, 0, 2)
        };
        _cmdConfirmChk = new CheckBox
        {
            Content = "我已了解风险：方舟智慧服务被他人登录后可直接在这台电脑上执行任意命令",
            IsChecked = _config.CmdExecEnabled,
            Margin = new global::Avalonia.Thickness(18, 0, 0, 2)
        };
        root.Children.Add(_cmdEnableChk);
        root.Children.Add(_cmdConfirmChk);
        root.Children.Add(new TextBlock
        {
            Text = "该功能默认关闭。必须在此手动勾选两项并保存，网页端才可使用「远程命令」页。关闭后网页端不显示命令功能，插件也会拒绝执行。命令以当前登录用户权限通过 cmd.exe 执行，请仅在可信环境下开启，并强烈建议先在方舟智慧服务开启两步验证（账号安全设置）。",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 2, 0, 0)
        });

        // ---- 摄像头抓拍（默认关闭：更新或新装后需手动确认开启） ----
        root.Children.Add(SectionTitle("摄像头抓拍（默认关闭）"));
        _cameraEnableChk = new CheckBox
        {
            Content = "允许网页端调用本机摄像头抓拍照片（涉及隐私）",
            IsChecked = _config.CameraEnabled,
            Margin = new global::Avalonia.Thickness(0, 0, 0, 2)
        };
        _cameraConfirmChk = new CheckBox
        {
            Content = "我已了解风险：摄像头可能拍到他人与周围环境，方舟智慧服务被他人登录后也可发起抓拍",
            IsChecked = _config.CameraEnabled,
            Margin = new global::Avalonia.Thickness(18, 0, 0, 2)
        };
        root.Children.Add(_cameraEnableChk);
        root.Children.Add(_cameraConfirmChk);
        root.Children.Add(new TextBlock
        {
            Text = "该功能默认关闭，必须在此手动勾选两项并保存，网页端才可使用「摄像头抓拍」页。每次抓拍仅在你点击网页端「立即抓拍」后调用默认摄像头拍一张照片并上传，不会随心跳或定时自动抓拍。抓拍成功后的提醒默认关闭，可在上方「通知设置」中开启「抓拍提示」。请在符合学校规定的前提下使用，勿在私密场所或与教学管理无关的场景开启。",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 2, 0, 0)
        });

        // ---- 操作按钮 ----
        var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new global::Avalonia.Thickness(0, 12, 0, 4) };
        var saveBtn = new Button { Content = "保存设置", Padding = new global::Avalonia.Thickness(16, 8) };
        var regBtn = new Button { Content = "保存并重新注册", Padding = new global::Avalonia.Thickness(16, 8) };
        var testBtn = new Button { Content = "发送测试通知", Padding = new global::Avalonia.Thickness(16, 8) };
        btnPanel.Children.Add(saveBtn);
        btnPanel.Children.Add(regBtn);
        btnPanel.Children.Add(testBtn);
        root.Children.Add(btnPanel);

        _status = new TextBlock { Text = "", Foreground = Brushes.Green, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 4, 0, 0) };
        root.Children.Add(_status);
        root.Children.Add(new TextBlock
        {
            Text = "提示：设备 ID 与令牌保存在插件配置目录 config.json。设备名称与心跳间隔随下一次心跳生效。",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 12, 0, 0)
        });

        Content = new ScrollViewer
        {
            Background = new SolidColorBrush(Color.Parse("#F5F7FB")),
            Content = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#F5F7FB")),
                Padding = new global::Avalonia.Thickness(18),
                Child = root
            },
            VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };

        saveBtn.Click += (_, _) => SaveOnly(nameInput, hbInput, false);
        regBtn.Click += async (_, _) => SaveOnly(nameInput, hbInput, true);
        testBtn.Click += async (_, _) => await SendTestNotification();
        bindBtn.Click += async (_, _) => await StartBinding();
        checkBtn.Click += async (_, _) => await CheckBinding();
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

    /// <summary>页头：图标 + 标题/版本 + 副标题 + 右侧快捷图标按钮。</summary>
    private Control BuildHeader()
    {
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom };
        title.Children.Add(new TextBlock { Text = "ArkClassIsland", FontSize = 26, FontWeight = FontWeight.SemiBold });
        title.Children.Add(new TextBlock
        {
            Text = PluginVersion, FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#7A8599")),
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4)
        });

        var info = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 12, 0) };
        info.Children.Add(title);
        info.Children.Add(new TextBlock
        {
            Text = "远程管理 ClassIsland 的通知、课表、屏幕 / 摄像头抓拍与设置",
            Foreground = new SolidColorBrush(Color.Parse("#6B7686")), FontSize = 13, TextWrapping = TextWrapping.Wrap
        });

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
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

        return new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E3E9F4")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18),
            Margin = new Thickness(0, 0, 0, 6),
            Child = grid
        };
    }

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
                inner = new Image { Source = new Bitmap(ms), Width = 64, Height = 64, Stretch = Stretch.Uniform };
            }
            else inner = FallbackIcon();
        }
        catch { inner = FallbackIcon(); }

        return new Border
        {
            Width = 68, Height = 68, CornerRadius = new CornerRadius(15), ClipToBounds = true,
            Background = new SolidColorBrush(Color.Parse("#EEF2F8")), Child = inner
        };
    }

    private static Control FallbackIcon() => new Border
    {
        Width = 64, Height = 64, Background = new SolidColorBrush(Color.Parse("#0A59F7")),
        Child = new TextBlock
        {
            Text = "A", Foreground = Brushes.White, FontSize = 30, FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        }
    };

    /// <summary>公开测试阶段提示（与方舟智慧服务管理页提示一致，带可点击链接）。</summary>
    private static Control BuildBetaNotice()
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = "ArkClassIsland 插件目前正处于公开测试阶段。如遇问题，可通过建立 Issue、发送邮件至 dnyyfb@qq.com 或加入 QQ 群 1136998122 进行询问或反馈，感谢您的支持！",
            TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#7A5B00"))
        });
        var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        links.Children.Add(LinkButton("建立 Issue", IssueUrl));
        links.Children.Add(LinkButton("发送邮件", "mailto:" + EmailAddr));
        links.Children.Add(LinkButton("加入 QQ 群 1136998122", QqGroupUrl));
        panel.Children.Add(links);
        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#FFF8E6")),
            BorderBrush = new SolidColorBrush(Color.Parse("#FFE1A6")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10),
            Margin = new Thickness(0, 0, 0, 4),
            Child = panel
        };
    }

    /// <summary>管理后台地址：只读文本框 + 打开 / 复制按钮。</summary>
    private Control BuildAdminLinkRow()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 2, 0, 4) };
        var urlBox = new TextBox { Text = AdminUrl, IsReadOnly = true, FontSize = 13, Margin = new Thickness(0, 0, 8, 0) };
        var openBtn = new Button { Content = "打开管理后台(方舟智慧服务)", Padding = new Thickness(14, 7), Margin = new Thickness(0, 0, 8, 0) };
        var copyBtn = new Button { Content = "复制地址", Padding = new Thickness(14, 7) };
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
        grid.Children.Add(urlBox);
        Grid.SetColumn(openBtn, 1);
        grid.Children.Add(openBtn);
        Grid.SetColumn(copyBtn, 2);
        grid.Children.Add(copyBtn);

        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 6) };
        panel.Children.Add(new TextBlock { Text = "管理后台（点击右侧按钮打开，或复制地址到浏览器访问）", Foreground = Brushes.Gray, FontSize = 12 });
        panel.Children.Add(grid);
        return panel;
    }

    private static Button LinkButton(string text, string url)
    {
        var b = new Button
        {
            Content = text, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(0), Foreground = new SolidColorBrush(Color.Parse("#0A59F7")), FontSize = 13,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        b.Click += (_, _) => OpenUrl(url);
        return b;
    }

    private static Button IconButton(string path, string tip, string url)
    {
        var b = new Button
        {
            Width = 34, Height = 34, Padding = new Thickness(8), Background = Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Color.Parse("#DCE3EE")), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Cursor = new Cursor(StandardCursorType.Hand),
            Content = new PathIcon
            {
                Data = Geometry.Parse(path), Width = 16, Height = 16,
                Foreground = new SolidColorBrush(Color.Parse("#4A5568"))
            }
        };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => OpenUrl(url);
        return b;
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
    /// <summary>分区标题：左侧强调条 + 标题文字，统一各区块视觉。</summary>
    private static Control SectionTitle(string text)
    {
        var bar = new Border
        {
            Width = 4,
            Height = 18,
            CornerRadius = new global::Avalonia.CornerRadius(2),
            Background = new SolidColorBrush(Color.Parse("#0A59F7")),
            Margin = new global::Avalonia.Thickness(0, 0, 8, 0)
        };
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new global::Avalonia.Thickness(0, 10, 0, 2),
            Children =
            {
                bar,
                new TextBlock { Text = text, FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
            }
        };
        return panel;
    }
    private static StackPanel LabeledReadOnly(string label, string value)
    {
        var p = new StackPanel { Spacing = 4, Margin = new global::Avalonia.Thickness(0, 0, 0, 6) };
        p.Children.Add(new TextBlock { Text = label, Foreground = Brushes.Gray });
        p.Children.Add(new TextBox { Text = value, IsReadOnly = true });
        return p;
    }

    private static StackPanel LabeledInput(string label, string value, out TextBox input)
    {
        var p = new StackPanel { Spacing = 4, Margin = new global::Avalonia.Thickness(0, 0, 0, 6) };
        p.Children.Add(new TextBlock { Text = label, Foreground = Brushes.Gray });
        input = new TextBox { Text = value };
        p.Children.Add(input);
        return p;
    }

    private static TextBox NewNotifyBox(string? value) => new() { Text = value ?? "", FontSize = 13 };

    private static StackPanel LabeledControl(string label, Control control)
    {
        var p = new StackPanel { Spacing = 4, Margin = new global::Avalonia.Thickness(0, 0, 0, 6) };
        p.Children.Add(new TextBlock { Text = label, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap });
        p.Children.Add(control);
        return p;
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
        var wantCmd = _cmdEnableChk.IsChecked == true;
        if (wantCmd && _cmdConfirmChk.IsChecked != true)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "开启远程命令前，请先勾选「我已了解风险」确认项。";
            return;
        }
        var wantCam = _cameraEnableChk.IsChecked == true;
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
        _config.NotificationsEnabled = _notifyAllChk.IsChecked == true;
        _config.RemoteNotificationEnabled = _remoteNotifyChk.IsChecked == true;
        _config.BindingNotificationEnabled = _bindingNotifyChk.IsChecked == true;
        _config.FileNotificationEnabled = _fileNotifyChk.IsChecked == true;
        _config.CameraNotificationEnabled = _cameraNotifyChk.IsChecked == true;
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
                        _regText.Text = "方舟智慧服务注册状态：已注册（设备 " + _config.DeviceName + "）";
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
            _bindText.Text = "已绑定到智舟通行证账号：" + ConnectorService.Owner;
            _bindText.Foreground = Brushes.Green;
        }
        else
        {
            _bindText.Text = "尚未绑定智舟通行证账号 —— 设备当前无法接收网页端指令，请完成授权。";
            _bindText.Foreground = Brushes.OrangeRed;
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
