# Trying AM New PC by hand

The automated tests run on every push. These are the checks worth doing yourself on a real PC.

Get the latest build from the **Actions** tab: open the newest "Build and test" run and download **AMNewPC-exe** from the bottom of its Summary page.

## Version 0.1 (phase 1): Back up

You need a USB drive with some free space. A small one is fine if you untick the bigger folders.

1. **Opens without asking for administrator permission.** Double-click `AMNewPC.exe`. You may see the blue SmartScreen box (More info, Run anyway). You shouldn't see the "allow this app to make changes" box.
2. **Folders.** Desktop, Documents, Pictures, Music, Videos and Downloads are listed with a file count and size each. If any are in OneDrive they're unticked, with a note saying why. If your Desktop has program shortcuts, the note says they're left out.
3. **Programs.** The grey box says how many programs were found.
4. **Drives.** Your USB drive is listed with its free space. Unplug it and click **Look again**: it disappears and a yellow note appears. Plug it back in and click **Look again**.
5. **Space.** Tick folders until the total is bigger than the drive's free space. The text under step 3 turns amber and **Start backup** greys out.
6. **Start.** With something that fits, click **Start backup**. The question box's highlighted button is **Not now**. Click **Start backup** in the box.
7. **While it runs.** The bar fills, and it says which file it's on. Try closing the window: it asks first, with **Keep going** highlighted.
8. **Finished.** It says every file was copied and checked. Click **Open the backup**: there's a folder named after your PC and the time, with your folders inside it, `Programs on the old PC.html`, `About this backup.txt` and `backup-details.json`. Open the programs list in a browser and try printing it.
9. **Nothing on the PC changed.** Check a few files on your Desktop still have their old dates.
10. **Back up again.** Click **Back up again** and run another. A second folder appears next to the first, ending in "(2)" if it's the same minute. The first is untouched.
11. **A file in use.** Open a document in Word and back up Documents. If Word has the file locked it's listed under "Not in the backup" with the reason. Everything else is copied.
12. **Stop.** Start a big backup and click **Stop**. It says it was stopped, and the backup folder has a note saying it didn't finish.
13. **Copy of the app.** The drive has `AM New PC backups\AMNewPC.exe`, ready for the new PC.
14. **Log.** Click **View log**. Every step above is there.

A FAT32 drive (many older or smaller USB sticks) can't hold files of 4 GB or more. If you have a big video, AM New PC says before starting that it'll be left out.

## Version 0.2 (phase 2): Unpack

Use the drive from the phase 1 checks. A second PC is best. A second Windows account on the same PC works too: sign in as the other account and run the app from the drive.

1. **Opens on Unpack.** Open `AM New PC backups\AMNewPC.exe` from the drive on the other PC or account. It opens on **Unpack on this PC** with the backup chosen. On the PC that made the backup it opens on **Back up this PC** instead.
2. **Backup details.** The backup shows the old PC's name, the date and time, the number of files and the drive letter.
3. **Folders.** Each folder in the backup shows where it'll go, such as `C:\Users\Sam\Desktop`. If this PC's Desktop or Documents is in OneDrive, it says so.
4. **Programs list.** **Open the old PC's programs list** opens it in the browser.
5. **A name clash.** Before unpacking, put a text file on this PC's Desktop with the same name as one in the backup, but different words inside. Step 3 of the screen says one file will get "(from old PC)" added.
6. **Copy.** Click **Copy my files**. The highlighted button in the question box is **Not now**. Click **Copy my files** in the box.
7. **Finished.** It says every copy matches the backup. Your files are in the right folders with their old dates. The clashing file is still there with your words in it, next to `name (from old PC).txt` with the old PC's words.
8. **Unpack again.** Click **Back to the start**. Step 3 now says the files are already on this PC, and **Copy my files** is greyed out.
9. **No drive.** Unplug the drive and click **Look again**. A yellow note says no backups were found.
10. **A backup that didn't finish.** On the old PC, start a backup and click **Stop**. On the new PC, click **Look again**. That backup isn't listed, and a note underneath says one didn't finish.
11. **Stop.** Unpack a big backup and click **Stop** part way. Then start again: files already copied are counted as already here, and nothing is doubled up.
12. **The backup is untouched.** After unpacking, the files on the drive still have their old dates and nothing has been added or removed.
13. **Log.** **View log** shows every file copied and every one renamed.

## Version 0.3 (phase 3): Email, wallpaper, game saves and bookmarks

