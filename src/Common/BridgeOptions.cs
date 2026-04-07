internal sealed class BridgeOptions
{
    public string CameraIpAddress { get; init; } = "192.168.0.10";
    public int CameraPort { get; init; } = 8500;
    public string ProgramContinuousMeasurement { get; init; } = "4";
    public string ProgramSingleMeasurement { get; init; } = "6";
    public string ProgramQuality { get; init; } = "3";

    public string AllowedRobotIp { get; init; } = "192.168.0.5";
    public string HostIpAddress { get; init; } = "192.168.0.30";
    public int ServerPort { get; init; } = 21;

    public TimeSpan CameraConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan RobotReadTimeout { get; init; } = TimeSpan.FromSeconds(8);
    public TimeSpan CameraReadTimeout { get; init; } = TimeSpan.FromSeconds(8);
    public TimeSpan WriteTimeout { get; init; } = TimeSpan.FromSeconds(4);
    public TimeSpan ReconnectDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    public static BridgeOptions FromEnvironment()
    {
        return new BridgeOptions
        {
            CameraIpAddress = GetEnvString("BRIDGE_CAMERA_IP", "192.168.0.10"),
            CameraPort = GetEnvInt("BRIDGE_CAMERA_PORT", 8500),
            AllowedRobotIp = GetEnvString("BRIDGE_ALLOWED_ROBOT_IP", "192.168.0.5"),
            HostIpAddress = GetEnvString("BRIDGE_HOST_IP", "192.168.0.30"),
            ServerPort = GetEnvInt("BRIDGE_SERVER_PORT", 21)
        };
    }

    private static string GetEnvString(string envName, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(envName);
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    private static int GetEnvInt(string envName, int fallback)
    {
        var value = Environment.GetEnvironmentVariable(envName);
        return int.TryParse(value, out var parsed) ? parsed : fallback;
    }
}
