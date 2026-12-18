using System;
using System.Collections.Generic;
using MiniAudioEx.Core.AdvancedAPI;
using MiniAudioEx.Native;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace TheBubbles.Models;

internal sealed class GameAudio : IDisposable
{
    private readonly bool _enabled;
    private readonly Dictionary<string, MaSound> _linuxSamples = [];
    private MaEngine? _engine;

    public GameAudio(GameSettings settings)
    {
        _enabled = settings.SoundEnabled && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux());
        if (!_enabled)
            return;

        if (OperatingSystem.IsLinux())
        {
            try
            {
                _engine = new MaEngine();
                var result = _engine.Initialize();
                if (result != ma_result.success)
                {
                    Trace.TraceWarning("Could not initialize miniaudio: {0}", result);
                    Dispose();
                    return;
                }
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                Trace.TraceWarning("Could not load miniaudio: {0}", error.Message);
                return;
            }
        }
        Open("bubbles_hit", settings.HitFile);
        Open("bubbles_miss", settings.MissedFile);
        Open("bubbles_reload", settings.ReloadFile);
    }

    private void Open(string alias, string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "data", fileName);
        if (_engine is not null)
        {
            var sample = new MaSound();
            var result = sample.InitializeFromFile(_engine, path, ma_sound_flags.decode);
            if (result == ma_result.success)
                _linuxSamples.Add(alias, sample);
            else
            {
                sample.Dispose();
                Trace.TraceWarning("Could not load audio file {0}: {1}", path, result);
            }
            return;
        }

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
            PlaySample("bubbles_hit");
        else if (outcome.Result == ShotResult.Miss)
            PlaySample("bubbles_miss");

        if (outcome.Reloaded)
            PlaySample("bubbles_reload");
    }

    private void PlaySample(string alias)
    {
        if (OperatingSystem.IsWindows())
            Send($"play {alias} from 0");
        else if (_linuxSamples.TryGetValue(alias, out var sample))
        {
            sample.SeekToPCMFrame(0);
            sample.Start();
        }
    }

    public void Dispose()
    {
        if (!_enabled)
            return;

        if (OperatingSystem.IsLinux())
        {
            foreach (var sample in _linuxSamples.Values)
                sample.Dispose();
            _linuxSamples.Clear();
            _engine?.Dispose();
            _engine = null;
            return;
        }
        Send("close bubbles_hit");
        Send("close bubbles_miss");
        Send("close bubbles_reload");
    }

    private static int Send(string command) => MciSendString(command, IntPtr.Zero, 0, IntPtr.Zero);

    [DllImport("winmm.dll", EntryPoint = "mciSendStringW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MciSendString(string command, IntPtr result, int length, IntPtr callback);
}
