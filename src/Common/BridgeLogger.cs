using System.Globalization;

internal static class BridgeLogger
{
    public static void Log(string level, string message, BridgeState? state = null)
    {
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var statePart = state.HasValue ? $" [{state}]" : string.Empty;
        Console.WriteLine($"{stamp} [{level}]{statePart} {message}");
    }
}
