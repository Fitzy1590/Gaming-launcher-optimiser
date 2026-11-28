using FitzLauncher.Core.Audio;

namespace FitzLauncher.App.ViewModels;

public sealed partial class GameDetailsViewModel
{
    /// <summary>0 = default from Settings; 1 = Off, 2 = Clarity, 3 = Footsteps (SPEC §19).</summary>
    public int GameAudioIndex
    {
        get => Game.AudioProfile is { } p ? (int)p + 1 : 0;
        set
        {
            Game.AudioProfile = value <= 0 ? null : (AudioProfile)(value - 1);
            _s.SaveLibrary();
            OnPropertyChanged();
        }
    }
}
