using Windows.Devices.Enumeration;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;

namespace ArkClassIsland;

/// <summary>
/// 摄像头抓拍（WinRT MediaCapture，默认摄像头）。
/// 仅由网页端 camera 指令触发拍摄一张 JPEG 照片，绝不随心跳或定时自动抓拍。
/// </summary>
public static class CameraCapture
{
    /// <summary>调用本机摄像头抓拍一张 JPEG，返回 (JPEG 字节, 摄像头名称)。</summary>
    public static async Task<(byte[] Bytes, string DeviceName)> CaptureJpegAsync()
    {
        var devices = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
        DeviceInformation? dev = null;
        foreach (var d in devices)
        {
            if (d.IsEnabled) { dev = d; break; }
        }
        dev ??= devices.FirstOrDefault();
        if (dev == null)
            throw new InvalidOperationException("未检测到摄像头设备（请检查摄像头连接，以及 Windows 隐私设置是否允许桌面应用访问摄像头）");

        MediaCapture? capture = null;
        try
        {
            capture = new MediaCapture();
            var settings = new MediaCaptureInitializationSettings
            {
                VideoDeviceId = dev.Id,
                StreamingCaptureMode = StreamingCaptureMode.Video,
                PhotoCaptureSource = PhotoCaptureSource.Auto
            };
            await capture.InitializeAsync(settings);

            var props = ImageEncodingProperties.CreateJpeg();
            using var stream = new InMemoryRandomAccessStream();
            await capture.CapturePhotoToStreamAsync(props, stream);
            stream.Seek(0);
            var size = (uint)stream.Size;
            if (size == 0) throw new InvalidOperationException("摄像头未返回图像");
            if (size > 12 * 1024 * 1024) throw new InvalidOperationException("抓拍照片过大（超过 12 MB）");
            var bytes = new byte[size];
            using (var reader = new DataReader(stream.GetInputStreamAt(0)))
            {
                await reader.LoadAsync(size);
                reader.ReadBytes(bytes);
            }
            return (bytes, dev.Name);
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException("摄像头抓拍失败：" + ex.Message, ex);
        }
        finally
        {
            try { capture?.Dispose(); } catch { }
        }
    }
}
