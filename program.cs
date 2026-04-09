using Serilog;

internal class Program
{
    private static async Task Main(string[] args)
    {
        var options = BridgeOptions.FromEnvironment();
        using var shutdown = new CancellationTokenSource();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.Console(outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .WriteTo.File(
                path: "logs/bridge-.log",
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            shutdown.Cancel();
        };

        try
        {
            var orchestrator = new BridgeOrchestrator(options);
            await orchestrator.RunAsync(shutdown.Token);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Bridge terminated unexpectedly.");
            throw;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}