On the old PC, before backing up: set a picture of your own as the wallpaper, add a few bookmarks in Edge and Chrome (and Firefox if it's installed), and if Outlook is set up with an archive or POP account, leave it closed. A game that saves into `Saved Games` or `Documents\My Games` helps; otherwise make a small text file in each of those folders.

1. **Listed.** After **Looking...** finishes, **Outlook email**, **Wallpaper**, **Game saves** and **Bookmarks** appear under the folders, each ticked, each with a line saying what it is. Ones the PC hasn't got aren't listed.
2. **Outlook open.** Open Outlook and back up. The email file is listed as open in another program. Close Outlook and back up again: it's copied.
3. **Wallpaper that came with Windows.** Switch to one of Windows' own wallpapers and click **Look again** (or reopen the app). Wallpaper isn't listed.
4. **Not copied twice.** Tick **Documents** as well. The number of files to copy doesn't count `My Games` or `Outlook Files` twice. In the backup, `Game saves\My Games` is missing and `Documents\My Games` is there.
5. **Bookmarks files.** On the drive, `Bookmarks` holds a file for each browser (and each profile, named after it) plus `How to bring in your bookmarks.txt`. Double-click one: it opens as a page of links.
6. **Unpack.** On the new PC, unpack everything. Game saves shows it goes into `Saved Games` and `Documents\My Games`.
7. **Where they land.** Email in `Documents\Outlook Files`, the wallpaper in `Pictures\Wallpaper from old PC`, bookmarks in `Documents\Bookmarks from old PC`, and game saves back where they were.
8. **What to do next.** The finished screen has a line for each extra unpacked, saying how to open the email file, set the wallpaper and bring in the bookmarks.
9. **Import works.** Follow the guide to bring the Chrome file into Edge (or the other way round). The bookmarks bar folder lands in the bar.
10. **Older backups.** A backup made with version 0.2 still unpacks, with no extras and no extra next steps.

## Version 0.4 (phase 4): Pick your apps

Use the new PC (or second account) from the 0.2 checks, connected to the internet, with the backup drive plugged in.

1. **Ticked for you.** Open **Pick your apps**. It says the apps from the old PC are ticked, and those apps are ticked.
2. **Already here.** An app this PC already has (Edge isn't on the list, so try Chrome or Firefox if installed) is greyed out and says "Already on this PC".
3. **Other programs.** "Other programs from your old PC" lists apps from the old PC that aren't on the list, such as printer software or paid programs.
4. **Count.** Ticking and unticking changes "N apps will be installed".
5. **Confirm.** Click **Install my apps**. The box lists the apps and says installing means agreeing to each app's terms. Click **Not now**: nothing happens.
6. **Install.** Tick two small apps (7-Zip and VLC), install. Each shows "Installing ... (1 of 2)". If Windows asks for permission, click Yes. Both end as "Installed." and appear in the Start menu.
7. **Already installed.** Click **Back to the list**. 7-Zip and VLC are now greyed out as already on this PC.
8. **Say no.** Untick everything but one new app, install, and click No when Windows asks for permission. The result says it wasn't installed because Windows was told not to allow it.
9. **Stop.** Tick three apps, install, and click **Stop** during the first. The first finishes, the others say installing was stopped.
10. **No internet.** Turn off Wi-Fi and install one app. It says the PC couldn't reach the internet (or "Not installed" with the log having the details).
11. **No backup.** Unplug the drive and click **Look again**. Nothing is ticked and the text says how to get the old PC's apps ticked.
12. **Log.** **View log** shows each winget command's output and exit code.

## Version 0.5 (phase 5): Set up my PC

On the old PC, have at least one printer added and one Bluetooth device paired. Make a new backup with this version.

1. **Noted.** On the Back up screen, the programs line says how many printers and Bluetooth devices are noted.
2. **Printers listed.** On the new PC, open **Set up my PC**. It names the old PC, and lists its printers. Microsoft Print to PDF, XPS and OneNote aren't listed.
3. **Printer help.** A Canon, Epson, HP or Brother printer's line names the maker's app. A shared printer (`\\PC\Printer`) says to switch that computer on.
4. **Already here.** Add one of the printers on the new PC and click **Look again**. It now says "Already set up on this PC" in green.
5. **Bluetooth listed.** The old PC's Bluetooth devices are listed by name.
6. **Buttons.** **Add printers**, **Add Bluetooth device**, **Windows Update** and **Optional updates** each open the right page of Settings.
7. **Drivers.** If Device Manager shows a yellow mark on anything, that part is listed with what it needs. Otherwise the screen says every part has what it needs.
8. **Maker.** The Drivers box names the PC's maker and model (or the motherboard on a PC someone built). **Maker's support website** opens the maker's site in the browser. Check it opens a real page for Dell, HP, Lenovo, ASUS, Acer, MSI, Gigabyte or ASRock if you have one to hand. Acer, Gigabyte and ASRock open their UK support pages.
9. **Older backup.** With a 0.4 backup plugged in, printers and Bluetooth show nothing, rather than "none".
10. **No backup.** Unplug the drive and click **Look again**. The text says to plug in the drive, and the Drivers box and checklist still show.
11. **Checklist.** Each line can be ticked and unticked.

## Version 0.6 (phase 6): Pro licence

Get Pro stays hidden until a Pro feature works, so to test a real key make one in Polar with a 100% discount code on the AM New PC Pro product (never a real card), and disable the code afterwards.

1. **Header.** The top right says "Free version" and has **Enter licence key**. There's no **Get Pro** button yet, on purpose.
2. **Licence window.** **Enter licence key** opens it. It says the free version includes Back up, Unpack, Pick your apps and Set up my PC. The key box has the cursor in it.
3. **A wrong-looking key.** Type `hello` and click the button. It says the key doesn't look right, and nothing is sent.
4. **Another app's key.** Paste an AM Keep Safe or AM Speed Up key. It's turned down, the header still says "Free version", and that key's PC count in Polar doesn't go up.
5. **The real key.** Paste the AM New PC Pro key. The header changes to "Pro" and the window shows how many PCs it's on. `licence.dat` appears in `%LocalAppData%\AMSoftware\NewPC`.
6. **Remove this PC.** Click it and say yes. The header goes back to "Free version", and the activation is gone in Polar.
7. **Offline.** Switch off the internet, enter the key again and check it turns down calmly without saying the key is wrong.
8. **Log.** **View log** shows "Licence: Free." near the top, and the key is never written out in full.
9. **Everything still free.** Back up, Unpack, Pick your apps and Set up my PC all work as in 0.5.

## Version 0.7 (phase 7, part 1): reinstall the old PC's programs (Pro)

On the old PC, have a few everyday programs that aren't on the Pick your apps list (Spotify, Notepad++, Audacity, say). Make a new backup with this version. It can take a minute longer to say how many programs it found, while Windows' installer lists them.

1. **Noted.** Open the backup's `backup-details.json` on the drive. Near the end, `wingetPackages` lists ids such as `Spotify.Spotify`.
2. **Get Pro.** The header now shows **Get Pro**, which opens the Polar checkout page.
3. **Free version.** On the new PC, open **Pick your apps**. Under the app list, **More programs from your old PC** lists the programs with what each one installs. The ticks can't be changed, the text gives the price, and **Get Pro or enter a licence key** opens the licence window. Clicking **Install my apps** installs only the apps ticked in the list above.
4. **Pro.** Enter a Pro key. Without closing the app, the ticks on the card can now be changed. Untick one.
5. **Check the matches.** Each line's name matches a program you had, and the id under it is the right program. Note any that look wrong.
6. **Install.** Click **Install my apps**. The question lists every program by name. Click **Install**. The unticked one isn't installed, and the others appear in the Start menu.
7. **Left off.** If the old PC had TeamViewer or AnyDesk, the card says it isn't reinstalled and why. Visual C++, Edge and Intel or Realtek tools aren't listed.
8. **Already here.** Click **Back to the list**. Programs just installed are greyed out as already on this PC.
9. **Older backup.** With a 0.6 backup plugged in, the card isn't shown, and a short note says to back up the old PC again with this version.

## Version 0.8 (phase 7, part 2): send over the home network (Pro)

You need two PCs on the same Wi-Fi or router, both running this version, and a Pro key on the new PC.

1. **No Pro.** On the new PC without Pro, Unpack on this PC, **Receive from my old PC**. The window explains Pro with the price and a button to the licence window. Enter the key: the window moves straight on to waiting.
2. **Waiting.** The window shows this PC's name and its address. If Windows asks whether AM New PC can use the network, tick Private networks and click Allow.
3. **Finding.** On the old PC, Back up this PC, tick a small folder or two, then **Send to my new PC**. Within a few seconds the new PC is listed by name. Click **Connect**.
4. **Codes.** Both PCs show the same six-digit code. Click **No, they're different** on the new PC: the old PC says the other PC didn't go ahead, and nothing arrives. Click **Wait for the old PC again** and **Try again**, then click **Yes, they match** on both.
5. **Sending.** Both PCs show progress. Leave them alone for longer than the sleep timer: neither goes to sleep.
6. **Finished.** Both say everything arrived. On the new PC, **Unpack now** closes the window with the received backup chosen on the Unpack tab. Copy the files: they land in the usual folders.
7. **Remove the copy.** The finished Unpack screen says the received copy is still on the PC and its size. **Remove the received copy** asks first, then removes only that. The unpacked files are still there.
8. **Typed address.** On the old PC, type the address the new PC shows instead of picking from the list. It connects the same way. Type `kitchen`: it explains what the address looks like.
9. **Stop.** Start a bigger send and click **Stop** on the old PC. Both PCs say it was stopped, and what arrived can still be unpacked.
10. **Connection lost.** Start a send and turn off the old PC's Wi-Fi. Within five minutes both PCs say the connection was lost.
11. **Not enough room.** If you can, send more than the new PC has room for. Both PCs say so before anything is sent.
12. **Pick your apps and Set up my PC** on the new PC find the received backup's programs and printers, with no drive plugged in.

