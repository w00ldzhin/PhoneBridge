using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using PhoneBridge.Core;

namespace PhoneBridge.Desktop;

public partial class MainWindow : Window
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;
    private Point? _dragStart;
    private AndroidDevice? _dragDevice;

    public MainWindow()
    {
        InitializeComponent();
        
        var controller = new AdbDeviceController(new AdbProcessRunner());
        var vm = new MainViewModel(controller);
        DataContext = vm;
        
        Loaded += async (_, _) => await vm.InitializeAsync().ConfigureAwait(false);
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        ViewModel.Dispose();
    }

    private void PreviewImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.SelectedDevice is null || ViewModel.CurrentScreen is null) return;

        var image = (System.Windows.Controls.Image)sender;
        var pos = e.GetPosition(image);
        _dragStart = pos;
        _dragDevice = ViewModel.SelectedDevice;
        image.CaptureMouse();
    }

    private void PreviewImage_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is null || _dragDevice is null || ViewModel.CurrentScreen is null) return;

        var image = (System.Windows.Controls.Image)sender;
        var pos = e.GetPosition(image);

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            var dx = Math.Abs(pos.X - _dragStart.Value.X);
            var dy = Math.Abs(pos.Y - _dragStart.Value.Y);

            if (dx > 5 || dy > 5)
            {
                var start = MapToDevice(_dragStart.Value, image);
                var end = MapToDevice(pos, image);
                _ = ViewModel.SwipeAsync((int)start.X, (int)start.Y, (int)end.X, (int)end.Y, 300);
                _dragStart = pos;
            }
        }
    }

    private void PreviewImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var image = (System.Windows.Controls.Image)sender;
        image.ReleaseMouseCapture();

        if (_dragStart is not null && _dragDevice is not null && ViewModel.CurrentScreen is not null)
        {
            var pos = e.GetPosition(image);
            var dx = Math.Abs(pos.X - _dragStart.Value.X);
            var dy = Math.Abs(pos.Y - _dragStart.Value.Y);

            if (dx <= 5 && dy <= 5)
            {
                var devicePoint = MapToDevice(pos, image);
                _ = ViewModel.TapAsync((int)devicePoint.X, (int)devicePoint.Y);
            }
        }

        _dragStart = null;
        _dragDevice = null;
    }

    private void TextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel.SelectedDevice is not null)
        {
            if (!string.IsNullOrWhiteSpace(ViewModel.TextInput))
            {
                _ = ViewModel.SendTextAsync();
            }
            e.Handled = true;
        }
    }

    private Point MapToDevice(Point imagePoint, System.Windows.Controls.Image image)
    {
        var source = image.Source as BitmapSource;
        if (source is null || ViewModel.CurrentScreen is null) return new Point(0, 0);

        var imgWidth = source.PixelWidth;
        var imgHeight = source.PixelHeight;

        var ctrlWidth = image.ActualWidth;
        var ctrlHeight = image.ActualHeight;

        if (ctrlWidth <= 0 || ctrlHeight <= 0) return new Point(0, 0);

        var scaleX = imgWidth / ctrlWidth;
        var scaleY = imgHeight / ctrlHeight;
        var scale = Math.Min(scaleX, scaleY);

        var displayedWidth = imgWidth / scale;
        var displayedHeight = imgHeight / scale;

        var offsetX = (ctrlWidth - displayedWidth) / 2;
        var offsetY = (ctrlHeight - displayedHeight) / 2;

        var x = (imagePoint.X - offsetX) * scale;
        var y = (imagePoint.Y - offsetY) * scale;

        x = Math.Clamp(x, 0, imgWidth - 1);
        y = Math.Clamp(y, 0, imgHeight - 1);

        return new Point((int)x, (int)y);
    }
}
