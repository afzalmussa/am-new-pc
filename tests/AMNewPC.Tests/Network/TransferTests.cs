using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using AMNewPC.Core.Backup;
using AMNewPC.Core.Network;
using AMNewPC.Core.Programs;
using AMNewPC.Core.Unpack;
using AMNewPC.Tests.Support;

namespace AMNewPC.Tests.Network;

public class SecureChannelTests
{
    /// <summary>A real connection on this computer, the way two PCs connect on a home network.</summary>
    internal static async Task<(SecureChannel OldPc, SecureChannel NewPc)> ConnectAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accept = Task.Run(async () =>
        {
            var client = await listener.AcceptTcpClientAsync();
            listener.Stop();
            return SecureChannel.Accept(HomeNetwork.Prepare(client));
        });
        var oldClient = new TcpClient();
        await oldClient.ConnectAsync(IPAddress.Loopback, port);
        var oldPc = await Task.Run(() => SecureChannel.Connect(HomeNetwork.Prepare(oldClient)));
        return (oldPc, await accept);
    }

    [Fact]
    public async Task Both_PCs_show_the_same_six_digit_code_and_a_new_one_each_time()
    {
        var (oldPc, newPc) = await ConnectAsync();
        var (oldPc2, newPc2) = await ConnectAsync();
        using (oldPc)
        using (newPc)
        using (oldPc2)
        using (newPc2)
        {
            Assert.Matches(@"^\d{3} \d{3}$", oldPc.Code);
            Assert.Equal(oldPc.Code, newPc.Code);
            Assert.Equal(oldPc2.Code, newPc2.Code);

            // A one in a million chance of a clash, so this is fine to rely on.
            Assert.NotEqual(oldPc.Code, oldPc2.Code);
        }
    }

    [Fact]
    public async Task Messages_go_both_ways()
    {
        var (oldPc, newPc) = await ConnectAsync();
        using (oldPc)
        using (newPc)
        {
            oldPc.Send(MessageType.Offer, "hello");
            var (type, payload) = newPc.Receive();
            Assert.Equal(MessageType.Offer, type);
            Assert.Equal("hello"u8.ToArray(), payload);

            newPc.Send(MessageType.Refused, "no room");
            Assert.Equal(MessageType.Refused, oldPc.Receive().Type);
        }
    }

    [Fact]
    public void A_message_changed_on_the_way_is_noticed()
    {
        using var oldSide = new LoopPipe();
        using var newSide = new LoopPipe();
        var a = new CrossedStream(oldSide, newSide);
        var b = new CrossedStream(newSide, oldSide);
        var accept = Task.Run(() => SecureChannel.Accept(b));
        using var oldPc = SecureChannel.Connect(a);
        using var newPc = accept.Result;

        oldPc.Send(MessageType.Offer, "the real list");
        oldSide.FlipLastByte();

        Assert.Throws<ConnectionLostException>(() => newPc.Receive());
    }

    [Fact]
    public void Something_that_isnt_AM_New_PC_is_turned_away()
    {
        using var oldSide = new LoopPipe();
        using var newSide = new LoopPipe();
        var b = new CrossedStream(newSide, oldSide);
        var accept = Task.Run(() => SecureChannel.Accept(b));
        oldSide.Write([0, 5, (byte)'h', (byte)'e', (byte)'l', (byte)'l', (byte)'o']);
        oldSide.Close();

        var ex = Assert.Throws<AggregateException>(() => accept.Result);
        Assert.IsType<ConnectionLostException>(ex.InnerException);
    }

    [Fact]
    public void Reads_typed_addresses()
    {
        Assert.Equal(new IPEndPoint(IPAddress.Parse("192.168.1.20"), HomeNetwork.TransferPort), HomeNetwork.ParseAddress(" 192.168.1.20 "));
        Assert.Equal(new IPEndPoint(IPAddress.Parse("192.168.1.20"), 50600), HomeNetwork.ParseAddress("192.168.1.20:50600"));
        Assert.Null(HomeNetwork.ParseAddress("kitchen pc"));
        Assert.Null(HomeNetwork.ParseAddress(""));
        Assert.Equal("192.168.1.20", HomeNetwork.Describe(new IPEndPoint(IPAddress.Parse("192.168.1.20"), HomeNetwork.TransferPort)));
        Assert.Equal(IPAddress.Parse("192.168.1.255"), HomeNetwork.Broadcast(IPAddress.Parse("192.168.1.20"), IPAddress.Parse("255.255.255.0")));
    }

    [Fact]
    public async Task The_old_PC_finds_the_new_PC_by_asking_the_network()
    {
        int port;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
        {
            port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
        }

        using var stop = new CancellationTokenSource();
        var answering = HomeNetwork.AnswerAsync("NEW-PC", 50600, new MemoryLog(), stop.Token, port);
        var found = await HomeNetwork.FindAsync(TimeSpan.FromSeconds(2), new MemoryLog(), discoveryPort: port, extraTargets: [IPAddress.Loopback]);
        await stop.CancelAsync();
        await answering;

        var pc = Assert.Single(found, p => p.Address.Address.Equals(IPAddress.Loopback));
        Assert.Equal("NEW-PC", pc.Name);
        Assert.Equal(50600, pc.Address.Port);
    }

    /// <summary>One direction of an in-memory connection, so a test can tamper with what's sent.</summary>
    internal sealed class LoopPipe : IDisposable
    {
        private readonly List<byte> _bytes = [];
        private bool _closed;

        public void Write(ReadOnlySpan<byte> data)
        {
            lock (_bytes)
            {
                _bytes.AddRange(data.ToArray());
                Monitor.PulseAll(_bytes);
            }
        }

        public int Read(Span<byte> buffer)
        {
            lock (_bytes)
            {
                while (_bytes.Count == 0 && !_closed)
                {
                    Monitor.Wait(_bytes);
                }

                var n = Math.Min(buffer.Length, _bytes.Count);
                for (var i = 0; i < n; i++)
                {
                    buffer[i] = _bytes[i];
                }

                _bytes.RemoveRange(0, n);
                return n;
            }
        }

        public void FlipLastByte()
        {
            lock (_bytes)
            {
                _bytes[^1] ^= 0xFF;
            }
        }

        public void Close()
        {
            lock (_bytes)
            {
                _closed = true;
                Monitor.PulseAll(_bytes);
            }
        }

        public void Dispose() => Close();
    }

    internal sealed class CrossedStream(LoopPipe outgoing, LoopPipe incoming) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => incoming.Read(buffer.AsSpan(offset, count));

        public override void Write(byte[] buffer, int offset, int count) => outgoing.Write(buffer.AsSpan(offset, count));

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

