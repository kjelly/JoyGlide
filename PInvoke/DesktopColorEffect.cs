using System.Runtime.InteropServices;

namespace JoyGlide;

internal interface IDesktopColorEffect
{
    bool Initialize();
    bool Read(float[] matrix);
    bool Write(float[] matrix);
    void Uninitialize();
}

internal sealed class DesktopColorEffect : IDesktopColorEffect
{
    [DllImport("Magnification.dll")]
    private static extern bool MagInitialize();
    [DllImport("Magnification.dll")]
    private static extern bool MagGetFullscreenColorEffect([Out] float[] matrix);
    [DllImport("Magnification.dll")]
    private static extern bool MagSetFullscreenColorEffect([In] float[] matrix);
    [DllImport("Magnification.dll")]
    private static extern bool MagUninitialize();

    public bool Initialize() => MagInitialize();
    public bool Read(float[] matrix) => MagGetFullscreenColorEffect(matrix);
    public bool Write(float[] matrix) => MagSetFullscreenColorEffect(matrix);
    public void Uninitialize() => MagUninitialize();
}
