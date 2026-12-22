namespace ArkClassIsland.Services;

/// <summary>
/// 文件送达 / 抓拍提示的本地自定义文案与时长解析（插件设置页可改，保存在 config.json）。
/// 占位符：文件送达 {filename}、{size}；抓拍提示 {id}、{size}。
/// </summary>
public static class NotifyTemplate
{
    /// <summary>替换文案中的占位符（{key} → value），未识别的占位符原样保留。</summary>
    public static string Apply(string template, params (string Key, string Value)[] vars)
    {
        var s = template ?? "";
        foreach (var (k, v) in vars) s = s.Replace("{" + k + "}", v);
        return s;
    }

    /// <summary>文案留空时回退到默认文案，否则去除首尾空白。</summary>
    public static string PickText(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    /// <summary>时长未设置时回退默认值，否则限制在 1-300 秒。</summary>
    public static int PickDuration(int value, int fallback) =>
        value <= 0 ? fallback : Math.Clamp(value, 1, 300);

    /// <summary>解析设置页输入的显示时长：留空用默认值，非空则须为 1-300 的整数。</summary>
    public static bool TryParseDuration(string? text, int fallback, out int seconds)
    {
        seconds = fallback;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!int.TryParse(text.Trim(), out var v) || v < 1 || v > 300) return false;
        seconds = v;
        return true;
    }
}
