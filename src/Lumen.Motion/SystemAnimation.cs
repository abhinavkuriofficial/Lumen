using System.Runtime.InteropServices;

namespace Lumen.Motion;

/// <summary>
/// Windows' own "animate windows when minimizing and maximizing" switch.
///
/// Windows does not let other apps change its window animations. So while Motion is on,
/// Lumen turns Windows' animation off (otherwise both would play at once) and turns it
/// back on when Motion is switched off.
///
/// Safety: the change is made for this sign-in only and is NOT written to the user's
/// saved settings. If Lumen ever crashes, signing out or restarting brings Windows'
/// own animation back by itself.
/// </summary>
internal static class SystemAnimation
{
    public static bool IsOn
    {
        get
        {
            var info = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>() };
            return SystemParametersInfo(SPI_GETANIMATION, info.Size, ref info, 0) && info.MinAnimate != 0;
        }
    }

    public static void Set(bool on)
    {
        var info = new AnimationInfo { Size = (uint)Marshal.SizeOf<AnimationInfo>(), MinAnimate = on ? 1 : 0 };
        // SPIF_SENDCHANGE only (no SPIF_UPDATEINIFILE): not saved to the user's profile.
        SystemParametersInfo(SPI_SETANIMATION, info.Size, ref info, SPIF_SENDCHANGE);
    }

    private const uint SPI_GETANIMATION = 0x0048;
    private const uint SPI_SETANIMATION = 0x0049;
    private const uint SPIF_SENDCHANGE = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct AnimationInfo
    {
        public uint Size;
        public int MinAnimate;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, ref AnimationInfo info, uint winIni);
}
