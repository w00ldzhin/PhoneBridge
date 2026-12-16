// GDI+ is Windows-only by design; PhoneBridge ships Windows-only builds.
#pragma warning disable CA1416

using System.Drawing.Imaging;
using ZXing;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace PhoneBridge.Core;

public static class QrPairingQrCode
{
    public static byte[] CreatePng(string payload)
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new QrCodeEncodingOptions
            {
                Width = 400,
                Height = 400,
                Margin = 4,
                ErrorCorrection = ErrorCorrectionLevel.H
            }
        };

        var pixelData = writer.Write(payload);
        using var ms = new MemoryStream();
        using (var bmp = new System.Drawing.Bitmap(
                   pixelData.Width,
                   pixelData.Height,
                   System.Drawing.Imaging.PixelFormat.Format32bppRgb))
        {
            var bitmapData = bmp.LockBits(
                new System.Drawing.Rectangle(0, 0, pixelData.Width, pixelData.Height),
                ImageLockMode.WriteOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            System.Runtime.InteropServices.Marshal.Copy(
                pixelData.Pixels, 0, bitmapData.Scan0, pixelData.Pixels.Length);
            bmp.UnlockBits(bitmapData);
            bmp.Save(ms, ImageFormat.Png);
        }

        return ms.ToArray();
    }
}
