using System.IO;
using System.Media;

namespace MochiDock.Services;

public static class SoundService
{
    private static SoundPlayer? _popPlayer;
    private static SoundPlayer? _lovePlayer;
    private static bool _initialized;
    private static int _volume = 100;

    /// <summary>Master switch for the short UI sounds (set from settings).</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>Level of these sounds in percent (set from settings), on top of the app's level in the Windows volume mixer.</summary>
    public static int Volume
    {
        get => _volume;
        set
        {
            int percent = Math.Clamp(value, 0, 100);
            if (percent == _volume) return;
            _volume = percent;
            _initialized = false;   // the next sound is made at the new level
        }
    }

    // Only the running app makes a sound. The tests and render harnesses load the same code in another process, which has its own
    // entry in the Windows volume mixer (100% until someone changes it), so their pops ignored the volume set for MochiDock.
    internal static bool CanPlay => Enabled && _volume > 0 && System.Windows.Application.Current is App;

    // The sounds are synthesised (MochiDock.Core.UiSounds), so there is no audio file to ship or to go missing.
    private static void Init()
    {
        if (_initialized) return;
        try
        {
            _popPlayer = new SoundPlayer(new MemoryStream(MochiDock.Core.UiSounds.AtVolume(MochiDock.Core.UiSounds.Pop(), _volume)));
            _popPlayer.Load();
            _lovePlayer = new SoundPlayer(new MemoryStream(MochiDock.Core.UiSounds.AtVolume(MochiDock.Core.UiSounds.Love(), _volume)));
            _lovePlayer.Load();
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Sound", logEx); }
        _initialized = true;
    }

    public static void PlayNotificationSound()
    {
        if (!CanPlay) return;
        try
        {
            Init();
            _popPlayer?.Play();
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Sound", logEx); }
    }

    public static void PlayPetSound()
    {
        if (!CanPlay) return;
        try
        {
            Init();
            _lovePlayer?.Play();
        }
        catch (System.Exception logEx) { MochiDock.Services.AppLog.Warn("Sound", logEx); }
    }
}
