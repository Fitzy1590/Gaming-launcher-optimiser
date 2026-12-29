using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FitzLauncher.Core.Diagnostics;
using FitzLauncher.Windows;
using FitzLauncher.Windows.Diagnostics;

namespace FitzLauncher.App.ViewModels;

/// <summary>One yes/no question. 0 = not answered, 1 = yes, 2 = no.</summary>
public sealed partial class CoolingQuestion(string key, string text, Action changed) : ObservableObject
{
    public string Key { get; } = key;
    public string Text { get; } = text;
    [ObservableProperty] private int _choice;
    public bool? Answer => Choice switch { 1 => true, 2 => false, _ => null };
    partial void OnChoiceChanged(int value) => changed();
}

public sealed partial class WaterCoolingViewModel : ObservableObject
{
    private readonly string? _consolePath;
    private CoolingFacts _facts = new();

    public WaterCoolingViewModel(string? consolePath)
    {
        _consolePath = consolePath;
        Questions =
        [
            Question(nameof(CoolingAnswers.Leak), "Is any water leaking?"),
            Question(nameof(CoolingAnswers.PoweredThroughFrostBay), "Is the charger plugged into the Frost Bay, with a cable from the Frost Bay to the Apex?"),
            Question(nameof(CoolingAnswers.ExternalBatteryAttached), "Is the external battery attached?"),
            Question(nameof(CoolingAnswers.TubesClickedAndFilled), "Is it filled, with both tubes clicked in?"),
            Question(nameof(CoolingAnswers.BluetoothOn), "Is Bluetooth switched on?"),
            Question(nameof(CoolingAnswers.ConsoleShowsCooler), "After pressing Connect, does OneXConsole show the cooler?"),
            Question(nameof(CoolingAnswers.PumpRunning), "Can you hear or feel the pump?"),
            Question(nameof(CoolingAnswers.WaterMoving), "Is water moving, or does OneXConsole show a flow figure?"),
            Question(nameof(CoolingAnswers.StopsAfterAWhile), "Does it start and then stop after a short time?"),
        ];
    }

    public IReadOnlyList<CoolingQuestion> Questions { get; }
    public ObservableCollection<CoolingFinding> Findings { get; } = [];
    public IReadOnlyList<string> SetupSteps => WaterCoolingDoctor.SetupSteps;
    public IReadOnlyList<string> Maintenance => WaterCoolingDoctor.Maintenance;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _message = "";

    private CoolingQuestion Question(string key, string text) => new(key, text, Diagnose);

    [RelayCommand]
    private async Task RunAsync()
    {
        IsBusy = true;
        try { _facts = await Task.Run(() => WaterCoolingProbe.Read(_consolePath)); }
        finally { IsBusy = false; }
        Diagnose();
    }

    private void Diagnose()
    {
        if (IsBusy) return;
        bool? A(string key) => Questions.First(q => q.Key == key).Answer;
        var answers = new CoolingAnswers(A(nameof(CoolingAnswers.Leak)), A(nameof(CoolingAnswers.PoweredThroughFrostBay)),
            A(nameof(CoolingAnswers.ExternalBatteryAttached)), A(nameof(CoolingAnswers.TubesClickedAndFilled)), A(nameof(CoolingAnswers.BluetoothOn)),
            A(nameof(CoolingAnswers.ConsoleShowsCooler)), A(nameof(CoolingAnswers.PumpRunning)), A(nameof(CoolingAnswers.WaterMoving)),
            A(nameof(CoolingAnswers.StopsAfterAWhile)));
        Findings.Clear();
        foreach (var f in WaterCoolingDoctor.Diagnose(_facts, answers)) Findings.Add(f);
    }

    [RelayCommand]
    private void OpenConsole()
    {
        var path = ConsoleBridge.Locate(_consolePath);
        if (path is null) { Message = "OneXConsole wasn't found. Set its location in Settings, Controllers."; return; }
        Open(path, "OneXConsole");
    }

    [RelayCommand] private void OpenBluetooth() => Open("ms-settings:bluetooth", "Bluetooth settings");

    [RelayCommand] private void OpenGuide() => Open("https://onexplayerstore.com/pages/drivers-and-faqs", "the OneXPlayer guide");

    [RelayCommand]
    private void CopyReport()
    {
        try
        {
            Clipboard.SetText(WaterCoolingDoctor.Report(_facts, Findings));
            Message = "Report copied.";
        }
        catch (System.Runtime.InteropServices.COMException) { Message = "Another program is using the clipboard. Try again."; }
    }

    private void Open(string target, string name)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
            Message = "";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Message = $"Couldn't open {name}: {e.Message}"; }
    }
}
