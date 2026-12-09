using CommunityToolkit.Mvvm.Input;
using FitzLauncher.Core.Optimization;

namespace FitzLauncher.App.ViewModels;

/// <summary>Per-game Curve Optimizer value, "Apply recommended" and "Save as game baseline" (SPEC §21).</summary>
public sealed partial class GameDetailsViewModel
{
    private int PowerForTier => PowerTuner.WattsFor(Game, _s.Settings);

    /// <summary>Slider value, -30..0. Moving it gives this game its own value.</summary>
    public double UndervoltValue
    {
        get => UndervoltProfile.Effective(Game, _s.Settings);
        set
        {
            Game.UndervoltCurrent = UndervoltProfile.Clamp((int)Math.Round(value));
            _s.SaveLibrary();
            RefreshUndervolt();
        }
    }

    public string UndervoltReadout
    {
        get
        {
            var v = UndervoltProfile.Effective(Game, _s.Settings);
            return v == 0 ? "0 (stock)" : $"{v} (about {UndervoltProfile.EstimateMv(v)} mV lower, estimate)";
        }
    }

    public string ApplyRecommendedText => $"Apply recommended ({UndervoltProfile.Recommended(Game, _s.Settings, PowerForTier)})";

    public string UndervoltSourceText => (Game.UndervoltBaselineSet ? "Your saved baseline for this game. " : "A starting guess from this game's power limit, not a measurement. ")
        + (Game.UndervoltCurrent is null ? "Using your global setting." : "This game has its own value.");

    private void RefreshUndervolt()
    {
        OnPropertyChanged(nameof(UndervoltValue));
        OnPropertyChanged(nameof(UndervoltReadout));
        OnPropertyChanged(nameof(ApplyRecommendedText));
        OnPropertyChanged(nameof(UndervoltSourceText));
    }

    [RelayCommand]
    private void ApplyRecommendedUndervolt()
    {
        UndervoltProfile.ApplyRecommended(Game, _s.Settings, PowerForTier);
        _s.SaveLibrary();
        RefreshUndervolt();
    }

    [RelayCommand]
    private void SaveUndervoltBaseline()
    {
        Game.UndervoltCurrent ??= UndervoltProfile.Effective(Game, _s.Settings);
        UndervoltProfile.SaveBaseline(Game);
        _s.SaveLibrary();
        RefreshUndervolt();
    }

    [RelayCommand]
    private void UseGlobalUndervolt()
    {
        Game.UndervoltCurrent = null;
        _s.SaveLibrary();
        RefreshUndervolt();
    }
}
