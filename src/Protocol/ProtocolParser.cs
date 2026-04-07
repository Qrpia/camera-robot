using System.Globalization;

internal static class ProtocolParser
{
    public static bool TryParseQualityResult(string cameraMessage, out bool qualityOk)
    {
        qualityOk = false;
        if (string.IsNullOrWhiteSpace(cameraMessage))
        {
            return false;
        }

        var normalized = cameraMessage.Trim().ToUpperInvariant();
        if (normalized == "1" || normalized == "OK")
        {
            qualityOk = true;
            return true;
        }

        if (normalized == "0" || normalized == "NG" || normalized == "NOT_OK")
        {
            qualityOk = false;
            return true;
        }

        return false;
    }

    public static string ConvertSingleCameraData(string cameraMessage)
    {
        if (string.IsNullOrWhiteSpace(cameraMessage))
        {
            return "0";
        }

        cameraMessage = cameraMessage.Trim();
        if (cameraMessage.StartsWith("+", StringComparison.Ordinal))
        {
            cameraMessage = cameraMessage[1..];
        }

        if (!double.TryParse(cameraMessage, NumberStyles.Float, CultureInfo.InvariantCulture, out var valueMm))
        {
            return "0";
        }

        var valueMeters = valueMm / 1000.0;
        return valueMeters.ToString("0.######", CultureInfo.InvariantCulture);
    }

    public static (string, string) ConvertDoubleCameraData(string cameraMessage)
    {
        if (string.IsNullOrWhiteSpace(cameraMessage))
        {
            return ("0", "0");
        }

        var parts = cameraMessage.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return ("0", "0");
        }

        var first = ConvertSingleCameraData(parts[0]);
        var second = ConvertSingleCameraData(parts[1]);
        return (first, second);
    }
}
