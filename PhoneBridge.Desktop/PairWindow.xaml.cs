using System.Windows;
using PhoneBridge.Core;

namespace PhoneBridge.Desktop;

public partial class PairWindow : Window
{
    private readonly QrPairingServer _qrServer;
    private readonly CancellationToken _cancellationToken;

    public PairWindow(QrPairingServer qrServer, CancellationToken cancellationToken)
    {
        InitializeComponent();
        _qrServer = qrServer;
        _cancellationToken = cancellationToken;

        _qrServer.OnStatusChanged += status => Dispatcher.Invoke(() => QrStatusText.Text = status);
        _qrServer.OnPaired += () => Dispatcher.Invoke(() => 
        {
            MessageBox.Show("Paired and connected successfully!", "Success");
            DialogResult = true;
            Close();
        });

        Loaded += async (_, _) => await LoadQrCodeAsync().ConfigureAwait(false);
    }

    private async Task LoadQrCodeAsync()
    {
        try
        {
            var pngBytes = _qrServer.GetQrCodePngBytes();
            if (pngBytes != null && pngBytes.Length > 0)
            {
                using var ms = new System.IO.MemoryStream(pngBytes);
                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.StreamSource = ms;
                bitmap.EndInit();
                bitmap.Freeze();
                QrImage.Source = bitmap;
            }
            QrStatusText.Text = "Scan QR code with phone camera to pair";
        }
        catch (Exception ex)
        {
            QrStatusText.Text = $"Failed to load QR: {ex.Message}";
        }
    }
}