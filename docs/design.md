# AM New PC: design decisions

The agreed brief and phased plan is kept outside the repository. This file records the decisions made while building it, so they're not lost in chat history. Update it whenever a decision changes.

## Agreed before phase 1 (27 December 2026)

**Name and repository.** AM New PC, in `afzalmussa/am-new-pc`.

**How the PCs connect.** A USB drive or external hard drive first. The app runs from the drive: Back up on the old PC, Unpack on the new one. Home network transfer comes later, as a Pro feature.

**Who it's for.** Screens are written for the customer using it on their own, not for a technician.

**Free and Pro.** Free: Back up, Unpack, the checking, bookmarks, email, wallpaper, game saves, Pick your apps and Set up my PC. Pro: reinstalling the old PC's programs in one go, and network transfer.

**Phases.** 1 Back up. 2 Unpack. 3 Email, wallpaper, game saves and bookmarks. 4 Programs and Pick your apps. 5 Set up my PC (printers, Bluetooth, drivers). 6 Licensing. 7 Network transfer. 8 Release.

**Shape of the solution.** Follows AM Keep Safe and AM Speed Up: a Core project with no Windows APIs, tested on Linux in CI, a Windows project for the real services, and the WPF app. Logging, wording rules, theme and the message and question windows are copied from AM Keep Safe rather than shared.

## The rules

These are built into the code, not just the screens.

| Rule | Where |
| --- | --- |
| Never change or delete anything on the old PC | `FolderScanner` and `InstalledProgramReader` only read. `BackupWriterTests.Never_changes_anything_on_the_PC`. |
| Never replace anything on the drive | Each backup gets a new folder (`BackupWriter.NewBackupFolder`). Files are written with `FileMode.CreateNew` and moved into place without overwriting. |
| Check every copy | Each original is fingerprinted (SHA-256) as it's read, then every copy is read back from the drive and compared. Only matching files go in `backup-details.json`. |
| Ask before starting | The question box's default button is **Not now**. |
| Never handle passwords | Nothing reads browser passwords, Wi-Fi keys or saved sign-ins. |
| Calm, plain wording | `WordingRules`, copied from AM Keep Safe. `RepositoryWordingTests` checks every screen and string. |
| Log everything | `%LocalAppData%\AMSoftware\NewPC\logs`, one file a day. |
| Test mode | `--dry-run` writes nothing to the drive. |

## Phase 1: Back up

**Never runs as administrator.** The manifest asks for `asInvoker`. Keep Safe found that elevation can run the app as a different account, which here would back up the wrong person's files. Nothing in a backup needs administrator rights. The log and the single-instance lock are per account for the same reason.

**What's left out.** Program shortcuts (`.lnk`) don't work on another PC, so they're left out and the note says the programs are on the programs list. Web shortcuts (`.url`) are kept. `desktop.ini`, `Thumbs.db` and Office's `~$` lock files are left out without mention. Files only stored online (OneDrive placeholders) are left out, because reading them would download them. Linked folders aren't followed, so nothing is copied twice and a link can't loop.

**OneDrive folders.** Folders Windows keeps inside OneDrive start unticked, because signing in to OneDrive on the new PC brings them back. They can still be ticked.

**Space.** Needed space is the files plus 300 MB and 32 KB a file spare, for the details file, the programs list, the copy of the app and wasted space at the end of each file. FAT32 drives can't hold a file of 4 GB or more: those files are named before the backup starts and left out, and the rest goes ahead.

**Backup layout.** `<drive>\AM New PC backups\<PC name> <yyyy-MM-dd HHmm>\` holds one folder per source folder, `Programs on the old PC.html`, `About this backup.txt` and `backup-details.json`. A plain folder, not an archive, so the files open on any PC without the app. While it runs, `This backup didn't finish.txt` sits in the folder. It's removed only when every step has finished.

**Copy of the app.** `AMNewPC.exe` is copied to `AM New PC backups\` once, if it isn't already running from that drive, so it's there to open on the new PC. Never replaced if one is already there.

**Programs list.** Read from the same registry keys Settings uses (64-bit, 32-bit and this account), leaving out hidden parts, updates and hotfixes, like Settings does. Each program is sorted into an app, a driver or a behind-the-scenes part (Visual C++, .NET, WebView2 and the like). The page shows apps first, with a box to tick off, then drivers with a note not to install them on the new PC. Store apps aren't listed yet. Matching programs to winget is phase 4.

**Problems during a backup.** A file that can't be read (open in another program, not allowed, gone) is listed with the reason and the rest carries on. A full or unplugged drive stops the backup and says so.

## Open questions

- Store apps (from the Microsoft Store) aren't in the programs list yet. Phase 4 can read them through winget.
- An external hard drive and a second internal drive both show as "Hard drive". Telling them apart needs the drive's bus type, which could be added if customers pick the wrong one.
