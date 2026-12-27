using System.Collections.ObjectModel;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Network;
using AMNewPC.Core.Platform;
using AMNewPC.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMNewPC.ViewModels;

public enum SendScreen
{
    Finding,
    Choosing,
    Connecting,
    CheckCode,
    WaitingForOther,
    Sending,
    Finished,
    Failed,
}

/// <summary>
/// The old PC's "Send to my new PC" window: find the new PC, check both screens show the same code,
/// then send the ticked folders and show how it went. Nothing on this PC is changed.
/// </summary>
public sealed partial class SendViewModel : ObservableObject, IDisposable
{
    private readonly BackupRequest _request;
    private readonly IHomeNetworkLink _link;
    private readonly IShell _shell;
    private readonly IDialogService _dialogs;
    private readonly IAppLog _log;
    private SecureChannel? _channel;
    private CancellationTokenSource? _stop;
    private string _newPcName = "the new PC";

    public SendViewModel(BackupRequest request, IHomeNetworkLink link, IShell shell, IDialogService dialogs, IAppLog log)
    {
        _request = request;
        _link = link;
        _shell = shell;
        _dialogs = dialogs;
        _log = log;
        PlanText = $"{BackupText.Count(request.Folders.Sum(f => f.FileCount), "file")} ({BackupText.Size(request.Folders.Sum(f => f.TotalBytes))}) " +
                   $"from {string.Join(", ", request.Folders.Select(f => f.Folder.Name))}.";
    }

    public string Intro => NetworkText.SendIntro;

    public string NewPcSteps => NetworkText.NewPcSteps;

    public string KeepBothOn => NetworkText.KeepBothOn;

    public string PlanText { get; }

    public ObservableCollection<FoundPc> FoundPcs { get; } = [];

