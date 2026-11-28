using System.IO;
using System.Management;
using System.Diagnostics;

namespace ArkClassIsland;

/// <summary>电脑配置信息（WMI）与实时性能（性能计数器）采集。</summary>
public static class HardwareInfo
{
    private static PerformanceCounter? _cpu;
    private static PerformanceCounter? _memAvail;
    private static readonly List<PerformanceCounter> NetCounters = new();
    private static long _totalMemoryBytes;
    private static bool _netInit;

    // 磁盘统计走后台缓存：网络盘（Y:/X:/W: 等）的 IsReady 可能阻塞 20 秒以上，
    // 绝不能让心跳线程等待磁盘枚举，否则设备会被服务器判为离线。
    private static double _diskUsed, _diskTotal;
    private static long _diskRefreshedAt;
    private static int _diskBusy;

    private static void RefreshDiskIfStale()
    {
        if (_diskTotal > 0 && Environment.TickCount64 - _diskRefreshedAt < 60_000) return;
        if (Interlocked.Exchange(ref _diskBusy, 1) != 0) return;
        Task.Run(() =>
        {
            try
            {
                double used = 0, total = 0;
                foreach (var d in DriveInfo.GetDrives())
                {
                    // 必须先按类型过滤再访问 IsReady：断开的网络盘会让 IsReady 阻塞十几秒
                    if (d.DriveType != DriveType.Fixed) continue;
                    try
                    {
                        if (!d.IsReady) continue;
                        total += d.TotalSize;
                        used += d.TotalSize - d.AvailableFreeSpace;
                    }
                    catch { }
                }
                _diskUsed = used;
                _diskTotal = total;
                _diskRefreshedAt = Environment.TickCount64;
            }
            finally { Interlocked.Exchange(ref _diskBusy, 0); }
        });
    }

    private static void EnsureCounters()
    {
        // 注意：System.Diagnostics.PerformanceCounter 的 Windows 实现只在 runtimes/win 里；
        // 若误用 lib/netX.0 存根，构造即抛 PlatformNotSupportedException。
        // 这里整体兜底，保证任何采集失败都不会中断心跳上报。
        try { _cpu ??= new PerformanceCounter("Processor", "% Processor Time", "_Total", true); } catch { }
        try { _memAvail ??= new PerformanceCounter("Memory", "Available MBytes", "", true); } catch { }
        if (_totalMemoryBytes <= 0)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
                foreach (ManagementObject mo in searcher.Get())
                    _totalMemoryBytes = Convert.ToInt64(mo["TotalPhysicalMemory"]);
            }
            catch { }
        }
        if (_totalMemoryBytes <= 0)
        {
            try { _totalMemoryBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes; } catch { }
        }
        if (!_netInit)
        {
            _netInit = true;
            try
            {
                var cat = new PerformanceCounterCategory("Network Interface");
                foreach (var name in cat.GetInstanceNames())
                {
                    if (name.IndexOf("loopback", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (name.IndexOf("isatap", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    NetCounters.Add(new PerformanceCounter("Network Interface", "Bytes Total/sec", name, true));
                }
            }
            catch { }
        }
    }

    /// <summary>实时性能快照（字节 / KB 每秒 / 百分比）。</summary>
    public static object GetPerfSnapshot()
    {
        EnsureCounters();
        double cpu = 0, memUsed = 0, diskUsed = 0, diskTotal = 0, netKbps = 0;
        try { cpu = Math.Round(_cpu!.NextValue(), 1); } catch { }
        try
        {
            var availMb = _memAvail!.NextValue();
            memUsed = Math.Max(0, _totalMemoryBytes - availMb * 1024.0 * 1024.0);
        }
        catch { }
        RefreshDiskIfStale();
        diskUsed = _diskUsed;
        diskTotal = _diskTotal;
        try
        {
            double bytesPerSec = 0;
            foreach (var c in NetCounters) bytesPerSec += c.NextValue();
            netKbps = Math.Round(bytesPerSec / 1024.0, 1);
        }
        catch { }
        return new
        {
            cpu,
            memUsed,
            memTotal = (double)_totalMemoryBytes,
            diskUsed,
            diskTotal,
            netKbps
        };
    }

    private static string Wmi(string query, string field)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            foreach (ManagementObject mo in searcher.Get())
                return Convert.ToString(mo[field]) ?? "";
        }
        catch { }
        return "";
    }

    private static List<string> WmiList(string query, string field)
    {
        var list = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            foreach (ManagementObject mo in searcher.Get())
            {
                var v = Convert.ToString(mo[field]);
                if (!string.IsNullOrWhiteSpace(v)) list.Add(v);
            }
        }
        catch { }
        return list;
    }

    /// <summary>完整硬件配置信息（分组键值，供网页端表格展示）。</summary>
    public static Dictionary<string, object> Collect()
    {
        var result = new Dictionary<string, object>();

        result["操作系统"] = new Dictionary<string, object>
        {
            ["系统版本"] = Wmi("SELECT Caption FROM Win32_OperatingSystem", "Caption"),
            ["系统构建号"] = Wmi("SELECT BuildNumber FROM Win32_OperatingSystem", "BuildNumber"),
            ["计算机名"] = Environment.MachineName,
            ["当前用户"] = Environment.UserName,
            ["采集时间"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        };

        result["处理器"] = new Dictionary<string, object>
        {
            ["型号"] = Wmi("SELECT Name FROM Win32_Processor", "Name").Trim(),
            ["核心数"] = Wmi("SELECT NumberOfCores FROM Win32_Processor", "NumberOfCores"),
            ["逻辑处理器"] = Wmi("SELECT NumberOfLogicalProcessors FROM Win32_Processor", "NumberOfLogicalProcessors")
        };

        EnsureCounters();
        var memModules = WmiList("SELECT Capacity FROM Win32_PhysicalMemory", "Capacity");
        result["内存"] = new Dictionary<string, object>
        {
            ["总容量"] = $"{_totalMemoryBytes / 1073741824.0:F1} GB",
            ["插条数量"] = memModules.Count.ToString(),
            ["内存型号"] = Wmi("SELECT Manufacturer FROM Win32_PhysicalMemory", "Manufacturer") + " " +
                          Wmi("SELECT ConfiguredClockSpeed FROM Win32_PhysicalMemory", "ConfiguredClockSpeed") + " MT/s"
        };

        result["主板"] = new Dictionary<string, object>
        {
            ["厂商"] = Wmi("SELECT Manufacturer FROM Win32_BaseBoard", "Manufacturer"),
            ["型号"] = Wmi("SELECT Product FROM Win32_BaseBoard", "Product"),
            ["BIOS"] = Wmi("SELECT SMBIOSBIOSVersion FROM Win32_BIOS", "SMBIOSBIOSVersion")
        };

        result["显卡"] = WmiList("SELECT Name FROM Win32_VideoController", "Name");

        var disks = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Model,Size FROM Win32_DiskDrive");
            foreach (ManagementObject mo in searcher.Get())
            {
                var size = Convert.ToDouble(mo["Size"] ?? 0) / 1073741824.0;
                disks.Add($"{mo["Model"]}（{size:F0} GB）");
            }
        }
        catch { }
        result["存储"] = disks;

        result["网络"] = WmiList("SELECT Name FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True", "Name");

        return result;
    }
}
