<<<<<<< HEAD
# Inserata TCP Bridge

A TCP bridge between a robot and a camera, written in C# (`.NET 8`), with a local simulator for end-to-end testing.

## 1. What this project does

This project runs a bridge application that:
- listens for the robot over TCP,
- connects to the camera over TCP,
- controls the measurement flow using a state machine,
- converts camera data into the format expected by the robot,
- handles timeouts and reconnects.

The repository contains two executables:
- `InserataBridge.csproj` - the production bridge,
- `SimulatorHarness/SimulatorHarness.csproj` - camera+robot simulator for local testing.

## 2. Requirements

- Windows + PowerShell
- `.NET SDK 8.x`

Check SDK installation:

```powershell
dotnet --list-sdks
```

## 3. Project structure

- `program.cs` - thin bootstrap (`Main`)
- `src/Bridge/BridgeOrchestrator.cs` - main loop, exception handling, reconnect logic
- `src/Bridge/BridgeStateMachine.cs` - state transition logic
- `src/Transport/CameraClient.cs` - camera TCP communication
- `src/Transport/RobotServer.cs` - robot TCP communication
- `src/Transport/DelimitedMessageReader.cs` - TCP framing/buffer reader
- `src/Protocol/ProtocolParser.cs` - parsing and measurement conversion
- `src/Common/BridgeOptions.cs` - configuration and environment loading
- `src/Common/BridgeLogger.cs` - shared logging
- `SimulatorHarness/Program.cs` - test scenario runner
- `SimulatorHarness/scenarios/*.json` - test scenarios
- `run-local-tests.ps1` - script for the full local test suite

## 4. Bridge configuration (environment variables)

The bridge works with defaults, but you can override them:

- `BRIDGE_CAMERA_IP` (default `192.168.0.10`)
- `BRIDGE_CAMERA_PORT` (default `8500`)
- `BRIDGE_HOST_IP` (default `192.168.0.30`)
- `BRIDGE_SERVER_PORT` (default `21`)
- `BRIDGE_ALLOWED_ROBOT_IP` (default `192.168.0.5`)

Example for local testing:

```powershell
$env:BRIDGE_CAMERA_IP = "127.0.0.1"
$env:BRIDGE_CAMERA_PORT = "18500"
$env:BRIDGE_HOST_IP = "127.0.0.1"
$env:BRIDGE_SERVER_PORT = "12021"
$env:BRIDGE_ALLOWED_ROBOT_IP = "127.0.0.1"
```

## 5. Run the bridge manually

From the project folder:

```powershell
dotnet run --project .\InserataBridge.csproj
```

Stop with: `Ctrl + C`

## 6. Run full local tests

Recommended one-command flow:

```powershell
powershell -ExecutionPolicy Bypass -File .\run-local-tests.ps1
```

The script:
1. sets local env values (`127.0.0.1`),
2. starts the bridge process,
3. runs simulator scenarios one by one,
4. stops the bridge process in `finally`.

Scenarios executed by the script:
- `happy-path.json`
- `transport-fragmentation.json`
- `resilience-reconnect.json`
- `timeout-recovery.json`

Expected success line:
- `All local scenarios passed.`

## 7. What each scenario validates

- `happy-path` - standard measurement flow and quality check
- `transport-fragmentation` - split/combined TCP frames
- `resilience-reconnect` - robot disconnect and reconnect handling
- `timeout-recovery` - camera response timeout and recovery after reconnect

## 8. Protocol summary

Robot commands (input to bridge):
- `Offset1_Request`
- `Start_Measurement`
- `Gap_Width`
- `Offset2_Request`
- `Quality_Check`

Example bridge responses to robot:
- `(0.012345)` - valid measurement in meters
- `(1)` / `(0)` - quality result
- `(ERR_NO_DATA)` - requested value before data is available
- `(ERR_BAD_QUALITY)` - unparseable quality payload from camera

## 9. Timeouts and resilience behavior

Default limits:
- camera connect: `5s`
- robot read: `8s`
- camera read: `8s`
- write: `4s`
- reconnect delay: `500ms`

On `TimeoutException`, `IOException`, or `SocketException`, the bridge:
1. resets both connections,
2. waits briefly,
3. reconnects camera and robot,
4. returns to waiting for robot messages.

## 10. Build and commit-ready state

Build commands:

```powershell
dotnet build .\InserataBridge.csproj
dotnet build .\SimulatorHarness\SimulatorHarness.csproj
```

The `.gitignore` excludes:
- `bin/`, `obj/`
- IDE files (`.vs/`, `.vscode/`, `*.user`, `*.suo`)
- local backups `backup_*.txt`

## 11. Common issues

- `No .NET SDKs were found`
  - install `.NET SDK 8`
- Bridge rejects robot connection
  - verify `BRIDGE_ALLOWED_ROBOT_IP`
- Script exits after tests
  - expected behavior; bridge is stopped in `finally`
- Missing measurement response
  - check command order (`Start_Measurement` before `Gap_Width` / `Offset2_Request`)

## 12. Quick start (TL;DR)

```powershell
dotnet build .\InserataBridge.csproj
dotnet build .\SimulatorHarness\SimulatorHarness.csproj
powershell -ExecutionPolicy Bypass -File .\run-local-tests.ps1
```

If you see `All local scenarios passed.`, the project is in a good, commit-ready state.
=======
# camera-robot
Camera robot
>>>>>>> 936abaebd86172ab625617ba4a3cc3b536b5a0ac
