param(
    [string]$BridgeProject = ".\InserataBridge.csproj",
    [string]$HarnessProject = ".\SimulatorHarness\SimulatorHarness.csproj"
)

$ErrorActionPreference = "Stop"

$env:BRIDGE_CAMERA_IP = "127.0.0.1"
$env:BRIDGE_CAMERA_PORT = "18500"
$env:BRIDGE_HOST_IP = "127.0.0.1"
$env:BRIDGE_SERVER_PORT = "12021"
$env:BRIDGE_ALLOWED_ROBOT_IP = "127.0.0.1"

$bridgeProcess = Start-Process -FilePath "dotnet" -ArgumentList @("run", "--project", $BridgeProject) -PassThru

try {
    Start-Sleep -Seconds 2

    $scenarios = @(
        ".\SimulatorHarness\scenarios\happy-path.json",
        ".\SimulatorHarness\scenarios\transport-fragmentation.json",
        ".\SimulatorHarness\scenarios\resilience-reconnect.json",
        ".\SimulatorHarness\scenarios\timeout-recovery.json"
    )

    foreach ($scenario in $scenarios) {
        Write-Host "Running scenario: $scenario"
        dotnet run --project $HarnessProject -- $scenario
        if ($LASTEXITCODE -ne 0) {
            throw "Scenario failed: $scenario"
        }
    }

    Write-Host "All local scenarios passed."
}
finally {
    if ($null -ne $bridgeProcess -and !$bridgeProcess.HasExited) {
        Stop-Process -Id $bridgeProcess.Id -Force
    }
}
