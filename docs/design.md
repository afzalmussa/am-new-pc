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

## Phase 2: Unpack

**Finding backups.** Every drive the backup screen offers is searched for `AM New PC backups\*\backup-details.json`. Backups that didn't finish (the "didn't finish" note is there, or the details file says so), that have no readable details file, or that were made by a newer version are left out, with a note saying how many and why. Newest first.

**Which tab it opens on.** If a backup from a PC with a different name is plugged in, the app opens on Unpack, because this is almost certainly the new PC. Otherwise it opens on Back up.

**Where files go.** Each backed-up folder goes into the same kind of folder on this PC (Desktop to Desktop and so on), wherever Windows keeps it, OneDrive included. A folder this PC hasn't got is shown greyed out.

**Never replacing anything.** Decided before copying, in `UnpackPlanner`: if the very same file (same size and fingerprint) is already there, it's left alone. If a different file has the name, the copy gets "(from old PC)" added, then "(from old PC 2)" and so on. Writing still uses `CreateNew`, so a file that appears between planning and copying is caught and the copy gets a free name instead. Unpacking twice copies nothing twice.

**Checking.** Each file is fingerprinted as it's read from the drive and compared with the fingerprint taken on the old PC, which catches a damaged drive. Then the copy on this PC is read back and compared. A copy that fails either check is removed (it's one the app just made, never one of the person's files) and listed with the reason.

**Paths in the details file.** A path that's rooted, contains `..` or a drive letter is never followed. The details file is only written by AM New PC, but a damaged or edited one mustn't be able to write outside the person's folders.

**Space.** Needs the files plus 100 MB free on the drive the first chosen folder is on.

**Stopping and closing.** Stopping finishes the current file and leaves everything copied so far. Starting again treats those as already there. Closing the window while copying asks first, with **Keep going** as the default.

**Not in phase 2.** Undoing an unpack. Every file it adds is named in the log, and nothing is replaced, so there's nothing that needs putting back, but an undo button could remove the added files later if customers want it.

## Phase 3: Email, wallpaper, game saves and bookmarks

**Listed like folders.** Each extra is a `FolderScan` with its own `FolderKind`, shown under the personal folders on the Back up screen with a line saying what it is. So the extras are copied, checked, listed in the details file and unpacked by the same code as the folders. Older backups simply don't have them.

**Email.** Outlook `.pst` files from `Documents\Outlook Files` and `%LocalAppData%\Microsoft\Outlook`. `.ost` files are left out: they're Outlook's copy of what's online and are made again when the account is added. Outlook holds its files open, so the note asks the person to close Outlook first, and an open file is listed as a problem in the usual way. On the new PC they go into `Documents\Outlook Files`, and the next steps say how to open them in Outlook.

**Wallpaper.** The file Windows is set to use (`HKCU\Control Panel\Desktop\Wallpaper`). A wallpaper from inside the Windows folder came with Windows, so it's left out, as are a plain colour and a slideshow. If the picture has since been moved or deleted, Windows' own copy (`Themes\TranscodedWallpaper`) is used, with its file type worked out from its first bytes. It unpacks into `Pictures\Wallpaper from old PC`. The app doesn't change the new PC's wallpaper itself; the next steps say how.

**Game saves.** `Saved Games` and `Documents\My Games`, kept as two folders inside Game saves and unpacked back to the same two places on the new PC. A part with nowhere to go is listed as a problem rather than put somewhere games won't look.

**Not copied twice.** Some extras live inside Documents or Pictures. If that folder is ticked too, those files are taken out of the extra (`ScanOverlap`), and they still come back to the same place through the folder.

**Bookmarks.** Read from Edge's and Chrome's `Bookmarks` files (every profile, named from `Local State`) and from Firefox's newest daily bookmark backup (`.jsonlz4`, unpacked by a small LZ4 reader in Core). Saved as bookmarks HTML files, the layout every browser can import, with a guide, in `%LocalAppData%\AMSoftware\NewPC\Bookmarks to copy`. That folder is the app's own and is cleared each time. Only web addresses are kept: browser settings pages and `javascript:` links are left out, and everything written to the file is HTML-encoded. The browsers' files are read while the browsers are open, with sharing allowed, and never changed. They unpack into `Documents\Bookmarks from old PC`. Signing in to the browser is still the first suggestion, because it brings passwords back too.