    public ObservableCollection<FileProblem> Problems { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFinding), nameof(IsChoosing), nameof(IsConnecting), nameof(IsCheckingCode), nameof(IsWaitingForOther),
        nameof(IsSending), nameof(IsFinished), nameof(IsFailed), nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(LookAgainCommand), nameof(StopCommand))]
    private SendScreen _screen = SendScreen.Finding;

    public bool IsFinding => Screen == SendScreen.Finding;

    public bool IsChoosing => Screen == SendScreen.Choosing;

    public bool IsConnecting => Screen == SendScreen.Connecting;

    public bool IsCheckingCode => Screen == SendScreen.CheckCode;

    public bool IsWaitingForOther => Screen == SendScreen.WaitingForOther;

    public bool IsSending => Screen == SendScreen.Sending;

    public bool IsFinished => Screen == SendScreen.Finished;

    public bool IsFailed => Screen == SendScreen.Failed;

    /// <summary>Closing now would stop a transfer.</summary>
    public bool IsBusy => Screen is SendScreen.Sending or SendScreen.WaitingForOther;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private FoundPc? _selectedPc;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private string _typedAddress = "";

    [ObservableProperty]
    private string _statusText = NetworkText.Finding;

    [ObservableProperty]
    private string _code = "";

    [ObservableProperty]
    private string _checkCodeText = "";

    [ObservableProperty]
    private string _progressText = "";

    [ObservableProperty]
    private double _progressPercent;

    [ObservableProperty]
    private string _resultHeading = "";

    [ObservableProperty]
    private string _resultBody = "";

    [ObservableProperty]
    private bool _resultIsGood;

    public bool HasProblems => Problems.Count > 0;

    public Task StartAsync() => LookAgainAsync();

    private bool CanLookAgain() => Screen is SendScreen.Choosing or SendScreen.Failed or SendScreen.Finding;

    [RelayCommand(CanExecute = nameof(CanLookAgain))]
    private async Task LookAgainAsync()
    {
        CloseChannel();
        Screen = SendScreen.Finding;
        StatusText = NetworkText.Finding;
        FoundPcs.Clear();
        IReadOnlyList<FoundPc> found = [];
        try
        {
            found = await _link.FindAsync();
        }
        catch (Exception ex)
        {
            _log.Error("Looking for the new PC went wrong.", ex);
        }

        foreach (var pc in found)
        {
            FoundPcs.Add(pc);
        }

        SelectedPc = FoundPcs.Count == 1 ? FoundPcs[0] : null;
        StatusText = NetworkText.Found(FoundPcs.Count);
        Screen = SendScreen.Choosing;
    }

    private bool CanConnect() => Screen == SendScreen.Choosing && (SelectedPc is not null || TypedAddress.Trim().Length > 0);

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        System.Net.IPEndPoint address;
        if (TypedAddress.Trim().Length > 0)
        {
            if (HomeNetwork.ParseAddress(TypedAddress) is not { } typed)
            {
                StatusText = NetworkText.AddressLooksWrong;
                return;
            }

            address = typed;
            _newPcName = "the new PC";
        }
        else
        {
            address = SelectedPc!.Address;
            _newPcName = SelectedPc.Name;
        }

        Screen = SendScreen.Connecting;
        StatusText = NetworkText.Connecting(_newPcName);
        try
        {
            _channel = await _link.ConnectAsync(address);
        }
        catch (ConnectionLostException)
        {
            Fail(NetworkText.CouldNotConnect);
            return;
        }

        Code = _channel.Code;
        CheckCodeText = NetworkText.CheckCode(_newPcName);
        _log.Info($"Connected to {_newPcName}. Waiting for the person to check the code.");
        Screen = SendScreen.CheckCode;
    }

    [RelayCommand]
    private async Task CodesMatchAsync()
    {
        var channel = _channel!;
        _log.Info("The person said the codes match on this PC.");
        Screen = SendScreen.WaitingForOther;
        string? refused;
        try
        {
            refused = await Task.Run(() => Confirmation.Exchange(channel));
        }
        catch (ConnectionLostException ex)
        {
            _log.Warning($"The new PC went away before both said yes: {ex.Message}");
            Fail(NetworkText.CouldNotConnect);
            return;
        }

        if (refused is not null)
        {
            Fail(NetworkText.OtherSaidNo(refused));
            return;
        }

        Screen = SendScreen.Sending;
        _stop = new CancellationTokenSource();
        StopCommand.NotifyCanExecuteChanged();
        var progress = new Progress<BackupProgress>(p =>
        {
            ProgressText = NetworkText.Sending(p);
            ProgressPercent = p.Stage switch
            {
                BackupStage.Copying => p.BytesTotal == 0 ? 0 : 80.0 * p.BytesDone / p.BytesTotal,
                BackupStage.Checking => p.FilesTotal == 0 ? 80 : 80 + (20.0 * p.FilesDone / p.FilesTotal),
                _ => 100,
            };
        });

        SendResult sent;
        using (_shell.StayAwake())
        {
            var stop = _stop.Token;
            sent = await Task.Run(() => new OldPcSender(channel, _log).Send(_request, progress, stop));
        }

        _stop.Dispose();
        _stop = null;
        CloseChannel();

        if (sent.Refused is not null)
        {
            Fail(NetworkText.OtherSaidNo(sent.Refused));
            return;
        }

        var result = sent.Result ?? new BackupResult(BackupOutcome.DriveProblem, "", 0, 0, 0, [], false);
        Problems.Clear();
        foreach (var problem in result.Problems)
        {
            Problems.Add(problem);
        }

        OnPropertyChanged(nameof(HasProblems));
        ProgressPercent = 100;
        ResultHeading = NetworkText.SendHeading(result);
        ResultBody = NetworkText.SendBody(result, _newPcName);
        ResultIsGood = result.Outcome == BackupOutcome.Done;
        Screen = SendScreen.Finished;
    }

    [RelayCommand]
    private void CodesDontMatch()
    {
        _log.Info("The person said the codes don't match. Nothing was sent.");
        try
        {
            _channel?.Send(MessageType.Refused, NetworkText.DeclinedHere);
        }
        catch (ConnectionLostException)
        {
        }

        Fail(NetworkText.CodesDidNotMatch, keepOpen: true);
    }

    private bool CanStop() => _stop is not null && Screen == SendScreen.Sending;

    /// <summary>Finishes the file being sent, then stops. Files already sent are kept on the new PC.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _log.Info("The person stopped sending.");
        _stop?.Cancel();
        ProgressText = "Stopping once this file has been sent...";
    }

    /// <summary>Asks before closing the window part way through.</summary>
    public bool CanClose() =>
        !IsBusy || _dialogs.Confirm(
            "Stop sending and close?",
            "Your files haven't all been sent yet. If you close this window now, the rest won't be sent. Nothing on this PC is changed, and files already sent are kept on the new PC.",
            "Stop and close",
            "Keep going");

    /// <param name="keepOpen">
    /// Leaves the connection open for now, so the other PC can read the last message before it closes.
    /// It's closed when the person tries again or closes the window.
    /// </param>
    private void Fail(string message, bool keepOpen = false)
    {
        if (!keepOpen)
        {
            CloseChannel();
        }

        StatusText = message;
        Screen = SendScreen.Failed;
    }

    private void CloseChannel()
    {
        _channel?.Dispose();
        _channel = null;
    }

    public void Dispose()
    {
        _stop?.Cancel();
        CloseChannel();
    }
}
