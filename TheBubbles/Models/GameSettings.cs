using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text.Json;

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

    private const string DefaultReloadFile = "reload2.mp3";
    private const string DefaultMissedFile = "missed.mp3";
    public string ReloadFile { get; init; } = DefaultReloadFile;
    public string MissedFile { get; init; } = DefaultMissedFile;

    private static readonly string SettingsPath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static GameSettings Load()
    {
        Dictionary<string, JsonElement> values;
        try
        {
            values = ReadSettings();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not read {0}: {1}", SettingsPath, error.Message);
            values = [];
        }

        string? ReadString(string key)
        {
            JsonElement value = values.GetValueOrDefault(key);
            string? text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        long ReadInteger(string key, long fallback)
        {
            JsonElement value = values.GetValueOrDefault(key);
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number))
                return number;

            return long.TryParse(ReadString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)
                ? number : fallback;
        }

        int ReadInRange(string key, int fallback, int min, int max = int.MaxValue)
        {
            long number = ReadInteger(key, fallback);
            return number >= min && number <= max ? (int)number : fallback;
        }

        bool ReadBool(string key, bool fallback) =>
            bool.TryParse(values.GetValueOrDefault(key).ToString(), out bool value) ? value : fallback;

        long latency = ReadInteger("hipLatencyMs", 0);
        if (latency > MaxHipLatencyMs)
            TrySaveInt("hipLatencyMs", MaxHipLatencyMs);

        int minSpeed = ReadInRange("bubbleSpeedMin", 1, 0, 100);
        return new GameSettings(
            Width: ReadInRange("playfieldWidth", 640, 300, 7680),
            Height: ReadInRange("playfieldHeight", 480, 100, 4320),
            BubbleCount: ReadInRange("bubbleCount", 10, 1, 20),
            SpeedMin: minSpeed,
            SpeedMax: ReadInRange("bubbleSpeedMax", Math.Max(5, minSpeed), minSpeed, 100),
            HipEnabled: ReadBool("hipEnabled", true),
            Address: IPAddress.TryParse(ReadString("ip"), out IPAddress? address) ? address : IPAddress.Loopback,
            Port: ReadInRange("port", 45101, 1, 65535),
            SoundEnabled: ReadBool("soundEnabled", true),
            HitFile: ReadString("hitFile") ?? "hit.mp3",
            RoundTimeSeconds: ReadInRange("roundTimeSeconds", 30, 1),
            ReloadPenaltySeconds: ReadInRange("reloadPenaltySeconds", 7, 0),
            ZoomPercent: (int)Math.Clamp(ReadInteger("zoomPercent", MinZoomPercent), MinZoomPercent, MaxZoomPercent),
            HipLatencyMs: (int)Math.Clamp(latency, 0, MaxHipLatencyMs))
        {
            ReloadFile = ReadString("reloadFile") ?? DefaultReloadFile,
            MissedFile = ReadString("missedFile") ?? DefaultMissedFile
        };
    }

    public static bool TrySaveZoom(int percent) =>
        TrySaveInt("zoomPercent", Math.Clamp(percent, MinZoomPercent, MaxZoomPercent));

    private static bool TrySaveInt(string key, int value)
    {
        string temporaryPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            var settings = ReadSettings();
            settings[key] = JsonSerializer.SerializeToElement(value);
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, JsonOptions) + Environment.NewLine);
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

    private static Dictionary<string, JsonElement> ReadSettings()
    {
        try
        {
            // Both reading and updating use the last occurrence of a duplicate key.
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(SettingsPath))
                ?? throw new JsonException("Expected a JSON object.");
        }
        catch (FileNotFoundException)
        {
            return [];
        }
    }
}
