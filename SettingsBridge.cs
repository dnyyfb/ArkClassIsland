using System.Reflection;
using System.Text.Json;

namespace ArkClassIsland;

/// <summary>
/// 通过反射访问 ClassIsland 主程序的 SettingsService：
/// 读取公开设置项；修改走官方「设置叠层」（AddSettingsOverlay），不污染用户本地配置，可一键恢复。
/// 使用反射是为了避免对主程序集的编译期硬依赖。
/// </summary>
public class SettingsBridge
{
    /// <summary>本插件的设置叠层标识（固定 GUID，便于统一移除）。</summary>
    public static readonly Guid OverlayGuid = new("3f8f2c1a-6b4e-4d2a-9c8e-7a1b5d0f2e33");

    private readonly IServiceProvider _services;
    private object? _svc;
    private Type? _svcType;

    public SettingsBridge(IServiceProvider services) { _services = services; }

    private object GetService()
    {
        if (_svc != null) return _svc;
        var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ClassIsland");
        _svcType = asm?.GetType("ClassIsland.Services.SettingsService")
                   ?? throw new InvalidOperationException("未找到 ClassIsland 设置服务");
        _svc = _services.GetService(_svcType) ?? throw new InvalidOperationException("设置服务未注册");
        return _svc;
    }

    private object GetSettingsObject()
    {
        var svc = GetService();
        return _svcType!.GetProperty("Settings")?.GetValue(svc)
               ?? throw new InvalidOperationException("无法读取设置对象");
    }

    private static bool IsSimple(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        return t == typeof(string) || t == typeof(bool) || t == typeof(int) || t == typeof(long)
               || t == typeof(float) || t == typeof(double) || t == typeof(short) || t == typeof(byte);
    }

    private static object? ToSimple(object? value, Type t)
    {
        if (value == null) return null;
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(string)) return Convert.ToString(value);
        if (t.IsEnum) return value.ToString();
        return Convert.ChangeType(value, t);
    }

    /// <summary>读取全部公开简单类型设置项 → 字典（可直接 JSON 序列化）。</summary>
    public Dictionary<string, object?> ReadAll()
    {
        var settings = GetSettingsObject();
        var dict = new Dictionary<string, object?>();
        foreach (var p in settings.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (!p.CanRead) continue;
            var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            if (!IsSimple(t) && !t.IsEnum) continue;
            try { dict[p.Name] = ToSimple(p.GetValue(settings), p.PropertyType); }
            catch { }
        }
        return dict;
    }

    private PropertyInfo FindProperty(string name)
    {
        var settings = GetSettingsObject();
        var p = settings.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        if (p == null || !p.CanWrite) throw new InvalidOperationException($"设置项 {name} 不存在或不可写");
        var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
        if (!IsSimple(t) && !t.IsEnum) throw new InvalidOperationException($"设置项 {name} 类型不支持远程修改");
        return p;
    }

    /// <summary>通过设置叠层修改一项设置（value 为 JSON 原生值）。</summary>
    public void SetOverlay(string name, JsonElement value)
    {
        var p = FindProperty(name);
        var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
        object? typed;
        if (t.IsEnum)
        {
            typed = Enum.Parse(t, value.GetString() ?? value.GetRawText().Trim('"'));
        }
        else if (t == typeof(string)) typed = value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
        else if (t == typeof(bool)) typed = value.GetBoolean();
        else if (t == typeof(int)) typed = value.GetInt32();
        else if (t == typeof(long)) typed = value.GetInt64();
        else if (t == typeof(float)) typed = value.GetSingle();
        else if (t == typeof(double)) typed = value.GetDouble();
        else if (t == typeof(short)) typed = value.GetInt16();
        else if (t == typeof(byte)) typed = value.GetByte();
        else throw new InvalidOperationException("不支持的类型");

        var svc = GetService();
        _svcType!.GetMethod("AddSettingsOverlay")!.Invoke(svc, new object?[] { OverlayGuid, name, typed });
        _svcType.GetMethod("SaveSettings")!.Invoke(svc, new object?[] { "ArkClassIsland" });
    }

    /// <summary>移除一项设置的叠层，恢复设备本地值。</summary>
    public void RemoveOverlay(string name)
    {
        var svc = GetService();
        _svcType!.GetMethod("RemoveSettingsOverlay")!.Invoke(svc, new object?[] { OverlayGuid, name });
        _svcType.GetMethod("SaveSettings")!.Invoke(svc, new object?[] { "ArkClassIsland" });
    }
}
