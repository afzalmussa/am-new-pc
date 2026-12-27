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
