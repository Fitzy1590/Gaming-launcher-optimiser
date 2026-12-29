using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FitzLauncher.Core.Optimization;

namespace FitzLauncher.App.ViewModels;

/// <summary>Game Mode turned on by hand, with no game: the same controller, options and restore file as a session.</summary>
public sealed partial class MainViewModel
{
    private readonly SemaphoreSlim _gameModeGate = new(1, 1);
    private bool _manualGameMode;

    public string GameModeButtonText => _manualGameMode ? "Turn off Game Mode" : "Turn on Game Mode";
    public bool ShowGameModePill => IsPlaying || _manualGameMode;

    private bool CanToggleGameMode() => !IsPlaying;

    [RelayCommand(CanExecute = nameof(CanToggleGameMode))]
    private async Task ToggleGameModeAsync()
    {
        await _gameModeGate.WaitAsync();
        try
        {
            if (_manualGameMode)
            {
                SetManualGameMode(false);
                await RestoreManualGameModeAsync();
                ShowToast("Game Mode off. Everything it changed has been put back.");
            }
            else
            {
                var report = await ApplyManualGameModeAsync();
                if (report is null) return;
                SetManualGameMode(true);
                var done = report.Count == 0 ? "Nothing needed changing." : string.Join("\n", report);
                ShowToast("Game Mode on.\n" + done + (NotElevated ? "\nSome steps need Fitz to run as administrator." : ""));
            }
        }
        finally { _gameModeGate.Release(); }
    }

    private async Task PauseManualGameModeAsync()
    {
        await _gameModeGate.WaitAsync();
        try { if (_manualGameMode) await RestoreManualGameModeAsync(); }
        finally { _gameModeGate.Release(); }
    }

    private async Task ResumeManualGameModeAsync()
    {
        await _gameModeGate.WaitAsync();
        try { if (_manualGameMode && await ApplyManualGameModeAsync() is null) SetManualGameMode(false); }
        finally { _gameModeGate.Release(); }
    }

    /// <returns>What was done, or null if it failed (and has been put back).</returns>
    private async Task<List<string>?> ApplyManualGameModeAsync()
    {
        try
        {
            // A restart still under way would undo the service pause.
            await _s.GameMode.ServiceRestart;
            var settings = _s.Settings;
            var tuning = SystemAdvisor.Tune(_s.Hardware, settings.GameMode.TrimBackgroundMemory);
            return await Task.Run(async () =>
            {
                var report = _s.GameMode.ActivatePreLaunch(settings.GameMode, tuning, settings.CoreParkingOff);
                report.AddRange(await _s.GameMode.ActivatePostLaunchAsync(settings.GameMode, tuning, [], CancellationToken.None));
                return report;
            });
        }
        catch (Exception e)
        {
            _s.Log.Write("Game Mode (turned on by hand) failed: " + e);
            await RestoreManualGameModeAsync();
            ShowToast("Couldn't turn on Game Mode: " + e.Message);
            return null;
        }
    }

    private async Task RestoreManualGameModeAsync()
    {
        foreach (var line in await Task.Run(_s.GameMode.Restore)) _s.Log.Write("Game Mode off: " + line);
    }

    private void SetManualGameMode(bool on)
    {
        _manualGameMode = on;
        OnPropertyChanged(nameof(GameModeButtonText));
        OnPropertyChanged(nameof(ShowGameModePill));
    }
}
