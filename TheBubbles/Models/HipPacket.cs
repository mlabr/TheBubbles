using System;
using System.Globalization;
using System.Text;
using Avalonia;

namespace TheBubbles.Models;

internal static class HipPacket
{
    public static bool TryParse(byte[] bytes, GameSettings settings, out Point? position)
    {
        position = null;
        string message = Encoding.ASCII.GetString(bytes);
        if (!message.StartsWith("HA-", StringComparison.Ordinal))
            return false;

        string[] fields = message.TrimEnd('\0', '\r', '\n').Split('-');
        if (fields.Length < 2)
            return false;

        if (fields[1] == "0199")
            return true;

        if (fields[1] != "0101" || fields.Length < 5 ||
            !TryReadCoordinate(fields[3], settings.Width, out double x) ||
            !TryReadCoordinate(fields[4], settings.Height, out double y))
            return false;

        position = new Point(x, y);
        return true;
    }

    private static bool TryReadCoordinate(string field, int limit, out double value) =>
        double.TryParse(field, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite |
            NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out value)
        && value >= 0 && value < limit;
}
