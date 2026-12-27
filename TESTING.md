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
