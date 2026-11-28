using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ArkClassIsland;

/// <summary>
/// 全屏截图（GDI+，覆盖多显示器虚拟屏）。
/// 仅由网页端 screenshot 指令触发截取一张，绝不随心跳或定时自动截图。
/// </summary>
public static class ScreenCapture
{
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private const int SM_XVIRTUALSCREEN = 76;   // 虚拟屏左上角 X
    private const int SM_YVIRTUALSCREEN = 77;   // 虚拟屏左上角 Y
    private const int SM_CXVIRTUALSCREEN = 78;  // 虚拟屏总宽（所有显示器）
    private const int SM_CYVIRTUALSCREEN = 79;  // 虚拟屏总高

    /// <summary>截取当前整个虚拟屏幕，返回 PNG 字节。</summary>
    public static byte[] CapturePng()
    {
        var x = GetSystemMetrics(SM_XVIRTUALSCREEN);
        var y = GetSystemMetrics(SM_YVIRTUALSCREEN);
        var w = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        var h = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0) throw new InvalidOperationException("无法获取屏幕尺寸");

        using var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(x, y, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
        }
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }
}
