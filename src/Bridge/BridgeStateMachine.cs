internal sealed class BridgeStateMachine
{
    private readonly BridgeOptions _options;

    public BridgeStateMachine(BridgeOptions options)
    {
        _options = options;
    }

    public BridgeState CurrentState { get; private set; } = BridgeState.Waiting_For_Robot_Message;
    public string CurrentProgram { get; private set; } = string.Empty;
    public string MessageToRobot { get; private set; } = string.Empty;
    public string Offset { get; private set; } = "0";
    public string GapWidth { get; private set; } = "0";
    public bool MeasurementReady { get; private set; }

    public void HandleRobotMessage(string message)
    {
        if (message.Contains("Offset1_Request", StringComparison.Ordinal))
        {
            CurrentProgram = _options.ProgramSingleMeasurement;
            CurrentState = BridgeState.Changing_Camera_Program;
        }
        else if (message.Contains("Start_Measurement", StringComparison.Ordinal))
        {
            CurrentProgram = _options.ProgramContinuousMeasurement;
            CurrentState = BridgeState.Changing_Camera_Program;
        }
        else if (message.Contains("Gap_Width", StringComparison.Ordinal))
        {
            CurrentState = BridgeState.Gap_Width;
        }
        else if (message.Contains("Offset2_Request", StringComparison.Ordinal))
        {
            CurrentState = BridgeState.Second_Offset;
        }
        else if (message.Contains("Quality_Check", StringComparison.Ordinal))
        {
            CurrentProgram = _options.ProgramQuality;
            CurrentState = BridgeState.Changing_Camera_Program;
        }
        else
        {
            BridgeLogger.Log("WARN", $"Unknown robot message ignored: '{message}'", CurrentState);
        }
    }

    public void HandleCameraProgramAck(string cameraAck)
    {
        if (cameraAck == "PW")
        {
            BridgeLogger.Log("INFO", $"CAMERA program changed to {CurrentProgram}.", CurrentState);
            if (CurrentProgram == _options.ProgramSingleMeasurement)
            {
                CurrentState = BridgeState.First_Offset;
            }
            else if (CurrentProgram == _options.ProgramContinuousMeasurement)
            {
                CurrentState = BridgeState.Start_Measurement;
            }
            else if (CurrentProgram == _options.ProgramQuality)
            {
                CurrentState = BridgeState.Quality_Check;
            }
        }
        else
        {
            BridgeLogger.Log("WARN", $"Unexpected camera ACK after program change: '{cameraAck}'", CurrentState);
            CurrentState = BridgeState.Waiting_For_Robot_Message;
        }
    }

    public void HandleFirstOffset(string cameraData)
    {
        Offset = ProtocolParser.ConvertSingleCameraData(cameraData);
        MessageToRobot = $"({Offset})\n";
        BridgeLogger.Log("INFO", $"Converted 1st offset (m): {Offset}", CurrentState);
        CurrentState = BridgeState.Sending_Message_To_Robot;
    }

    public void HandleStartMeasurement(string cameraData)
    {
        var result = ProtocolParser.ConvertDoubleCameraData(cameraData);
        GapWidth = result.Item1;
        Offset = result.Item2;
        MeasurementReady = true;
        BridgeLogger.Log("INFO", $"Converted gap width (m): {GapWidth}, 2nd offset (m): {Offset}", CurrentState);
        CurrentState = BridgeState.Waiting_For_Robot_Message;
    }

    public void PrepareGapWidthMessage()
    {
        if (!MeasurementReady)
        {
            MessageToRobot = "(ERR_NO_DATA)\n";
            BridgeLogger.Log("WARN", "Gap_Width requested before Start_Measurement data.", CurrentState);
        }
        else
        {
            MessageToRobot = $"({GapWidth})\n";
        }

        CurrentState = BridgeState.Sending_Message_To_Robot;
    }

    public void PrepareSecondOffsetMessage()
    {
        if (!MeasurementReady)
        {
            MessageToRobot = "(ERR_NO_DATA)\n";
            BridgeLogger.Log("WARN", "Offset2_Request requested before Start_Measurement data.", CurrentState);
        }
        else
        {
            MessageToRobot = $"({Offset})\n";
        }

        CurrentState = BridgeState.Sending_Message_To_Robot;
    }

    public void HandleQualityMessage(string cameraData)
    {
        if (ProtocolParser.TryParseQualityResult(cameraData, out var isQualityOk))
        {
            MessageToRobot = isQualityOk ? "(1)\n" : "(0)\n";
            BridgeLogger.Log("INFO", $"Quality result parsed: {(isQualityOk ? "OK" : "NOT OK")}", CurrentState);
        }
        else
        {
            MessageToRobot = "(ERR_BAD_QUALITY)\n";
            BridgeLogger.Log("WARN", $"Unable to parse quality message: '{cameraData}'", CurrentState);
        }

        CurrentState = BridgeState.Sending_Message_To_Robot;
    }

    public void MessageSent()
    {
        CurrentState = BridgeState.Waiting_For_Robot_Message;
    }

    public void ResetAfterReconnect()
    {
        CurrentState = BridgeState.Waiting_For_Robot_Message;
    }
}
