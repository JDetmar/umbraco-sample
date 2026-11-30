using System.Globalization;

namespace UmbracoSample.Components;

/// <summary>File sizes as people read them, in binary units with one decimal place: 512 bytes, 1.5 KB, 2.3 MB.</summary>
public static class FileSize
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB"];

    public static string Format(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);

        if (bytes < 1024)
        {
            return bytes == 1 ? "1 byte" : $"{bytes} bytes";
        }

        double size = bytes;
        var unit = -1;
        while (size >= 1024 && unit < Units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        // Rounding up to 1024 of a unit reads as the next unit, as a person would say it.
        if (Math.Round(size, 1) >= 1024 && unit < Units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{size:0.#} {Units[unit]}");
    }
}
