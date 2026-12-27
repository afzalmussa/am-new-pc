using System.Collections.ObjectModel;
using System.IO;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Licensing;
using AMNewPC.Core.Logging;
using AMNewPC.Core.Network;
using AMNewPC.Core.Platform;
using AMNewPC.Core.Unpack;
using AMNewPC.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMNewPC.ViewModels;

public enum ReceiveScreen
{
    NeedsPro,
    Waiting,
    CheckCode,
    WaitingForOther,
    Receiving,
    Finished,
    Failed,
}

/// <summary>
/// The new PC's "Receive from my old PC" window: wait for the old PC, check both screens show the same code,
/// then receive the files into a backup of their own, ready for the Unpack tab. Part of Pro.
/// </summary>
public sealed partial class ReceiveViewModel : ObservableObject, IDisposable
{
    /// <summary>Room kept free on top of the files and the unpacked copy, so the PC doesn't fill right up.</summary>
    public const long SpareRoom = 2L * 1024 * 1024 * 1024;

    private readonly IHomeNetworkLink _link;
    private readonly IShell _shell;
    private readonly IDialogService _dialogs;
    private readonly IAppLog _log;
    private readonly string _thisPcName;
    private readonly string _receiveRoot;
    private readonly IFreeSpace _freeSpace;
    private readonly LicenceManager? _licence;
    private readonly CancellationTokenSource _closing = new();
    private IWaitingForOldPc? _waiting;
    private SecureChannel? _channel;
    private CancellationTokenSource? _stop;

    public ReceiveViewModel(IHomeNetworkLink link, IShell shell, IDialogService dialogs, IAppLog log, string thisPcName, string receiveRoot,
        IFreeSpace freeSpace, LicenceManager? licence)
    {
        _link = link;
        _shell = shell;
        _dialogs = dialogs;
        _log = log;
        _thisPcName = thisPcName;
        _receiveRoot = receiveRoot;
        _freeSpace = freeSpace;
        _licence = licence;
        if (licence is not null)
        {
            licence.Changed += OnLicenceChanged;
        }
    }

    public string NeedsProText => NetworkText.NeedsPro;

    public string ProPrice => NetworkText.ProPrice;

    public string Firewall => NetworkText.Firewall;

    public string KeepBothOn => NetworkText.KeepBothOn;

    public bool IsPro => _licence?.Current.IsPro ?? false;