**Not in phase 3.** Setting the wallpaper or importing bookmarks automatically on the new PC. Both would change settings in another program, so for now the person does it with the steps shown.

## Phase 4: Pick your apps

**The list.** `data/apps.json`, built into the app. Each entry has its winget id, a name and one-line description for the screen, a category, and `matches`: patterns for its name in a Windows programs list. Popular free apps only. Remote control apps (TeamViewer, AnyDesk and the like) are left out on purpose, because scammers ask people to install them, and a test makes sure they stay out.

**Ticked for you.** The newest backup on a plugged-in drive from a PC with a different name gives the old PC's programs. Apps on the list that match one are ticked. Apps already on this PC (matched the same way against this PC's programs) are greyed out with "Already on this PC". The old PC's other apps, the ones not on the list, are listed underneath so the person knows to get them from the maker.

**Installing.** winget, Windows' own installer: `winget install --id <id> --exact --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity`, one app at a time, no window, everything it prints goes in the log. The source is pinned to `winget`, so nothing comes from the Microsoft Store source by accident. Agreements are accepted on the person's behalf, so the screen and the confirm box both say that installing means agreeing to each app's terms. The app still runs as the person, never as administrator: an installer that needs permission makes Windows ask, and the screen says to click Yes.

**Exit codes.** `Winget.Meaning` turns winget's published return codes into plain outcomes (installed, needs a restart, already there, cancelled, open, no internet, no space, not allowed, not available, failed). Anything unknown is "failed" with "the details are in the log".

**No winget.** If `winget --version` doesn't answer within 30 seconds, the screen explains App Installer and opens its Microsoft Store page.

**Stopping and closing.** Stop finishes the app being installed and skips the rest, because stopping an installer half way can leave an app broken. Closing the window asks first.

**Checking the ids.** CI runs `winget show --id <id> --exact` for every app on the Windows runner. It doesn't block a merge (it depends on winget's online catalogue), but a missing id shows as a warning on the run.

**Not in phase 4.** One-click reinstall of all the old PC's programs (the Pro feature). It needs winget to search for programs by name, which can pick the wrong thing, and it belongs with licensing in phase 6. Microsoft Store apps aren't on the list yet.

## Phase 5: Set up my PC

**Noted in the backup.** The backup's details file now has `printers` (name, driver name, shared or not) and `bluetoothDevices` (names). Older backups don't have them, and the screen says nothing rather than "none" for those. The Back up screen mentions that they're noted.

