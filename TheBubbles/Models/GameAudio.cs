using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace TheBubbles.Models;

internal sealed class GameAudio : IDisposable
{
    private readonly bool _enabled;

    public GameAudio(GameSettings settings)
    {
        _enabled = settings.SoundEnabled && OperatingSystem.IsWindows();
        if (!_enabled)
            return;

        Open("bubbles_hit", settings.HitFile);
        Open("bubbles_miss", settings.MissedFile);
        Open("bubbles_reload", settings.ReloadFile);
    }

    private static void Open(string alias, string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", fileName);
        if (File.Exists(path) && !path.Contains('"'))
        {
            int error = Send($"open \"{path}\" type mpegvideo alias {alias}");
            if (error != 0)
                Trace.TraceWarning("Audio file {0} could not be opened (MCI {1}).", fileName, error);
        }
    }

    public void Play(ShotOutcome outcome)
    {
        if (!_enabled)
            return;

        if (outcome.Result == ShotResult.Hit)
            Send("play bubbles_hit from 0");
        else if (outcome.Result == ShotResult.Miss)
            Send("play bubbles_miss from 0");

        if (outcome.Reloaded)
            Send("play bubbles_reload from 0");
    }

    public void Dispose()
    {
        if (!_enabled)
            return;

        Send("close bubbles_hit");
        Send("close bubbles_miss");
        Send("close bubbles_reload");
    }

    private static int Send(string command) => MciSendString(command, IntPtr.Zero, 0, IntPtr.Zero);

    [DllImport("winmm.dll", EntryPoint = "mciSendStringW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MciSendString(string command, IntPtr result, int length, IntPtr callback);
}
