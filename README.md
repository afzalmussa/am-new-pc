<p align="center">
  <img src="assets/am-logo-wide.png" alt="AM Software: fixed, set up and kept safe" width="480">
</p>

# AM New PC

AM New PC helps you move to a new Windows PC. It copies your files onto a USB drive or external hard drive, checks every copy against the original, and saves a list of the programs you had installed. On the new PC, it puts your files back into the same folders and checks them again. Nothing on your old PC is ever changed or deleted, and nothing on the new PC is ever replaced.

It's made by [AM Software](https://www.amsoftware.uk), a small computer repair business.

**[Download AMNewPC.exe](https://github.com/afzalmussa/am-new-pc/releases/latest/download/AMNewPC.exe)**, the latest version. There's nothing to install: open it on the old PC first.

## What it does

- **Backs up your folders.** Desktop, Documents, Pictures, Music, Videos and Downloads. The Desktop comes first, because that's where most people keep their photos and letters.
- **Brings the extras too.** Outlook email files, the picture on your desktop, game saves, and your bookmarks from Edge, Chrome and Firefox. Bookmarks are saved as files any web browser can bring in, with a short guide.
- **Checks every file.** Each copy is read back from the drive and compared with the original. Anything that couldn't be copied is listed with the reason.
- **Lists your programs.** Programs can't be copied like files, so a list of them is saved with the backup as a page you can open and print on any PC.
- **Unpacks onto the new PC.** Your Desktop goes back to the new PC's Desktop, Documents to Documents, and so on. Every file is checked against the fingerprint taken on the old PC. If a different file already has the same name, the copy gets "(from old PC)" added to its name instead of replacing it. Files that are already there are left alone, so unpacking twice is harmless.
- **Installs your apps.** Pick your apps lists over 40 popular free apps, such as browsers, VLC, Zoom, LibreOffice and Steam. The ones that were on your old PC are ticked for you. They're installed one after the other, straight from each maker, using winget, Windows' own installer.
- **Helps set up the rest.** Set up my PC lists the old PC's printers and Bluetooth devices with how to add each one, shows any part of the new PC that needs a driver, points you to Windows Update and the PC maker's own site, and ends with a checklist. It opens the right page of Windows Settings, and never changes settings itself.
- **Reinstalls your other programs too, with Pro.** Windows' own installer notes which of the old PC's programs it recognises exactly. On the new PC they're listed on Pick your apps for you to check, and AM New PC Pro installs the ones you leave ticked in one go. Pro is a one-off payment of £39.99, with no subscription. Everything else listed here is free.
- **No drive? Send over your home network, with Pro.** The old PC sends the folders you ticked straight to the new PC over your Wi-Fi or router. Both screens show the same six-digit code, and nothing is sent until you've said they match on both PCs. Everything sent is encrypted, every file is checked when it arrives, and it's unpacked the same way as from a drive.
- **Works as a backup on its own.** You don't need a new PC to use it. The backup is a normal folder, so you can open your files from any PC.

## Is it safe to use?

- It only reads from your PC. Nothing on it is changed, moved or deleted.
- It never replaces anything on the drive. Each backup goes in a new folder of its own.
- It never replaces anything on the new PC, and never changes the backup while unpacking.
- It checks the drive has room before it starts, and tells you if a file is too big for how the drive is set up.
- It never asks for administrator permission, so it always backs up the files of the person using the PC.
- It never reads, copies or asks for passwords.
- Over the home network it only ever connects to another PC running AM New PC, after you've checked both show the same code. It only sends the folders you ticked, and the new PC can't ask for anything else.
- Checking a Pro licence sends only the key and a random name for the PC to Polar, AM Software's payment provider. Nothing about your files.
- It only installs apps you've ticked, after you've seen the list and clicked Install. It never removes or changes apps already on the PC.
- It never reinstalls remote control programs such as TeamViewer or AnyDesk, which scammers often ask people to install, or drivers made for the old PC.
- Everything it does goes in a log you can open with **View log**. The logs are kept in `%LocalAppData%\AMSoftware\NewPC\logs`.

## Using it

1. Plug in a USB drive or external hard drive.
2. Open `AMNewPC.exe` on the old PC. There's nothing to install.
3. Untick any folders you don't want, choose the drive, and click **Start backup**.
4. When it says it's finished, you can unplug the drive.

A copy of AM New PC is put on the drive next to your backups, ready for the new PC. On the new PC:

1. Plug in the drive and open `AM New PC backups\AMNewPC.exe` from it.
2. It opens on **Unpack on this PC** and finds the backup. Untick any folders you don't want.
3. Click **Copy my files**.
4. Then go to **Pick your apps** to install your apps again, and **Set up my PC** for printers, Bluetooth devices and drivers.

With AM New PC Pro on the new PC, you can skip the drive: click **Receive from my old PC** on the new PC's Unpack tab, then **Send to my new PC** on the old PC's Back up tab, and check both show the same code.

### The warning you'll see when you open it

**"Windows protected your PC".** Windows SmartScreen shows this for programs it hasn't seen many people use yet, especially ones without a code-signing certificate, which AM New PC doesn't have yet. Click **More info**, check the file is called `AMNewPC.exe`, then click **Run anyway**.

## System requirements

Windows 10 or Windows 11, 64-bit. The old PC must be on Windows 10 or later.

## For developers

- `src/AMNewPC.Core`: backup, checking, the programs list, wording rules and logging. Targets plain `net10.0`, so it builds and tests on Linux.
- `src/AMNewPC.Core/Licensing`: the Pro licence, checked with Polar. Settings are in `src/AMNewPC.Core/Configuration/appsettings.json`, which holds no secret. A Debug build run with `AMNEWPC_DEV_PRO=1` shows Pro without a key.
- `src/AMNewPC.Windows`: the Windows versions of the Core interfaces (folders, drives, registry, opening files).
- `src/AMNewPC`: the WPF app.
- `tests/AMNewPC.Tests`: Core and repository tests, any OS. `tests/AMNewPC.UI.Tests`: view models and window smoke tests, Windows only.

```
dotnet test AMNewPC.sln
dotnet publish src/AMNewPC -c Release -o publish
```

Start with `--dry-run` to see what a backup would do without writing anything to the drive.

Design decisions are in [docs/design.md](docs/design.md). How to try each version by hand is in [TESTING.md](TESTING.md). How to publish a release is in [docs/releasing.md](docs/releasing.md), with the notes for each version in [docs/release-notes.md](docs/release-notes.md).

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), plus permission for anyone, businesses included, to run unmodified official releases. Third-party parts are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
