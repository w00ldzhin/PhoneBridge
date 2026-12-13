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

    private async void PairButton_Click(object sender, RoutedEventArgs e)
    {
        var ipPort = IpPortBox.Text.Trim();
        var code = CodeBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(ipPort) || string.IsNullOrWhiteSpace(code))
        {
            MessageBox.Show("Please enter both IP:port and pairing code");
            return;
        }

        if (!ipPort.Contains(':'))
        {
            MessageBox.Show("IP:port format required (e.g. 192.168.1.100:38201)");
            return;
        }

        var parts = ipPort.Split(':');
        if (!int.TryParse(parts[1], out var port))
        {
            MessageBox.Show("Invalid port number");
            return;
        }

        var ip = parts[0];

        if (code.Length != 6 || !code.All(char.IsDigit))
        {
            MessageBox.Show("Pairing code must be 6 digits");
            return;
        }

        IsEnabled = false;
        PairButton.Content = "Pairing...";

        try
        {
            var success = await _qrServer.PairWithCodeAsync(ip, port, code);
            if (success)
            {
                MessageBox.Show("Paired and connected successfully!", "Success");
                DialogResult = true;
                Close();
            }
            else
            {
                MessageBox.Show("Pairing failed. Check code and try again.");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Pairing error: {ex.Message}");
        }
        finally
        {
            IsEnabled = true;
            PairButton.Content = "Pair & Connect";
        }
    }
}