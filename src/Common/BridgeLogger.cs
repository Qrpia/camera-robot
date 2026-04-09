using Serilog;

internal static class BridgeLogger
{
    public static void Log(string level, string message, BridgeState? state = null)
    {
        var scopedMessage = state.HasValue ? $"[{state}] {message}" : message;
        switch (level.ToUpperInvariant())
        {
            case "WARN":
                Serilog.Log.Warning(scopedMessage);
                break;
            case "ERROR":
                Serilog.Log.Error(scopedMessage);
                break;
            default:
                Serilog.Log.Information(scopedMessage);
                break;
        }
    }
}
