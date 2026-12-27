using System.Net;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Licensing;
using AMNewPC.Core.Network;
using AMNewPC.Core.Programs;
using AMNewPC.ViewModels;
using AMNewPC.Views;

namespace AMNewPC.UI.Tests;

/// <summary>The real network code on this PC only, with the old PC's list of found PCs filled in by the test.</summary>
internal sealed class LoopbackLink : IHomeNetworkLink
{
    private readonly HomeNetworkLink _real = new(new MemoryLog(), discoveryPort: 0, listenOn: IPAddress.Loopback);

    public List<FoundPc> Found { get; } = [];

    public IWaitingForOldPc? Waiting { get; private set; }

    public Task<IReadOnlyList<FoundPc>> FindAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<FoundPc>>(Found.ToList());

    public Task<SecureChannel> ConnectAsync(IPEndPoint address, CancellationToken cancellationToken = default) => _real.ConnectAsync(address, cancellationToken);

    public IWaitingForOldPc StartWaiting(string thisPcName) => Waiting = _real.StartWaiting(thisPcName);
}

public sealed class NetworkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "amnewpc-ui-tests", Guid.NewGuid().ToString("N"));
    private readonly LoopbackLink _link = new();
    private readonly FakeShell _oldShell = new();
    private readonly FakeShell _newShell = new();
    private readonly FakeDialogs _oldDialogs = new();
    private readonly FakeDialogs _newDialogs = new();

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private BackupRequest Request()
    {
        var desktop = Path.Combine(_root, "Old", "Desktop");
        Directory.CreateDirectory(desktop);
        File.WriteAllText(Path.Combine(desktop, "letter.txt"), "Dear Jo");
        var file = new FileInfo(Path.Combine(desktop, "letter.txt"));
        return new BackupRequest(new BackupDrive("", "Your new PC", 0, 0, "", false),
            [new FolderScan(new SourceFolder(FolderKind.Desktop, "Desktop", desktop, false), [new ScannedFile(file.FullName, "letter.txt", file.Length, file.LastWriteTimeUtc)], [])],
            [new InstalledProgram("Spotify", null, null, ProgramKind.App)], "OLD-PC", "jo", DateTimeOffset.Now);
    }

    private static LicenceManager Licence(bool pro) => new(new ScriptedLicenceService(), new MemoryStore(), new MemoryLog(), developerMode: pro);

    private ReceiveViewModel Receiver(bool pro = true, long? free = long.MaxValue) =>
        new(_link, _newShell, _newDialogs, new MemoryLog(), "NEW-PC", Path.Combine(_root, "Received"), new FixedFreeSpace(free), Licence(pro));

    /// <summary>Starts the new PC waiting and the old PC connecting, up to both showing the code.</summary>
    private async Task<(SendViewModel Send, ReceiveViewModel Receive)> ConnectAsync(ReceiveViewModel receive)
    {
        var waiting = receive.StartAsync();
        Assert.True(receive.IsWaiting);
        Assert.Contains("NEW-PC", receive.WaitingText, StringComparison.Ordinal);
        var address = HomeNetwork.ParseAddress(_link.Waiting!.Addresses[0])!;
        _link.Found.Add(new FoundPc("NEW-PC", address));

        var send = new SendViewModel(Request(), _link, _oldShell, _oldDialogs, new MemoryLog());
        await send.StartAsync();
        Assert.True(send.IsChoosing);
        Assert.Equal("NEW-PC", send.SelectedPc?.Name);
        await send.ConnectCommand.ExecuteAsync(null);
        await waiting;

        Assert.True(send.IsCheckingCode);
        Assert.True(receive.IsCheckingCode);
        Assert.Equal(send.Code, receive.Code);
        return (send, receive);
    }

    [Fact(Timeout = 60_000)]
    public async Task Files_go_from_the_old_PC_to_the_new_PC_once_both_say_the_codes_match()
    {
        using var receive = Receiver();
        var (send, _) = await ConnectAsync(receive);
        using (send)
        {
            await Task.WhenAll(receive.CodesMatchCommand.ExecuteAsync(null), send.CodesMatchCommand.ExecuteAsync(null));

            Assert.True(send.IsFinished, send.StatusText);
            Assert.True(send.ResultIsGood);
            Assert.Equal("Everything arrived on your new PC", send.ResultHeading);
            Assert.True(receive.IsFinished, receive.StatusText);
            Assert.True(receive.CanUnpack);
            Assert.Equal("Dear Jo", File.ReadAllText(Path.Combine(receive.ReceivedFolder!, "Desktop", "letter.txt")));
            Assert.Equal(0, _oldShell.Awake);
            Assert.Equal(0, _newShell.Awake);
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task Nothing_is_sent_if_the_codes_dont_match_on_the_new_PC()
    {
        using var receive = Receiver();
        var (send, _) = await ConnectAsync(receive);
        using (send)
        {
            var sending = send.CodesMatchCommand.ExecuteAsync(null);
            receive.CodesDontMatchCommand.Execute(null);
            await sending;

            Assert.True(send.IsFailed);
            Assert.Contains(NetworkText.DeclinedHere, send.StatusText, StringComparison.Ordinal);
            Assert.True(receive.IsFailed);
            Assert.False(Directory.Exists(Path.Combine(_root, "Received", BackupWriter.BackupsFolderName)));
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task The_new_PC_turns_it_down_when_there_isnt_room()
    {
        using var receive = Receiver(free: 1024);
        var (send, _) = await ConnectAsync(receive);
        using (send)
        {
            await Task.WhenAll(receive.CodesMatchCommand.ExecuteAsync(null), send.CodesMatchCommand.ExecuteAsync(null));

            Assert.True(send.IsFailed);
            Assert.Contains(NetworkText.NotEnoughRoomForOldPc, send.StatusText, StringComparison.Ordinal);
            Assert.True(receive.IsFailed);
            Assert.StartsWith("This PC hasn't got enough free space.", receive.StatusText, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task The_free_version_explains_Pro_and_starts_waiting_once_Pro_is_on()
    {
        var licence = new LicenceManager(new ScriptedLicenceService(), new MemoryStore(), new MemoryLog(), developerMode: false);
        using var receive = new ReceiveViewModel(_link, _newShell, _newDialogs, new MemoryLog(), "NEW-PC", Path.Combine(_root, "Received"), new FixedFreeSpace(null), licence);

        await receive.StartAsync();
        Assert.True(receive.IsNeedingPro);
        Assert.Null(_link.Waiting);
        receive.GetProCommand.Execute(null);
        Assert.Equal(1, _newDialogs.LicenceShown);

        await licence.ActivateAsync("38B1460A-5104-4067-A91D-77B872934D51");

        Assert.True(receive.IsWaiting);
        Assert.NotNull(_link.Waiting);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_typed_address_that_isnt_one_is_explained()
    {
        using var send = new SendViewModel(Request(), _link, _oldShell, _oldDialogs, new MemoryLog());
        await send.StartAsync();
        Assert.StartsWith("Your new PC wasn't found", send.StatusText, StringComparison.Ordinal);

        send.TypedAddress = "kitchen";
        await send.ConnectCommand.ExecuteAsync(null);

        Assert.True(send.IsChoosing);
        Assert.Equal(NetworkText.AddressLooksWrong, send.StatusText);
    }

    [Fact(Timeout = 60_000)]
    public async Task No_answer_at_a_typed_address_says_what_to_check()
    {
        using var send = new SendViewModel(Request(), _link, _oldShell, _oldDialogs, new MemoryLog());
        await send.StartAsync();
        send.TypedAddress = "127.0.0.1:9";

        await send.ConnectCommand.ExecuteAsync(null);

        Assert.True(send.IsFailed);
        Assert.Equal(NetworkText.CouldNotConnect, send.StatusText);
    }

    [Fact(Timeout = 60_000)]
    public async Task The_send_and_receive_windows_lay_out() => await WpfHost.RunAsync(async () =>
    {
        using var send = new SendViewModel(Request(), _link, _oldShell, _oldDialogs, new MemoryLog());
        await send.StartAsync();
        using var receive = Receiver(pro: false);
        await receive.StartAsync();
        foreach (var window in new System.Windows.Window[] { new SendWindow { DataContext = send }, new ReceiveWindow { DataContext = receive } })
        {
            var content = (System.Windows.FrameworkElement)window.Content;
            content.Measure(new System.Windows.Size(640, 760));
            content.Arrange(new System.Windows.Rect(0, 0, 640, 760));
            content.UpdateLayout();
            Assert.True(content.ActualHeight > 0);
        }
    });
}