    public ObservableCollection<FileProblem> Problems { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNeedingPro), nameof(IsWaiting), nameof(IsCheckingCode), nameof(IsWaitingForOther), nameof(IsReceiving),
        nameof(IsFinished), nameof(IsFailed), nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(StopCommand), nameof(WaitAgainCommand))]
    private ReceiveScreen _screen = ReceiveScreen.Waiting;

    public bool IsNeedingPro => Screen == ReceiveScreen.NeedsPro;

    public bool IsWaiting => Screen == ReceiveScreen.Waiting;

    public bool IsCheckingCode => Screen == ReceiveScreen.CheckCode;

    public bool IsWaitingForOther => Screen == ReceiveScreen.WaitingForOther;

    public bool IsReceiving => Screen == ReceiveScreen.Receiving;

    public bool IsFinished => Screen == ReceiveScreen.Finished;

    public bool IsFailed => Screen == ReceiveScreen.Failed;

    public bool IsBusy => Screen is ReceiveScreen.Receiving or ReceiveScreen.WaitingForOther;

    [ObservableProperty]
    private string _waitingText = "";

    [ObservableProperty]
    private string _addressesText = "";

    [ObservableProperty]
    private string _statusText = "";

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUnpack))]
    private string? _receivedFolder;

    public bool CanUnpack => ReceivedFolder is not null;

    /// <summary>Set when the person clicks Unpack now, so the Unpack tab can choose the received backup.</summary>
    public bool UnpackNow { get; private set; }

    /// <summary>Asks the window to close.</summary>
    public event Action? CloseRequested;

    public bool HasProblems => Problems.Count > 0;

    public async Task StartAsync()
    {
        if (!IsPro)
        {
            _log.Info("Receiving over the network needs Pro. Showing how to get it.");
            Screen = ReceiveScreen.NeedsPro;
            return;
        }

        await WaitForOldPcAsync();
    }

    private void OnLicenceChanged()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(OnLicenceChanged);
            return;
        }

        OnPropertyChanged(nameof(IsPro));
        if (IsPro && Screen == ReceiveScreen.NeedsPro)
        {
            _ = WaitForOldPcAsync();
        }
    }

    [RelayCommand]
    private void GetPro()
    {
        _log.Info("The person opened the licence window from Receive from my old PC.");
        _dialogs.ShowLicence();
    }

    private bool CanWaitAgain() => Screen == ReceiveScreen.Failed && IsPro;

    [RelayCommand(CanExecute = nameof(CanWaitAgain))]
    private Task WaitAgainAsync() => WaitForOldPcAsync();

    private async Task WaitForOldPcAsync()
    {
        CloseChannel();
        if (_waiting is null)
        {
            try
            {
                _waiting = _link.StartWaiting(_thisPcName);
            }
            catch (System.Net.Sockets.SocketException ex)
            {
                _log.Error("Couldn't start waiting for the old PC.", ex);
                Fail("This PC couldn't start waiting for the old PC. Close any other program that moves files between PCs, then try again.");
                return;
            }
        }

        WaitingText = NetworkText.Waiting(_thisPcName);
        AddressesText = NetworkText.Addresses(_waiting.Addresses);
        Screen = ReceiveScreen.Waiting;
        try
        {
            _channel = await _waiting.NextAsync(_closing.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or System.Net.Sockets.SocketException)
        {
            return;
        }

        Code = _channel.Code;
        CheckCodeText = NetworkText.CheckCode("the old PC");
        Screen = ReceiveScreen.CheckCode;
    }

    [RelayCommand]
    private void CodesDontMatch()
    {
        _log.Info("The person said the codes don't match. Nothing was received.");
        try
        {
            _channel?.Send(MessageType.Refused, NetworkText.DeclinedHere);
        }
        catch (ConnectionLostException)
        {
        }

        Fail(NetworkText.CodesDidNotMatch, keepOpen: true);
    }

    [RelayCommand]
    private async Task CodesMatchAsync()
    {
        var channel = _channel!;
        _log.Info("The person said the codes match on this PC.");
        Screen = ReceiveScreen.WaitingForOther;
        var receiver = new NewPcReceiver(channel, _log);
        TransferOffer offer;
        try
        {
            if (await Task.Run(() => Confirmation.Exchange(channel)) is { } refused)
            {
                Fail(NetworkText.OtherSaidNo(refused));
                return;
            }

            StatusText = NetworkText.RoomFirst;
            offer = await Task.Run(receiver.ReceiveOffer);
        }
        catch (ConnectionLostException ex)
        {
            _log.Warning($"The old PC went away before sending: {ex.Message}");
            Fail(NetworkText.ConnectionLost);
            return;
        }

        var needed = (2 * offer.TotalBytes) + SpareRoom;
        Directory.CreateDirectory(_receiveRoot);
        var free = _freeSpace.FreeBytes(_receiveRoot);
        _log.Info($"{offer.PcName} offered {offer.FileCount} files ({offer.TotalBytes} bytes). Free here: {free?.ToString() ?? "unknown"}.");
        if (free is { } f && f < needed)
        {
            try
            {
                receiver.Refuse(NetworkText.NotEnoughRoomForOldPc);
            }
            catch (ConnectionLostException)
            {
            }

            Fail(NetworkText.NotEnoughRoom(needed, f));
            return;
        }

        Screen = ReceiveScreen.Receiving;
        _stop = new CancellationTokenSource();
        StopCommand.NotifyCanExecuteChanged();
        var progress = new Progress<BackupProgress>(p =>
        {
            ProgressText = NetworkText.Receiving(p);
            ProgressPercent = p.Stage switch
            {
                BackupStage.Copying => p.BytesTotal == 0 ? 0 : 80.0 * p.BytesDone / p.BytesTotal,
                BackupStage.Checking => p.FilesTotal == 0 ? 80 : 80 + (20.0 * p.FilesDone / p.FilesTotal),
                _ => 100,
            };
        });

        BackupResult result;
        using (_shell.StayAwake())
        {
            var drive = new BackupDrive(_receiveRoot, "This PC", free ?? long.MaxValue, free ?? long.MaxValue, "NTFS", false);
            try
            {
                result = await receiver.ReceiveAsync(offer, drive, progress, _stop.Token);
            }
            catch (Exception ex)
            {
                _log.Error("Receiving went wrong.", ex);
                result = new BackupResult(BackupOutcome.DriveProblem, "", 0, 0, 0, [], false);
            }
        }

        _stop.Dispose();
        _stop = null;
        CloseChannel();

        Problems.Clear();
        foreach (var problem in result.Problems)
        {
            Problems.Add(problem);
        }

        OnPropertyChanged(nameof(HasProblems));
        ProgressPercent = 100;
        ResultHeading = NetworkText.ReceiveHeading(result);
        ResultBody = NetworkText.ReceiveBody(result, offer.PcName);
        ResultIsGood = result.Outcome == BackupOutcome.Done;
        ReceivedFolder = result.FilesChecked > 0 && result.BackupFolder.Length > 0 ? result.BackupFolder : null;
        Screen = ReceiveScreen.Finished;
    }

    private bool CanStop() => _stop is not null && Screen == ReceiveScreen.Receiving;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _log.Info("The person stopped receiving.");
        _stop?.Cancel();
        ProgressText = "Stopping once this file has arrived...";
    }

    [RelayCommand]
    private void Unpack()
    {
        UnpackNow = true;
        CloseRequested?.Invoke();
    }

    public bool CanClose() =>
        !IsBusy || _dialogs.Confirm(
            "Stop receiving and close?",
            "Your files haven't all arrived yet. If you close this window now, the rest won't arrive. Files that already arrived are kept, and nothing on the old PC is changed.",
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
        Screen = ReceiveScreen.Failed;
    }

    private void CloseChannel()
    {
        _channel?.Dispose();
        _channel = null;
    }

    public void Dispose()
    {
        if (_licence is not null)
        {
            _licence.Changed -= OnLicenceChanged;
        }

        _closing.Cancel();
        _stop?.Cancel();
        CloseChannel();
        _waiting?.Dispose();
        _waiting = null;
    }
}
