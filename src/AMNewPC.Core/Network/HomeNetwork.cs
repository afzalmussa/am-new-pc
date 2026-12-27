using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using AMNewPC.Core.Logging;

namespace AMNewPC.Core.Network;

/// <summary>A new PC that answered on the home network, ready to receive.</summary>
public sealed record FoundPc(string Name, IPEndPoint Address)
{
    public string AddressText => HomeNetwork.Describe(Address);
}

/// <summary>
/// Finding the new PC and connecting to it. The new PC waits for a connection; the old PC asks the
/// network "who's ready to receive?" and the new PC answers with its name. Only computers on the same
/// home network can answer, because the question is never sent past the router.
/// </summary>
public static class HomeNetwork
{
    /// <summary>The new PC listens for the old PC's question here.</summary>
    public const int DiscoveryPort = 50516;

    /// <summary>The new PC waits for the old PC's connection here, if it's free.</summary>
    public const int TransferPort = 50517;

    private const string Question = "AMNEWPC-FIND 1";
    private const string AnswerStart = "AMNEWPC-HERE 1";

    /// <summary>How long a quiet connection is given before it counts as lost.</summary>
    public static readonly TimeSpan QuietLimit = TimeSpan.FromMinutes(5);

    /// <summary>"192.168.1.20", or with the port if it isn't the usual one.</summary>
    public static string Describe(IPEndPoint address) =>
        address.Port == TransferPort ? address.Address.ToString() : $"{address.Address}:{address.Port}";

    /// <summary>Reads an address the person typed, such as "192.168.1.20" or "192.168.1.20:50600".</summary>
    public static IPEndPoint? ParseAddress(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (IPEndPoint.TryParse(text, out var endPoint) && endPoint.AddressFamily == AddressFamily.InterNetwork)
        {
            if (endPoint.Port == 0)
            {
                endPoint.Port = TransferPort;
            }

            return endPoint;
        }

        return null;
    }

    /// <summary>This PC's addresses on its home network, to show on the new PC in case the old PC can't find it.</summary>
    public static IReadOnlyList<IPAddress> LocalAddresses() =>
        Interfaces().Select(a => a.Address).Distinct().ToList();

    /// <summary>The new PC answers the old PC's question until <paramref name="stop"/> is cancelled.</summary>
    public static async Task AnswerAsync(string pcName, int transferPort, IAppLog log, CancellationToken stop, int discoveryPort = DiscoveryPort)
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, discoveryPort));
        var answer = Encoding.UTF8.GetBytes($"{AnswerStart}\n{transferPort}\n{pcName}");
        while (!stop.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await udp.ReceiveAsync(stop);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException ex)
            {
                log.Warning($"Listening for the old PC stopped: {ex.Message}");
                return;
            }

            if (Encoding.UTF8.GetString(received.Buffer) == Question)
            {
                log.Info($"The old PC at {received.RemoteEndPoint} is looking for this PC.");
                await udp.SendAsync(answer, received.RemoteEndPoint, stop);
            }
        }
    }

    /// <summary>The old PC asks who's ready to receive, and waits a few seconds for answers.</summary>
    /// <param name="extraTargets">Extra places to ask, for tests.</param>
    public static async Task<IReadOnlyList<FoundPc>> FindAsync(TimeSpan wait, IAppLog log, CancellationToken cancellationToken = default,
        int discoveryPort = DiscoveryPort, IEnumerable<IPAddress>? extraTargets = null)
    {
        var found = new Dictionary<string, FoundPc>(StringComparer.Ordinal);
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        var question = Encoding.UTF8.GetBytes(Question);
        var targets = new List<IPAddress> { IPAddress.Broadcast };
        targets.AddRange(Interfaces().Select(a => Broadcast(a.Address, a.Mask)));
        targets.AddRange(extraTargets ?? []);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(wait);
        var asking = Task.Run(async () =>
        {
            // Ask a few times, in case the first question is lost on busy Wi-Fi.
            for (var round = 0; round < 3 && !timeout.IsCancellationRequested; round++)
            {
                foreach (var target in targets.Distinct())
                {
                    try
                    {
                        await udp.SendAsync(question, new IPEndPoint(target, discoveryPort), timeout.Token);
                    }
                    catch (SocketException ex)
                    {
                        log.Info($"Couldn't ask {target}: {ex.Message}");
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }

                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(700), timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }, CancellationToken.None);

        while (!timeout.IsCancellationRequested)
        {
            try
            {
                var received = await udp.ReceiveAsync(timeout.Token);
                var lines = Encoding.UTF8.GetString(received.Buffer).Split('\n');
                if (lines.Length == 3 && lines[0] == AnswerStart && int.TryParse(lines[1], out var port) && port is > 0 and < 65536)
                {
                    var name = lines[2].Trim();
                    if (name.Length is > 0 and <= 64)
                    {
                        var pc = new FoundPc(name, new IPEndPoint(received.RemoteEndPoint.Address, port));
                        found.TryAdd($"{pc.Address}", pc);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex)
            {
                log.Info($"An answer couldn't be read: {ex.Message}");
            }
        }

        await asking;
        log.Info($"Found {found.Count} PCs ready to receive: {string.Join(", ", found.Values.Select(p => $"{p.Name} at {p.Address}"))}.");
        return found.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Starts waiting for the old PC on the usual port, or any free one if that's taken.</summary>
    public static TcpListener Listen()
    {
        try
        {
            var listener = new TcpListener(IPAddress.Any, TransferPort);
            listener.Start(1);
            return listener;
        }
        catch (SocketException)
        {
            var listener = new TcpListener(IPAddress.Any, 0);
            listener.Start(1);
            return listener;
        }
    }

    /// <summary>Sets up a connection for a transfer: no waiting to bundle small messages, and a limit on silence.</summary>
    public static NetworkStream Prepare(TcpClient client)
    {
        client.NoDelay = true;
        client.ReceiveBufferSize = 1024 * 1024;
        client.SendBufferSize = 1024 * 1024;
        var stream = client.GetStream();
        stream.ReadTimeout = (int)QuietLimit.TotalMilliseconds;
        stream.WriteTimeout = (int)QuietLimit.TotalMilliseconds;
        return stream;
    }

    private static IEnumerable<(IPAddress Address, IPAddress Mask)> Interfaces()
    {
        NetworkInterface[] interfaces;
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            yield break;
        }

        foreach (var nic in interfaces)
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicast.Address)
                    && !unicast.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                {
                    yield return (unicast.Address, unicast.IPv4Mask);
                }
            }
        }
    }

    /// <summary>The address that reaches every PC on the same network, such as 192.168.1.255.</summary>
    public static IPAddress Broadcast(IPAddress address, IPAddress mask)
    {
        var a = address.GetAddressBytes();
        var m = mask.GetAddressBytes();
        var b = new byte[4];
        for (var i = 0; i < 4; i++)
        {
            b[i] = (byte)(a[i] | ~m[i]);
        }

        return new IPAddress(b);
    }
}
