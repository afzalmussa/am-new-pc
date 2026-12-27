using System.Net;
using System.Net.Sockets;
using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Network;

/// <summary>Connecting the two PCs. Behind an interface so the screens can be tested on one PC.</summary>
public interface IHomeNetworkLink
{
    /// <summary>The old PC looks for new PCs that are waiting.</summary>
    Task<IReadOnlyList<FoundPc>> FindAsync(CancellationToken cancellationToken = default);

    /// <summary>The old PC connects to the new PC and sets up the encrypted link.</summary>
    Task<SecureChannel> ConnectAsync(IPEndPoint address, CancellationToken cancellationToken = default);

    /// <summary>The new PC starts waiting for the old PC, and answers when it asks who's there.</summary>
    IWaitingForOldPc StartWaiting(string thisPcName);
}

public interface IWaitingForOldPc : IDisposable
{
    /// <summary>Addresses the old PC can type if it can't find this PC.</summary>
    IReadOnlyList<string> Addresses { get; }

    /// <summary>Waits for the old PC to connect and sets up the encrypted link.</summary>
    Task<SecureChannel> NextAsync(CancellationToken cancellationToken);
}

/// <summary>The real home network.</summary>
/// <param name="listenOn">Where the new PC listens. Any address in the app, this PC only in tests.</param>
public sealed class HomeNetworkLink(IAppLog log, int discoveryPort = HomeNetwork.DiscoveryPort, IPAddress? listenOn = null) : IHomeNetworkLink
{
    public Task<IReadOnlyList<FoundPc>> FindAsync(CancellationToken cancellationToken = default) =>
        HomeNetwork.FindAsync(TimeSpan.FromSeconds(3), log, cancellationToken, discoveryPort);

    public async Task<SecureChannel> ConnectAsync(IPEndPoint address, CancellationToken cancellationToken = default)
    {
        log.Info($"Connecting to the new PC at {address}.");
        var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await client.ConnectAsync(address, timeout.Token);
            var stream = HomeNetwork.Prepare(client);
            return await Task.Run(() => SecureChannel.Connect(stream), CancellationToken.None);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException)
        {
            client.Dispose();
            log.Warning($"Couldn't connect to {address}: {ex.Message}");
            throw new ConnectionLostException("The new PC didn't answer.", ex);
        }
    }

    public IWaitingForOldPc StartWaiting(string thisPcName) => new Waiting(log, thisPcName, discoveryPort, listenOn);

    private sealed class Waiting : IWaitingForOldPc
    {
        private readonly IAppLog _log;
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _answering;

        public Waiting(IAppLog log, string thisPcName, int discoveryPort, IPAddress? listenOn)
        {
            _log = log;
            if (listenOn is null)
            {
                _listener = HomeNetwork.Listen();
            }
            else
            {
                _listener = new TcpListener(listenOn, 0);
                _listener.Start(1);
            }

            var port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Addresses = (listenOn is null ? HomeNetwork.LocalAddresses() : [listenOn])
                .Select(a => HomeNetwork.Describe(new IPEndPoint(a, port))).ToList();
            log.Info($"Waiting for the old PC on port {port}. Addresses: {string.Join(", ", Addresses)}.");
            _answering = discoveryPort <= 0 ? Task.CompletedTask : Task.Run(async () =>
            {
                try
                {
                    await HomeNetwork.AnswerAsync(thisPcName, port, log, _stop.Token, discoveryPort);
                }
                catch (SocketException ex)
                {
                    // Another program has the port. The old PC can still type this PC's address.
                    log.Warning($"Couldn't listen for the old PC's question: {ex.Message}");
                }
            });
        }

        public IReadOnlyList<string> Addresses { get; }

        public async Task<SecureChannel> NextAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(cancellationToken);
                _log.Info($"The old PC at {client.Client.RemoteEndPoint} connected.");
                try
                {
                    var stream = HomeNetwork.Prepare(client);
                    stream.ReadTimeout = 15_000;
                    var channel = await Task.Run(() => SecureChannel.Accept(stream), CancellationToken.None);
                    stream.ReadTimeout = (int)HomeNetwork.QuietLimit.TotalMilliseconds;
                    return channel;
                }
                catch (Exception ex) when (ex is ConnectionLostException or IOException)
                {
                    // Something that isn't AM New PC, or a connection that dropped. Keep waiting for the real one.
                    _log.Warning($"A connection from {client.Client.RemoteEndPoint} wasn't AM New PC: {ex.Message}");
                    client.Dispose();
                }
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            try
            {
                _answering.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
            }

            _stop.Dispose();
        }
    }
}

/// <summary>
/// The drives plugged in, plus the folder where files from the old PC arrive over the network, so the
/// screens that look for backups find a received one like any other. Not used for choosing where to back up.
/// </summary>
public sealed class WithReceivedBackups(Backup.IDriveList drives, string receivedRoot) : Backup.IDriveList
{
    public IReadOnlyList<Backup.BackupDrive> GetDrives()
    {
        var list = drives.GetDrives().ToList();
        if (Directory.Exists(receivedRoot))
        {
            list.Add(new Backup.BackupDrive(receivedRoot, "Received from old PC", 0, 0, "NTFS", false));
        }

        return list;
    }
}
