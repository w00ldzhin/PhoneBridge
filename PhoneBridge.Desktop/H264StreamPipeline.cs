using System.Diagnostics;
using System.IO;
using System.Text;

namespace PhoneBridge.Desktop;

/// <summary>
/// Streams the device screen as H264 (screenrecord) through ffmpeg into raw
/// BGRA frames. If ffmpeg is missing or the stream fails, the caller keeps the
/// screencap fallback pipeline.
/// </summary>
public sealed class H264StreamPipeline : IDisposable
{
    private readonly string _adbPath;
    private readonly string _ffmpegPath;
    private readonly string _serial;
    private readonly CancellationTokenSource _cts = new();

    private Process? _adb;
    private Process? _ffmpeg;

    public event Action<byte[]>? FrameReady;
    public event Action? Failed;

    public string? LastError { get; private set; }
    public string? LastStdErr { get; private set; }

    public int FrameWidth { get; }

    public int FrameHeight { get; }

    public H264StreamPipeline(
        string adbPath,
        string ffmpegPath,
        string serial,
        int screenWidth,
        int screenHeight,
        int frameWidth = 720)
    {
        _adbPath = adbPath;
        _ffmpegPath = ffmpegPath;
        _serial = serial;
        FrameWidth = frameWidth;
        FrameHeight = Math.Max(
            2,
            (int)Math.Round(screenHeight * FrameWidth / (double)screenWidth / 2) * 2);
    }

    public static string FindFfmpeg()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg.exe"),
            Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return "ffmpeg";
    }

    public void Start() => _ = Task.Run(RunLoop);

    private async Task RunLoop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await StreamOnceAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LastError = ex.ToString();
            if (!_cts.IsCancellationRequested)
            {
                Failed?.Invoke();
            }
        }
    }

    private async Task StreamOnceAsync()
    {
        _adb = StartProcess(_adbPath,
            $"-s {_serial} exec-out screenrecord --output-format=h264 --bit-rate 4000000 --time-limit 180 -");
        _ffmpeg = StartProcess(_ffmpegPath,
            $"-hide_banner -loglevel error -f h264 -i pipe:0 -vf scale={FrameWidth}:-2 -f rawvideo -pix_fmt bgr24 pipe:1");

        _ = Task.Run(async () =>
        {
            try
            {
                var sb = new StringBuilder();
                while (true)
                {
                    var line = await _ffmpeg.StandardError.ReadLineAsync().ConfigureAwait(false);
                    if (line is null)
                    {
                        break;
                    }

                    sb.AppendLine(line);
                    LastStdErr = sb.ToString();
                }
            }
            catch (Exception)
            {
            }
        });

        var pump = _adb.StandardOutput.BaseStream.CopyToAsync(
            _ffmpeg.StandardInput.BaseStream, _cts.Token);

        var stdout = _ffmpeg.StandardOutput.BaseStream;
        var frameSize = FrameWidth * FrameHeight * 4;
        var buffer = new byte[frameSize];

        while (!_cts.IsCancellationRequested)
        {
            var read = 0;
            while (read < frameSize)
            {
                var count = await stdout.ReadAsync(buffer.AsMemory(read), _cts.Token).ConfigureAwait(false);
                if (count == 0)
                {
                    return;
                }

                read += count;
            }

            FrameReady?.Invoke((byte[])buffer.Clone());
        }

        try
        {
            await pump.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static Process StartProcess(string fileName, string arguments)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        return Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start {fileName}.");
    }

    public void Dispose()
    {
        _cts.Cancel();
        foreach (var process in new[] { _ffmpeg, _adb })
        {
            try
            {
                if (process is { HasExited: false })
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception)
            {
                // Process may already be gone.
            }
        }

        _cts.Dispose();
    }
}