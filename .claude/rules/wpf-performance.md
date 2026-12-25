---
paths: ["**/*.xaml", "**/FitzLauncher.App/**/*.cs"]
---

# WPF performance (details: the `wpf-performance` skill)

1. A list that can grow with the library virtualises. A `ScrollViewer` around it, `CanContentScroll="False"` or grouping without `IsVirtualizingWhenGrouping` switches that off.
2. Images decode at display size through `ImageLoader` (`OnLoad` and `Freeze`).
3. Unsubscribe static events and stop timers when a window closes.
4. No disk, process, registry or network work on the UI thread; never `DispatcherPriority.Send`.
