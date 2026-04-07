using System.Net.Sockets;

internal sealed class BridgeOrchestrator
{
    private readonly BridgeOptions _options;
    private readonly CameraClient _cameraClient;
    private readonly RobotServer _robotServer;
    private readonly BridgeStateMachine _stateMachine;

    public BridgeOrchestrator(BridgeOptions options)
    {
        _options = options;
        _cameraClient = new CameraClient(options);
        _robotServer = new RobotServer(options);
        _stateMachine = new BridgeStateMachine(options);
    }

    public async Task RunAsync(CancellationToken token)
    {
        _robotServer.Start();

        try
        {
            await _cameraClient.ConnectAsync(token);
            await _robotServer.ConnectAsync(token);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    await RunStateStepAsync(token);
                }
                catch (TimeoutException ex)
                {
                    BridgeLogger.Log("WARN", $"Timeout in state {_stateMachine.CurrentState}: {ex.Message}", _stateMachine.CurrentState);
                    await ReconnectAllAsync(token);
                    _stateMachine.ResetAfterReconnect();
                }
                catch (IOException ex)
                {
                    BridgeLogger.Log("ERROR", $"I/O error in state {_stateMachine.CurrentState}: {ex.Message}", _stateMachine.CurrentState);
                    await ReconnectAllAsync(token);
                    _stateMachine.ResetAfterReconnect();
                }
                catch (SocketException ex)
                {
                    BridgeLogger.Log("ERROR", $"Socket error in state {_stateMachine.CurrentState}: {ex.Message}", _stateMachine.CurrentState);
                    await ReconnectAllAsync(token);
                    _stateMachine.ResetAfterReconnect();
                }
            }
        }
        finally
        {
            _robotServer.Dispose();
            _cameraClient.Dispose();
        }
    }

    private async Task RunStateStepAsync(CancellationToken token)
    {
        switch (_stateMachine.CurrentState)
        {
            case BridgeState.Waiting_For_Robot_Message:
            {
                BridgeLogger.Log("INFO", "ROBOT: Waiting for message...", _stateMachine.CurrentState);
                var messageFromRobot = await _robotServer.ReadMessageAsync(token);
                messageFromRobot = messageFromRobot.Trim();
                BridgeLogger.Log("INFO", $"ROBOT RX: {messageFromRobot}", _stateMachine.CurrentState);
                _stateMachine.HandleRobotMessage(messageFromRobot);
                break;
            }
            case BridgeState.Changing_Camera_Program:
            {
                var dropped = await _cameraClient.DrainBufferedMessagesAsync(token);
                if (dropped > 0)
                {
                    BridgeLogger.Log("WARN", $"Dropped {dropped} stale camera frame(s) before program switch.", _stateMachine.CurrentState);
                }

                await _cameraClient.ChangeProgramAsync(_stateMachine.CurrentProgram, token);
                var cameraAck = await _cameraClient.ReadMessageAsync(token);
                _stateMachine.HandleCameraProgramAck(cameraAck.Trim());
                break;
            }
            case BridgeState.First_Offset:
            {
                BridgeLogger.Log("INFO", "CAMERA: Waiting for the 1st offset...", _stateMachine.CurrentState);
                var messageFromCamera = await _cameraClient.ReadNonPwMessageAsync(token);
                BridgeLogger.Log("INFO", $"CAMERA RX raw: {messageFromCamera}", _stateMachine.CurrentState);
                _stateMachine.HandleFirstOffset(messageFromCamera);
                break;
            }
            case BridgeState.Sending_Message_To_Robot:
            {
                await _robotServer.SendMessageAsync(_stateMachine.MessageToRobot, token);
                BridgeLogger.Log("INFO", $"ROBOT TX: {_stateMachine.MessageToRobot.Trim()}", _stateMachine.CurrentState);
                _stateMachine.MessageSent();
                break;
            }
            case BridgeState.Start_Measurement:
            {
                BridgeLogger.Log("INFO", "CAMERA: Waiting for gap width and 2nd offset...", _stateMachine.CurrentState);
                var messageFromCamera = await _cameraClient.ReadNonPwMessageAsync(token);
                BridgeLogger.Log("INFO", $"CAMERA RX raw: {messageFromCamera}", _stateMachine.CurrentState);
                _stateMachine.HandleStartMeasurement(messageFromCamera);
                break;
            }
            case BridgeState.Gap_Width:
            {
                _stateMachine.PrepareGapWidthMessage();
                break;
            }
            case BridgeState.Second_Offset:
            {
                _stateMachine.PrepareSecondOffsetMessage();
                break;
            }
            case BridgeState.Quality_Check:
            {
                BridgeLogger.Log("INFO", "CAMERA: Waiting for quality check result...", _stateMachine.CurrentState);
                var messageFromCamera = await _cameraClient.ReadNonPwMessageAsync(token);
                BridgeLogger.Log("INFO", $"CAMERA RX raw quality: {messageFromCamera}", _stateMachine.CurrentState);
                _stateMachine.HandleQualityMessage(messageFromCamera);
                break;
            }
        }
    }

    private async Task ReconnectAllAsync(CancellationToken token)
    {
        _robotServer.ResetConnection();
        _cameraClient.ResetConnection();
        await Task.Delay(_options.ReconnectDelay, token);
        await _cameraClient.ConnectAsync(token);
        await _robotServer.ConnectAsync(token);
    }
}
