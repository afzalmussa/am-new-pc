using AMNewPC.Core.Backup;
using AMNewPC.Core.Licensing;

namespace AMNewPC.Core.Network;

/// <summary>
/// The wording for sending and receiving over the home network that the app builds in code. Fixed text is in
/// the XAML. The wording tests check both. Written for the person moving to a new PC on their own.
/// </summary>
public static class NetworkText
{
    public const string SendIntro =
        "Your files go straight to the new PC over your home network, with no drive needed. Both PCs need to be on the same Wi-Fi " +
        "or plugged into the same router, and AM New PC Pro on the new PC.";

    public const string NewPcSteps =
        "On the new PC, open AM New PC, go to Unpack on this PC and click Receive from my old PC. Then click Look again here.";

    public const string Finding = "Looking for your new PC on the home network...";

    public static string Found(int count) => count switch
    {
        0 => "Your new PC wasn't found. Check it's showing \"Waiting for your old PC\" and both PCs are on the same network, then click Look again. " +
             "Or type the address the new PC shows.",
        1 => "Found your new PC. Click Connect.",
        _ => "Choose your new PC, then click Connect.",
    };

    public const string AddressLooksWrong = "That doesn't look like the address the new PC shows. It's four numbers with dots, such as 192.168.1.20.";

    public static string Connecting(string name) => $"Connecting to {name}...";

    public const string CouldNotConnect =
        "The new PC didn't answer. Check it's showing \"Waiting for your old PC\", and that Windows was allowed to let AM New PC use the network on it. " +
        "Then try again.";

    public static string CheckCode(string otherPc) =>
        $"Check the code below is the same as the one on {otherPc}. If it is, click Yes on both PCs. If it isn't, click No: something else on the network answered instead.";

    public const string WaitingForOther = "Waiting for you to click Yes on the other PC...";

    public static string OtherSaidNo(string reason) => $"The other PC didn't go ahead. {reason}";

    public const string CodesDidNotMatch = "The codes didn't match, so nothing was sent.";

    public static string Sending(BackupProgress p) => p.Stage switch
    {
        BackupStage.Copying => $"Sending file {p.FilesDone + 1:N0} of {p.FilesTotal:N0} ({BackupText.Size(p.BytesDone)} of {BackupText.Size(p.BytesTotal)})...",
        BackupStage.Checking => $"The new PC is checking each file ({p.FilesDone + 1:N0} of {p.FilesTotal:N0})...",
        _ => "Finishing off...",
    };

    public static string Receiving(BackupProgress p) => p.Stage switch
    {
        BackupStage.Copying => $"Receiving file {p.FilesDone + 1:N0} of {p.FilesTotal:N0} ({BackupText.Size(p.BytesDone)} of {BackupText.Size(p.BytesTotal)})...",
        BackupStage.Checking => $"Checking each file arrived safely ({p.FilesDone + 1:N0} of {p.FilesTotal:N0})...",
        _ => "Finishing off...",
    };

    public const string KeepBothOn = "Keep both PCs switched on and on the same network until it's finished. They won't go to sleep while this window is open.";

    public const string ConnectionLost =
        "The connection between the PCs was lost, so not everything arrived. Check both PCs are on and on the same network, then send again. " +
        "Files that arrived are kept, and nothing on the old PC was changed.";

    public static string SendHeading(BackupResult result) => result.Outcome switch
    {
        BackupOutcome.Done => "Everything arrived on your new PC",
        BackupOutcome.DoneWithProblems => "Most of your files arrived",
        BackupOutcome.Stopped => "Sending was stopped",
        _ => "Not everything arrived",
    };

    public static string SendBody(BackupResult result, string newPc) => result.Outcome switch
    {
        BackupOutcome.Done => $"{BackupText.Count(result.FilesChecked, "file")} sent and checked on {newPc}. Go to {newPc} to unpack them. Nothing on this PC was changed.",
        BackupOutcome.DoneWithProblems => $"{BackupText.Count(result.FilesChecked, "file")} sent and checked. The ones below didn't arrive. Go to {newPc} to unpack the rest.",
        BackupOutcome.Stopped => "Files that arrived before you stopped are kept on the new PC. You can send again at any time.",
        _ => ConnectionLost,
    };

    public static string ReceiveHeading(BackupResult result) => result.Outcome switch
    {
        BackupOutcome.Done => "Everything arrived from your old PC",
        BackupOutcome.DoneWithProblems => "Most of your files arrived",
        BackupOutcome.Stopped => "Sending was stopped",
        _ => "Not everything arrived",
    };

    public static string ReceiveBody(BackupResult result, string oldPc) => result.Outcome switch
    {
        BackupOutcome.Done => $"{BackupText.Count(result.FilesChecked, "file")} arrived from {oldPc} and each one was checked. Click Unpack now to put them in the right folders.",
        BackupOutcome.DoneWithProblems => $"{BackupText.Count(result.FilesChecked, "file")} arrived and were checked. The ones below didn't. Click Unpack now to put the rest in the right folders.",
        BackupOutcome.Stopped => "The files that arrived are kept. Click Unpack now to put them in place, or send again from the old PC.",
        _ => ConnectionLost,
    };

    public const string NeedsPro =
        "Receiving over the home network is part of AM New PC Pro. Without it, use a USB drive or external hard drive: back up on the old PC, then unpack here.";

    public static string ProPrice => $"Pro is a one-off payment of {LicenceText.Price}, with no subscription.";

    public static string Waiting(string thisPc) =>
        $"This PC is waiting for your old PC as \"{thisPc}\". On the old PC, open AM New PC, go to Back up this PC, tick what you want and click Send to my new PC.";

    public static string Addresses(IReadOnlyList<string> addresses) => addresses.Count switch
    {
        0 => "This PC doesn't seem to be on a network. Connect it to your Wi-Fi or router first.",
        1 => $"If the old PC can't find this PC, type this address on it: {addresses[0]}",
        _ => $"If the old PC can't find this PC, type one of these addresses on it: {string.Join(", ", addresses)}",
    };

    public const string Firewall =
        "If Windows asks whether to let AM New PC use the network, tick Private networks and click Allow. Without that, the old PC can't reach this PC.";

    public const string RoomFirst = "Checking there's room for the files...";

    public static string NotEnoughRoom(long needed, long free) =>
        $"This PC hasn't got enough free space. The files need {BackupText.Size(needed)}, counting a copy while they're unpacked, and this PC has {BackupText.Size(free)} free. " +
        "Free up some space, send fewer folders, or use a USB drive instead.";

    public const string NotEnoughRoomForOldPc =
        "The new PC hasn't got enough free space for these files. Untick some folders and send again, or use a USB drive instead.";

    public const string DeclinedHere = "The codes didn't match on the other PC.";

    public static string ReceivedCopy(long bytes) =>
        $"The copy received over the network is still on this PC, taking {BackupText.Size(bytes)}. Once you've checked your files are in place, you can remove it.";

    public const string RemoveCopyHeading = "Remove the received copy?";

    public const string RemoveCopyBody =
        "This removes only the copy that came over the network, kept by AM New PC. Your unpacked files stay where they are, and the old PC still has its own.";

    public const string RemovedCopy = "The received copy was removed.";
}
