<p align="center">
  <img src="assets/am-logo-wide.png" alt="AM Software: fixed, set up and kept safe" width="480">
</p>

# AM New PC

AM New PC helps you move to a new Windows PC. It copies your files onto a USB drive or external hard drive, checks every copy against the original, and saves a list of the programs you had installed so you know what to put on the new PC. Nothing on your old PC is ever changed or deleted.

It's made by [AM Software](https://www.amsoftware.uk), a small computer repair business.

> AM New PC is being built in stages. This version can back up an old PC. Unpacking onto the new PC, bookmarks, email, installing apps and help with printers come in later versions.

## What it does now

- **Backs up your folders.** Desktop, Documents, Pictures, Music, Videos and Downloads. The Desktop comes first, because that's where most people keep their photos and letters.
- **Checks every file.** Each copy is read back from the drive and compared with the original. Anything that couldn't be copied is listed with the reason.
- **Lists your programs.** Programs can't be copied like files, so a list of them is saved with the backup as a page you can open and print on any PC.
- **Works as a backup on its own.** You don't need a new PC to use it. The backup is a normal folder, so you can open your files from any PC.

## Is it safe to use?

- It only reads from your PC. Nothing on it is changed, moved or deleted.
- It never replaces anything on the drive. Each backup goes in a new folder of its own.
- It checks the drive has room before it starts, and tells you if a file is too big for how the drive is set up.
- It never asks for administrator permission, so it always backs up the files of the person using the PC.
- It never reads, copies or asks for passwords.
- Everything it does goes in a log you can open with **View log**. The logs are kept in `%LocalAppData%\AMSoftware\NewPC\logs`.

## Using it

1. Plug in a USB drive or external hard drive.
2. Open `AMNewPC.exe`. There's nothing to install.
3. Untick any folders you don't want, choose the drive, and click **Start backup**.
4. When it says it's finished, you can unplug the drive.

A copy of AM New PC is put on the drive next to your backups, ready for the new PC.

### The warning you'll see when you open it

**"Windows protected your PC".** Windows SmartScreen shows this for programs it hasn't seen many people use yet, especially ones without a code-signing certificate, which AM New PC doesn't have yet. Click **More info**, check the file is called `AMNewPC.exe`, then click **Run anyway**.

## System requirements

Windows 10 or Windows 11, 64-bit. The old PC must be on Windows 10 or later.

## For developers

- `src/AMNewPC.Core`: backup, checking, the programs list, wording rules and logging. Targets plain `net10.0`, so it builds and tests on Linux.
- `src/AMNewPC.Windows`: the Windows versions of the Core interfaces (folders, drives, registry, opening files).
- `src/AMNewPC`: the WPF app.
- `tests/AMNewPC.Tests`: Core and repository tests, any OS. `tests/AMNewPC.UI.Tests`: view models and window smoke tests, Windows only.

```
dotnet test AMNewPC.sln
dotnet publish src/AMNewPC -c Release -o publish
```

Start with `--dry-run` to see what a backup would do without writing anything to the drive.

Design decisions are in [docs/design.md](docs/design.md). How to try each version by hand is in [TESTING.md](TESTING.md).

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), plus permission for anyone, businesses included, to run unmodified official releases. Third-party parts are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
