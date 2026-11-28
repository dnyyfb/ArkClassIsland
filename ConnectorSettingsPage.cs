using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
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

    public ConnectorSettingsPage(ConnectorConfig config, IServiceProvider services)
    {
        _config = config;
        _services = services;

        var root = new StackPanel { Margin = new global::Avalonia.Thickness(4), Spacing = 8 };

        root.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#E3E9F4")),
            BorderThickness = new global::Avalonia.Thickness(1),
            CornerRadius = new global::Avalonia.CornerRadius(12),
            Padding = new global::Avalonia.Thickness(18),
            Margin = new global::Avalonia.Thickness(0, 0, 0, 6),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = "ArkClassIsland", FontSize = 24, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = "方舟智慧服务 · 远程管理这台教室大屏", Foreground = Brushes.Gray, FontSize = 13 }
                }
            }
        });

        // ---- 连接状态 ----
        root.Children.Add(SectionTitle("连接状态"));
        _regText = new TextBlock { Text = "方舟注册状态：" + (ConnectorService.IsRegistered ? "已注册" : "未注册 / 连接中") };
        _hbText = new TextBlock { Text = "最近心跳：" + (ConnectorService.LastHeartbeatOkUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "尚未成功") };
        _errText = new TextBlock { Text = "最后错误：" + ConnectorService.LastError, Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_regText);
        root.Children.Add(_hbText);
        root.Children.Add(_errText);
        root.Children.Add(new TextBlock { Text = "管理后台：" + _config.ServerUrl.TrimEnd('/') + "/iot/classisland/", Foreground = Brushes.DodgerBlue, TextWrapping = TextWrapping.Wrap });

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
            Text = "首次启用必须完成授权：设备会绑定到你在方舟账号下授权的那个账号。未绑定时设备不能接收网页端下发的任何指令。",
            Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new global::Avalonia.Thickness(0, 4, 0, 0)
        });
        RefreshBindText();

        // ---- 设备信息 ----
        root.Children.Add(SectionTitle("设备信息"));
        root.Children.Add(LabeledReadOnly("设备 ID（绑定凭据，勿泄露）", _config.DeviceId));
        root.Children.Add(LabeledReadOnly("电脑名", Environment.MachineName));
        root.Children.Add(LabeledReadOnly("插件版本", "2.3.0.0（ClassIsland 2.x / SDK 2.1.0.1）"));
        root.Children.Add(LabeledReadOnly("ClassIsland 版本", AppBase.AppVersion));

        // ---- 配置 ----
        root.Children.Add(SectionTitle("连接配置"));
        var nameBox = LabeledInput("设备名称（显示在网页设备列表）", _config.DeviceName, out var nameInput);
        var urlInput = new TextBox { Text = _config.ServerUrl, IsVisible = false };
        var hbBox = LabeledInput("心跳间隔（秒，2-60）", _config.HeartbeatSeconds.ToString(), out var hbInput);
        root.Children.Add(nameBox);
        root.Children.Add(hbBox);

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
            Text = "提示：设备 ID 与令牌保存在插件配置目录 config.json。方舟服务器地址由插件内置，无需配置；设备名称与心跳间隔随下一次心跳生效。",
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

        saveBtn.Click += (_, _) => SaveOnly(nameInput, urlInput, hbInput, false);
        regBtn.Click += async (_, _) => SaveOnly(nameInput, urlInput, hbInput, true);
        testBtn.Click += async (_, _) => await SendTestNotification();
        bindBtn.Click += async (_, _) => await StartBinding();
        checkBtn.Click += async (_, _) => await CheckBinding();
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

    private void SaveOnly(TextBox nameInput, TextBox urlInput, TextBox hbInput, bool reRegister)
    {
        var url = ConnectorConfig.DefaultServerUrl;
        if (!int.TryParse(hbInput.Text, out var hb) || hb < 2 || hb > 60)
        {
            _status.Foreground = Brushes.OrangeRed;
            _status.Text = "心跳间隔须为 2-60 之间的整数。";
            return;
        }
        _config.DeviceName = string.IsNullOrWhiteSpace(nameInput.Text) ? Environment.MachineName : nameInput.Text.Trim();
        _config.ServerUrl = url;
        _config.HeartbeatSeconds = hb;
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
                        _regText.Text = "方舟注册状态：已注册（设备 " + _config.DeviceName + "）";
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
            _bindText.Text = "已绑定到方舟账号：" + ConnectorService.Owner;
            _bindText.Foreground = Brushes.Green;
        }
        else
        {
            _bindText.Text = "尚未绑定方舟账号 —— 设备当前无法接收网页端指令，请完成授权。";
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
            _status.Text = "已在浏览器打开方舟授权页：登录后点「授权」，再回来点「我已授权，检测状态」。";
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
                OverlayContent = NotificationContent.CreateSimpleTextContent("这是一条来自插件设置页的测试通知。如果你看到它，说明通知通道工作正常。")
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