public class TransferTests
{
    private static ScannedFile Write(TempDirectory dir, string relative, string text)
    {
        var path = dir.Combine("Old", "Desktop", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return new ScannedFile(path, relative, new FileInfo(path).Length, File.GetLastWriteTimeUtc(path));
    }

    private static BackupRequest Request(TempDirectory dir, params ScannedFile[] files) => new(
        new BackupDrive("", "Network", 0, 0, "", false),
        [new FolderScan(new SourceFolder(FolderKind.Desktop, "Desktop", dir.Combine("Old", "Desktop"), false), files, [])],
        [new InstalledProgram("Spotify", null, null, ProgramKind.App)],
        "OLD-PC",
        "jo",
        new DateTimeOffset(2026, 12, 27, 18, 30, 0, TimeSpan.Zero),
        WingetPackages: ["Spotify.Spotify"]);

    private static async Task<(SendResult Sent, BackupResult? Received)> RunAsync(TempDirectory dir, BackupRequest request, Action<NewPcReceiver, TransferOffer>? check = null,
        CancellationToken stopSending = default)
    {
        var (oldPc, newPc) = await SecureChannelTests.ConnectAsync();
        using (oldPc)
        using (newPc)
        {
            var receiving = Task.Run(async () =>
            {
                Assert.Null(Confirmation.Exchange(newPc));
                var receiver = new NewPcReceiver(newPc, new MemoryLog());
                var offer = receiver.ReceiveOffer();
                if (check is not null)
                {
                    check(receiver, offer);
                    return null;
                }

                var drive = new BackupDrive(dir.Combine("Received"), "This PC", long.MaxValue, long.MaxValue, "NTFS", false);
                return await receiver.ReceiveAsync(offer, drive, null, CancellationToken.None);
            });
            var sent = await Task.Run(() =>
            {
                Assert.Null(Confirmation.Exchange(oldPc));
                return new OldPcSender(oldPc, new MemoryLog()).Send(request, null, stopSending);
            });
            return (sent, await receiving);
        }
    }

    [Fact]
    public async Task The_new_PC_gets_a_checked_backup_the_Unpack_tab_can_find()
    {
        using var dir = new TempDirectory();
        var request = Request(dir, Write(dir, "letter.txt", "Dear Jo"), Write(dir, Path.Combine("Photos", "cat.jpg"), new string('x', 2_000_000)));

        var (sent, received) = await RunAsync(dir, request);

        Assert.Equal(BackupOutcome.Done, received!.Outcome);
        Assert.Equal(BackupOutcome.Done, sent.Result!.Outcome);
        Assert.Equal(2, sent.Result.FilesChecked);
        Assert.Equal("Dear Jo", File.ReadAllText(Path.Combine(received.BackupFolder, "Desktop", "letter.txt")));
        Assert.Equal(2_000_000, new FileInfo(Path.Combine(received.BackupFolder, "Desktop", "Photos", "cat.jpg")).Length);

        var found = Assert.Single(new BackupFinder(new MemoryLog()).Find([dir.Combine("Received")]).Backups);
        Assert.Equal("OLD-PC", found.Manifest.PcName);
        Assert.True(found.Manifest.Complete);
        Assert.Equal(["Spotify.Spotify"], found.Manifest.WingetPackages);
        Assert.Equal(2, found.Manifest.Files.Count);
    }

    [Fact]
    public async Task A_file_the_old_PC_cant_read_is_listed_and_the_rest_still_arrive()
    {
        using var dir = new TempDirectory();
        var gone = Write(dir, "gone.txt", "soon gone");
        var request = Request(dir, gone, Write(dir, "kept.txt", "still here"));
        File.Delete(gone.FullPath);

        var (sent, received) = await RunAsync(dir, request);

        Assert.Equal(BackupOutcome.DoneWithProblems, received!.Outcome);
        var problem = Assert.Single(sent.Result!.Problems);
        Assert.Equal("gone.txt", problem.Path);
        Assert.Equal(BackupText.ProblemGone, problem.Reason);
        Assert.True(File.Exists(Path.Combine(received.BackupFolder, "Desktop", "kept.txt")));
    }

    [Fact]
    public async Task Stopping_on_the_old_PC_stops_the_transfer()
    {
        using var dir = new TempDirectory();
        var request = Request(dir, Write(dir, "a.txt", "a"), Write(dir, "b.txt", "b"));
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();

        var (sent, received) = await RunAsync(dir, request, stopSending: stop.Token);

        Assert.Equal(BackupOutcome.Stopped, received!.Outcome);
        Assert.Equal(BackupOutcome.Stopped, sent.Result!.Outcome);
        var manifest = BackupManifest.FromJson(File.ReadAllText(Path.Combine(received.BackupFolder, BackupManifest.FileName)))!;
        Assert.False(manifest.Complete);
    }

    [Fact]
    public async Task The_new_PC_can_turn_it_down_with_a_reason()
    {
        using var dir = new TempDirectory();
        var request = Request(dir, Write(dir, "a.txt", "a"));

        var (sent, _) = await RunAsync(dir, request, (receiver, offer) =>
        {
            Assert.Equal(1, offer.FileCount);
            receiver.Refuse("This PC hasn't got enough room.");
        });

        Assert.Null(sent.Result);
        Assert.Equal("This PC hasn't got enough room.", sent.Refused);
    }

    [Fact]
    public async Task The_old_PC_only_sends_files_it_offered()
    {
        using var dir = new TempDirectory();
        var request = Request(dir, Write(dir, "a.txt", "a"));
        var (oldPc, newPc) = await SecureChannelTests.ConnectAsync();
        using (oldPc)
        using (newPc)
        {
            var sending = Task.Run(() => new OldPcSender(oldPc, new MemoryLog()).Send(request, null, CancellationToken.None));
            Assert.Equal(MessageType.Offer, newPc.Receive().Type);
            var ask = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(ask, 99);
            newPc.Send(MessageType.GetFile, ask);

            var sent = await sending;

            Assert.True(sent.ConnectionLost);
            Assert.Null(sent.Result);
        }
    }

    [Fact]
    public async Task Losing_the_connection_part_way_is_reported_on_the_old_PC()
    {
        using var dir = new TempDirectory();
        var request = Request(dir, Write(dir, "a.txt", "a"));
        var (oldPc, newPc) = await SecureChannelTests.ConnectAsync();
        using (oldPc)
        {
            var sending = Task.Run(() => new OldPcSender(oldPc, new MemoryLog()).Send(request, null, CancellationToken.None));
            Assert.Equal(MessageType.Offer, newPc.Receive().Type);
            newPc.Dispose();

            Assert.True((await sending).ConnectionLost);
        }
    }

    [Fact]
    public void The_offer_lists_each_file_once_by_number()
    {
        using var dir = new TempDirectory();
        var offer = TransferOffer.From(Request(dir, Write(dir, "a.txt", "aa"), Write(dir, "b.txt", "bbb")));
        var back = TransferOffer.FromJson(offer.ToJson())!;

        Assert.Equal([0, 1], back.Folders.Single().Files.Select(f => f.Index));
        Assert.Equal(5, back.TotalBytes);
        Assert.Equal("OLD-PC", back.PcName);
    }
}

public class ReceivedBackupsTests
{
    private sealed class NoDrives : IDriveList
    {
        public IReadOnlyList<BackupDrive> GetDrives() => [];
    }

    [Fact]
    public void The_received_folder_is_searched_once_something_has_arrived()
    {
        using var dir = new TempDirectory();
        var received = dir.Combine("Received from old PC");
        var drives = new WithReceivedBackups(new NoDrives(), received);

        Assert.Empty(drives.GetDrives());
        Directory.CreateDirectory(received);
        Assert.Equal(received, Assert.Single(drives.GetDrives()).Root);
    }
}
