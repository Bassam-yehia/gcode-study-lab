using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GCodeStudyLab;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? screenshotPath = null;
        int? tabIndex = null;
        int? lineNumber = null;

        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i] == "--screenshot" && i + 1 < e.Args.Length)
                screenshotPath = e.Args[++i];
            else if (e.Args[i] == "--tab" && i + 1 < e.Args.Length && int.TryParse(e.Args[++i], out int t))
                tabIndex = t;
            else if (e.Args[i] == "--line" && i + 1 < e.Args.Length && int.TryParse(e.Args[++i], out int l))
                lineNumber = l;
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        if (!string.IsNullOrWhiteSpace(screenshotPath))
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                if (tabIndex.HasValue)
                    window.SelectInspectorTab(tabIndex.Value);
                if (lineNumber.HasValue)
                    window.SelectLineNumber(lineNumber.Value);

                window.UpdateLayout();
                window.FitGraphView();
                window.UpdateLayout();

                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
                {
                    CaptureWindow(window, screenshotPath);
                    Shutdown(0);
                });
            });
        }
    }

    private static void CaptureWindow(Window window, string outputPath)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        int width = Math.Max(1, (int)Math.Round(window.ActualWidth));
        int height = Math.Max(1, (int)Math.Round(window.ActualHeight));

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(window);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(outputPath);
        encoder.Save(fs);
    }
}
