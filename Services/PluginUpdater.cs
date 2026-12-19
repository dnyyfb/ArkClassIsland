using System.Collections;
using System.Reflection;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Plugin;

namespace ArkClassIsland.Services;

/// <summary>
/// 触发 ClassIsland 自带的插件更新流程。
/// 做法：把方舟智慧服务的插件源索引（plugin-index.php）登记进 ClassIsland 的「插件源」设置，
/// 再调用 IPluginMarketService.RefreshPluginSourceAsync()，由 ClassIsland 自己比对版本：
/// 「已安装插件」列表会出现可更新提示；开启「插件自动更新」时还会直接下载插件包并提示重启。
/// </summary>
public static class PluginUpdater
{
    /// <summary>插件源标识（写入 Settings.PluginIndexes）。</summary>
    public const string IndexId = "arkclassisland";
    /// <summary>方舟智慧服务的插件源索引地址（返回含 index.v2.json 的 zip）。</summary>
    public const string IndexUrl = "https://ark.magicjun.cn:59565/iot/classisland/plugin-index.php";
    /// <summary>本插件在索引中的 Id。</summary>
    public const string PluginId = "arkclassisland";

    /// <summary>当前运行的插件版本（取自程序集版本，与 manifest.yml 保持一致）。</summary>
    public static string LocalVersion =>
        typeof(PluginUpdater).Assembly.GetName().Version?.ToString() ?? "";

    /// <summary>下发「插件更新」指令时调用，返回给网页端的结果说明。</summary>
    public static async Task<string> TriggerAsync(IServiceProvider services, string targetVersion)
    {
        var market = services.GetService(typeof(IPluginMarketService)) as IPluginMarketService
            ?? throw new InvalidOperationException("ClassIsland 插件市场服务不可用，无法发起更新");

        // 1. 确保插件源已登记（幂等）；2. 刷新插件源：ClassIsland 会下载索引、比对版本、按需自动下载插件包。
        // 两步都放到 UI 线程执行：插件市场会更新绑定到界面的集合，跨线程改集合可能出问题。
        await RunOnUi(() =>
        {
            EnsureIndexRegistered(services);
            return market.RefreshPluginSourceAsync();
        });
        for (var i = 0; i < 15 && market.IsLoadingPluginSource; i++) await Task.Delay(1000);

        var item = FindLocalPlugin(market);
        if (item == null)
        {
            // 索引可能还没落地（刚好有别的刷新在跑），重试一次
            await RunOnUi(() => { try { market.LoadPluginSource(); } catch { } });
            item = FindLocalPlugin(market);
        }
        if (item == null)
            throw new InvalidOperationException("刷新插件源后仍未找到 ArkClassIsland，请稍后再试");

        var remote = item.Manifest?.Version ?? targetVersion ?? "";
        if (!item.IsUpdateAvailable && !item.RestartRequired)
        {
            if (remote.Length > 0 && CompareVersion(LocalVersion, remote) >= 0)
                return $"当前已是最新版本 v{LocalVersion}，无需更新";
            // 索引里版本更高但没标记可更新：手动重载一次索引
            await RunOnUi(() => { try { market.LoadPluginSource(); } catch { } });
            item = FindLocalPlugin(market) ?? item;
        }

        if (!item.IsUpdateAvailable && !item.RestartRequired)
            return $"已刷新插件源，但 ClassIsland 暂未标记可更新（当前 v{LocalVersion}，索引 v{remote}），请稍后再试";

        // 3. 等待 ClassIsland 自动下载（默认开启「插件自动更新」）
        for (var i = 0; i < 8 && !item.RestartRequired; i++) await Task.Delay(1000);

        // 4. 未自动下载（用户关了自动更新）时，主动发起下载 —— 等同于插件列表里点「更新」
        if (!item.RestartRequired)
        {
            await RunOnUi(() => { try { market.RequestDownloadPlugin(PluginId); } catch { /* 已在下载中会抛异常，忽略 */ } });
            for (var i = 0; i < 20 && !item.RestartRequired; i++) await Task.Delay(1000);
        }

        return item.RestartRequired
            ? $"新版本 v{remote} 已下载完成，重启 ClassIsland 后生效（ClassIsland 会提示重启）"
            : $"已发起插件更新（目标 v{remote}），ClassIsland 正在下载，可在「已安装插件」列表查看进度";
    }

    /// <summary>在 Avalonia UI 线程上执行（已在 UI 线程则直接执行）。</summary>
    private static Task RunOnUi(Action action)
    {
        var d = Avalonia.Threading.Dispatcher.UIThread;
        if (d.CheckAccess()) { action(); return Task.CompletedTask; }
        return d.InvokeAsync(action).GetTask();
    }

    /// <summary>在 Avalonia UI 线程上执行异步操作（已在 UI 线程则直接执行）。</summary>
    private static Task RunOnUi(Func<Task> action)
    {
        var d = Avalonia.Threading.Dispatcher.UIThread;
        if (d.CheckAccess()) return action();
        return d.InvokeAsync(new Func<Task>(action));
    }

    private static PluginInfo? FindLocalPlugin(IPluginMarketService market)    {
        if (market.MergedPlugins == null) return null;
        if (!market.MergedPlugins.TryGetValue(PluginId, out var item)) return null;
        return item;
    }

    /// <summary>把方舟智慧服务的插件源写入 ClassIsland 设置（已存在则跳过），并保存设置。</summary>
    private static void EnsureIndexRegistered(IServiceProvider services)
    {
        var settingsType = FindType("ClassIsland.Services.SettingsService")
            ?? throw new InvalidOperationException("找不到 ClassIsland 设置服务");
        var svc = services.GetService(settingsType)
            ?? throw new InvalidOperationException("ClassIsland 设置服务未注册");
        var settings = settingsType.GetProperty("Settings")?.GetValue(svc)
            ?? throw new InvalidOperationException("读取 ClassIsland 设置失败");
        var list = settings.GetType().GetProperty("PluginIndexes")?.GetValue(settings) as IList
            ?? throw new InvalidOperationException("读取 ClassIsland 插件源列表失败");

        foreach (var obj in list)
        {
            if (obj is not PluginIndexInfo info) continue;
            if (!string.Equals(info.Id, IndexId, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(info.Url, IndexUrl, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrWhiteSpace(info.Url)) info.Url = IndexUrl;
            return; // 已登记
        }

        list.Add(new PluginIndexInfo { Id = IndexId, Url = IndexUrl });

        // 往 ObservableCollection 里加项不会触发 Settings.PropertyChanged，需显式保存
        try
        {
            var save = settingsType.GetMethod("SaveSettings", new[] { typeof(string) })
                       ?? settingsType.GetMethod("SaveSettings", Type.EmptyTypes);
            if (save == null) return;
            var args = save.GetParameters().Length == 0 ? Array.Empty<object>() : new object[] { "登记 ArkClassIsland 插件源" };
            save.Invoke(svc, args);
        }
        catch { /* 保存失败不影响本次更新（内存里已生效） */ }
    }

    private static Type? FindType(string fullName)
    {
        var t = Type.GetType(fullName + ", ClassIsland");
        if (t != null) return t;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            t = asm.GetType(fullName, false);
            if (t != null) return t;
        }
        return null;
    }

    private static int CompareVersion(string a, string b)
    {
        if (Version.TryParse(a, out var va) && Version.TryParse(b, out var vb)) return va.CompareTo(vb);
        return string.CompareOrdinal(a, b);
    }
}
