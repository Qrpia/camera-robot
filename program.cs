internal class Program
{
    private static async Task Main(string[] args)
    {
        var options = BridgeOptions.FromEnvironment();
        using var shutdown = new CancellationTokenSource();

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            shutdown.Cancel();
        };

        var orchestrator = new BridgeOrchestrator(options);
        await orchestrator.RunAsync(shutdown.Token);
    }
}