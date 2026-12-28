using SkiaSharp;

namespace WaveSketch;

// Parses stored color strings without throwing. Malformed values fall back to
// the caller's default and are recorded once so the paint loop keeps running.
internal static class ColorParser
{
    public static SKColor Parse(string? hex, SKColor fallback, string field)
    {
        if (string.IsNullOrEmpty(hex)) return fallback;
        if (SKColor.TryParse(hex, out var color)) return color;
        AppLog.WarnOnce("color", $"{field}:{hex}",
            $"Invalid color {field} = \"{hex}\"; using fallback #{fallback.Alpha:X2}{fallback.Red:X2}{fallback.Green:X2}{fallback.Blue:X2}.");
        return fallback;
    }
}
