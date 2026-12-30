using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FitzLauncher.App.ViewModels;
using Page = FitzLauncher.App.ViewModels.Page;

namespace FitzLauncher.App.Services;

/// <summary>
/// <c>--page-pictures &lt;folder&gt;</c>: opens every page, saves a picture of each and closes with exit code 0 (1 on an error).
/// Used by the build on GitHub to check that the app starts and its pages draw (SPEC §25). Reads only.
/// </summary>
public static class PagePictures
{
    public const string Flag = "--page-pictures";

    public static string? FolderFrom(string[] args)
    {
        var i = Array.IndexOf(args, Flag);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    public static async Task SaveAllAsync(Window window, MainViewModel vm, string folder, Action<string> log)
    {
        var code = 1;
        try
        {
            Directory.CreateDirectory(folder);
            window.WindowState = WindowState.Normal;
            (window.Width, window.Height) = (1280, 800);
            await Task.Delay(TimeSpan.FromSeconds(8)); // first scan and device check
            foreach (var page in Enum.GetValues<Page>())
            {
                vm.Page = page;
                await SaveAsync(window, Path.Combine(folder, $"{page}.png"));
            }
            // Settings categories start closed, so open some to check their contents draw.
            vm.Page = Page.Settings;
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            foreach (var name in new[] { "Controllers and game help", "Logs and troubleshooting" })
            {
                if (Find<Expander>(window, e => Equals(e.Header, name)) is not { } category) continue;
                category.IsExpanded = true;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                category.BringIntoView();
                await SaveAsync(window, Path.Combine(folder, $"Settings-{name.Split(' ')[0]}.png"));
                category.IsExpanded = false;
            }
            if (vm.Games.FirstOrDefault() is { } game)
            {
                vm.Page = Page.Library;
                vm.Selected = game;
                await SaveAsync(window, Path.Combine(folder, "Game.png"));
                if (Find<Controls.DipTimeline>(window) is { } dips)
                {
                    dips.BringIntoView();
                    await SaveAsync(window, Path.Combine(folder, "Game-dips.png"));
                }
            }
            code = 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            log("Page pictures failed: " + e);
        }
        Application.Current.Shutdown(code);
    }

    private static async Task SaveAsync(Window window, string file)
    {
        await Task.Delay(1200);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var root = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var dc = backdrop.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        bitmap.Render(backdrop);
        bitmap.Render(root);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        await using var stream = File.Create(file);
        png.Save(stream);
    }

    private static T? Find<T>(DependencyObject from, Func<T, bool>? match = null) where T : UIElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T { IsVisible: true } hit && (match is null || match(hit))) return hit;
            if (Find(child, match) is { } deeper) return deeper;
        }
        return null;
    }
}
