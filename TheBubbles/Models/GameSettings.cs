using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TheBubbles.Models;

internal sealed record GameSettings(
    int Width, int Height, int BubbleCount, int SpeedMin, int SpeedMax,
    bool HipEnabled, IPAddress Address, int Port, bool SoundEnabled, string HitFile,
    int RoundTimeSeconds, int ReloadPenaltySeconds, int ZoomPercent = GameSettings.MinZoomPercent,
    int HipLatencyMs = 0)
{
    public const int MinZoomPercent = 100;
    public const int MaxZoomPercent = 200;
    public const int MaxHipLatencyMs = 1000;

    private static readonly string SettingsPath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static GameSettings Load()
    {
        FileSettings file = LoadJson();
        int hipLatencyMs = (int)Math.Clamp(file.HipLatencyMs ?? 0, 0, MaxHipLatencyMs);
        if (file.HipLatencyMs > MaxHipLatencyMs)
            TrySaveInt("hipLatencyMs", hipLatencyMs);

        int minSpeed = file.BubbleSpeedMin is >= 0 and <= 100 ? file.BubbleSpeedMin.Value : 1;
        return new GameSettings(
            file.PlayfieldWidth is >= 300 and <= 7680 ? file.PlayfieldWidth.Value : 640,
            file.PlayfieldHeight is >= 100 and <= 4320 ? file.PlayfieldHeight.Value : 480,
            file.BubbleCount is >= 1 and <= 20 ? file.BubbleCount.Value : 10,
            minSpeed,
            file.BubbleSpeedMax is int maxSpeed && maxSpeed >= minSpeed && maxSpeed <= 100
                ? maxSpeed : Math.Max(5, minSpeed),
            file.HipEnabled ?? true,
            IPAddress.TryParse(file.Ip, out IPAddress? address) ? address : IPAddress.Loopback,
            file.Port is >= 1 and <= 65535 ? file.Port.Value : 45101,
            file.SoundEnabled ?? true,
            string.IsNullOrWhiteSpace(file.HitFile) ? "hit.mp3" : file.HitFile,
            file.RoundTimeSeconds is > 0 ? file.RoundTimeSeconds.Value : 30,
            file.ReloadPenaltySeconds is >= 0 ? file.ReloadPenaltySeconds.Value : 7,
            Math.Clamp(file.ZoomPercent ?? MinZoomPercent, MinZoomPercent, MaxZoomPercent),
            hipLatencyMs);
    }

    public static bool TrySaveZoom(int percent) =>
        TrySaveInt("zoomPercent", Math.Clamp(percent, MinZoomPercent, MaxZoomPercent));

    private static bool TrySaveInt(string key, int value)
    {
        string temporaryPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            JsonObject settings = ReadSettingsForUpdate();
            settings[key] = value;
            File.WriteAllText(temporaryPath, settings.ToJsonString(JsonOptions) + Environment.NewLine);
            File.Move(temporaryPath, SettingsPath, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not save {0} to {1}: {2}", key, SettingsPath, error.Message);
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not remove {0}: {1}", temporaryPath, cleanupError.Message);
            }

            return false;
        }
    }

    private static JsonObject ReadSettingsForUpdate()
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject
                ?? throw new JsonException("Expected a JSON object.");
        }
        catch (FileNotFoundException)
        {
            return new JsonObject();
        }
    }

    private static FileSettings LoadJson()
    {
        try
        {
            return File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize<FileSettings>(File.ReadAllText(SettingsPath), JsonOptions) ?? new FileSettings()
                : new FileSettings();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not read {0}: {1}", SettingsPath, error.Message);
            return new FileSettings();
        }
    }

    private sealed record FileSettings(
        string? Ip = null,
        int? Port = null,
        int? RoundTimeSeconds = null,
        int? BubbleCount = null,
        int? ReloadPenaltySeconds = null,
        int? PlayfieldWidth = null,
        int? PlayfieldHeight = null,
        int? BubbleSpeedMin = null,
        int? BubbleSpeedMax = null,
        bool? HipEnabled = null,
        bool? SoundEnabled = null,
        string? HitFile = null,
        int? ZoomPercent = null,
        long? HipLatencyMs = null);
}