**Where they come from.** All read-only, from places a normal account can read. Printers: `HKLM\SYSTEM\CurrentControlSet\Control\Print\Printers` (Windows' own PDF, XPS, OneNote and fax printers left out) and `HKCU\Printers\Connections` for shared printers. Bluetooth: the `Name` value under `HKLM\SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices`. The PC's maker and model, or for a PC someone built, the motherboard's maker: `HKLM\HARDWARE\DESCRIPTION\System\BIOS`, ignoring placeholders such as "To Be Filled By O.E.M.". Pairing keys are never read.

**Drivers.** `Win32_PnPEntity` with a non-zero `ConfigManagerErrorCode` (through System.Management), the same list Device Manager marks. Code 22 (turned off on purpose) is left out. The advice is always the same order: Windows Update, then Optional updates, then the maker's own site or app. The screen warns against driver download sites and driver updater programs, and the app never links to one.

**Makers' sites.** `MakerHelp` has a short list of PC makers (Dell, HP, Lenovo, ASUS, Acer, MSI, Gigabyte, ASRock, Microsoft) and printer makers (HP, Canon, Epson, Brother), each with its own https site and support app. An unknown maker gets general advice and no link, rather than a guess. Acer, Gigabyte and ASRock link to the UK support pages AM Software gave. MSI links to its home page.

**Doesn't change settings.** The buttons open Windows Settings pages from a fixed list (`ms-settings:printers`, `bluetooth`, `windowsupdate`, `windowsupdate-optionalupdates`). The person adds printers and pairs devices themselves. Adding printers automatically would mean installing drivers, which needs administrator permission and can pick the wrong driver.

**Checklist.** A fixed list of things to do on a new PC. The ticks are only for the person and aren't saved.

## Phase 6: Pro licence

**Copied from AM Keep Safe and renamed**: `LicenceManager`, `PolarLicenceService`, `LicenceText` and `DeveloperMode` in Core, `DpapiLicenceStore` in the Windows project, the licence window and their tests. Same rules: a key is activated once per PC and then only validated, checked online when the app opens if 7 days have passed (in the background, so the window isn't held up), and Pro keeps working for 30 days from the last good check. No answer, a timeout or a wi-fi login page never counts against the customer. Only a clear answer from Polar ends Pro straight away. "Remove this PC" gives the activation back and won't forget the key while offline.

**No secret in the app.** Polar's customer portal licence endpoints need no access token. The app holds only AM Software's organisation id (`f3717538-b314-46fb-b7de-cd8c19369c00`, shared by every AM Software app), the AM New PC Pro benefit id and the checkout link, all in `src/AMNewPC.Core/Configuration/appsettings.json`. A test fails if that file ever holds a Polar access token, and another fails if it points at Polar's test site.

**Price.** Pro is a one-off payment of £39.99, no subscription. The licence window says so next to "Get AM New PC Pro". The price itself is set on the product in Polar; the text is in `LicenceText.Price`.

**The product.** AM New PC Pro is product `a2ae30e5-8722-4453-bf33-53fd4b4f83c6` in Polar, and only keys from its License Keys benefit (`1e3d2e47-fe29-4f43-991f-5823f7ba1f2d`) switch on Pro. The checkout link was left out of 0.6 on purpose, so nobody could buy Pro from a version with nothing Pro in it. It went in with the first Pro feature in 0.7. Tests pin the organisation and benefit ids, and pin that AM Keep Safe's and AM Speed Up's benefit ids and checkout links are never used, so a key for another AM Software app can't switch on AM New PC Pro (its activation is given straight back). In the Polar dashboard the benefit needs Limit Activations turned on (3 PCs, as for the other apps). When phase 7 makes a Pro feature work, move the link into `checkoutUrl` and update the shipped-settings test.

**Privacy.** Checking a licence sends only the key, the organisation id and a random label for this PC. Keys are never written to the log in full. The saved licence (`%LocalAppData%\AMSoftware\NewPC\licence.dat`) is encrypted with Windows' data protection for this account, with entropy different from Keep Safe's.

**Header.** Shows "Free version" or "Pro", a "Get Pro" button on the free version (only once there's a checkout link) and "Enter licence key". The Pro features themselves (one-click reinstall of the old PC's programs, network transfer) come in phase 7.

**Testing Pro before the product exists.** A Debug build with `AMNEWPC_DEV_PRO=1` shows "Pro (developer mode)". Release builds don't contain that switch.

## Phase 7, part 1: reinstall the old PC's programs (Pro)

**No guessing from names.** Matching a program's name to an installer by searching can pick the wrong program, so it's never done. On the old PC, Back up runs `winget export --source winget`, which lists the installed programs that winget itself recognises, by exact id. winget does that matching from what each installer registered, not from the name. The ids go in the backup's details file as `wingetPackages`. Older backups, and old PCs without App Installer, have none, and the screen says to back up again with this version. The file winget writes goes in the app's own folder for a moment and is deleted straight after. Nothing on the old PC is changed.

**Shown to check first.** On the new PC, Pick your apps gets a "More programs from your old PC" card (Pro) under the app list. Each line shows the program's name from the old PC's list and the exact id that will be installed, so the person can check them. The name is paired up only for showing: installing always uses the id winget reported. When a name can't be paired, the line shows a name made from the id and asks the person to check it's one they know. Programs on the Pick your apps list are left to that list. Programs already on the new PC (from `winget export` there) are shown greyed out. Nothing is installed until the person clicks Install and says yes to the list of names.

**Left off on purpose,** with a line saying so: parts other programs need (Visual C++, .NET and similar, which come back with the programs that need them), programs that come with Windows (Edge, OneDrive, App Installer, Terminal), drivers and tools from PC and parts makers (Intel, Realtek, AMD, Nvidia, Dell, HP, Lenovo and others, since the new PC needs its own), and remote control programs (TeamViewer, AnyDesk, RustDesk, VNC and others), named on screen with why. The last matches Pick your apps, which never offers them.

**Free and Pro.** The free version shows the card and its matches, with the price and a button to the licence window, but the ticks can't be changed and nothing on it is installed. With Pro they can be ticked and are installed after the ticked apps, one after the other, the same way. Pro is checked again when Install is clicked. The checkout link is now in the app, so Get Pro shows in the header.

## Phase 7, part 2: send over the home network (Pro)

**Shape.** The old PC's Back up tab has "Send to my new PC" under the drive choice; the new PC's Unpack tab has "Receive from my old PC". Each opens a window of its own. The new PC needs Pro; the old PC doesn't, so a customer only uses one of their licence's PCs. The new PC makes a normal backup in `%LocalAppData%\AMSoftware\NewPC\Received from old PC`, using the same `BackupWriter` as a backup to a drive (same copying, same read-back check, same details file and programs list), except each file is fetched from the old PC instead of opened locally. The Unpack, Pick your apps and Set up my PC tabs then find it like a backup on a drive. After unpacking it, the finished screen offers to remove the received copy, which needs a yes and only ever deletes that one folder inside the app's own folder.

**Finding the new PC.** The new PC answers a broadcast question on UDP port 50516 with its name and the TCP port it waits on (50517, or any free port if that's taken). The old PC asks on every network it's connected to and lists who answered. If nothing answers (some routers block it, or Windows hasn't been allowed to let the app use the network), the new PC shows its address and the old PC can type it. Windows asks once whether to let AM New PC use the network; the window tells the person to tick Private networks and click Allow.

**Security.** Both sides make a fresh P-256 key pair for every connection and agree a key with ECDH. Nothing is set up in advance, nothing is stored, and no password crosses the network. To stop anyone in the middle, both screens show a six-digit code derived from both keys, and each person has to click "Yes, they match" before anything is sent. The old PC sends a hash of its key before it sees the new PC's key, so someone in the middle can't keep trying keys until the codes match: they'd get one guess in a million per attempt, and a mismatch is shown. After that every message is encrypted and authenticated with AES-GCM, one key each way, from HKDF over the shared secret and the whole handshake. A message that doesn't check out ends the transfer.

**What the old PC will send.** Only the files in the folders that were ticked, which it lists first. The new PC asks for files by their number in that list, never by path, so it can't ask for anything else on the old PC. Files are opened read-only, the same way as for a backup.

**Room.** The new PC checks it has room for the files twice over (the received copy and the unpacked one) plus 2 GB to spare before accepting, and tells both screens if it hasn't.

**Losing the connection, stopping and sleep.** Either PC can stop: the file being sent finishes or is thrown away, and what arrived is kept as an unfinished backup that can still be unpacked. A connection that goes quiet for five minutes counts as lost, and both screens say so. While sending or receiving, both PCs are asked not to sleep (`SetThreadExecutionState`), since a laptop sleeping part way would cut it off.

**Tested** in Core over a real connection on one PC (codes match, a changed message is caught, a non-AM New PC connection is turned away, only offered files are sent, stop, refuse, connection lost, the received backup is found by the Unpack search), and in the UI tests with both windows talking to each other. The CI runner can't test two real PCs, so that's in TESTING.md.

## Phase 8: release

**Workflow.** Copied from AM Keep Safe: pushing a `v*` tag, or publishing a release with a new tag on the Releases page, runs every test, builds the single-file `AMNewPC.exe` with the version from the tag, writes its SHA-256 and attaches both to the release. It can be run by hand for an existing tag. Releases are created by AM Software on GitHub, not from here. The checklist is in `docs/releasing.md`, with the Pro key, the one-click reinstall and a two-PC transfer first, because those haven't been tried on real PCs yet. Notes for each version are in `docs/release-notes.md`.

## Open questions

- Store apps (from the Microsoft Store) aren't in the programs list yet, and aren't reinstalled. `winget export` could include the `msstore` source, which needs the person to agree to the Store's terms first.
- The app isn't code-signed, so SmartScreen warns on first open.
- An external hard drive and a second internal drive both show as "Hard drive". Telling them apart needs the drive's bus type, which could be added if customers pick the wrong one.
