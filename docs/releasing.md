# Releasing AM New PC

How to publish a new version. The release workflow does the building, so a release is mostly checking.

## Do these first: not yet tried on real PCs

These have only been tested by the automated tests so far. Do them before the first release, and again after any change to them.

1. **A real AM New PC Pro key.** Make a key in Polar with a 100% discount code on the AM New PC Pro product (never a real card), then disable the code. Enter the key on a test PC: the header changes to "Pro". Click **Remove this PC**: it goes back to "Free version" and the activation disappears in Polar. Also check **Get Pro** in the header opens the right checkout page, showing £39.99. ([TESTING.md](../TESTING.md), versions 0.6 and 0.7.)
2. **A one-click reinstall.** On an old PC with a few programs that aren't on the Pick your apps list, back up with this version. On the new PC with Pro, check the matches on **More programs from your old PC**, untick one, and install the rest. Each ticked program installs and the unticked one doesn't. ([TESTING.md](../TESTING.md), version 0.7.)
3. **A transfer between two PCs.** Two PCs on the same Wi-Fi or router, Pro on the new one. Send a few folders with **Send to my new PC**, check the codes, let it finish, then **Unpack now**. Also try a typed address, **Stop**, and turning the old PC's Wi-Fi off part way. ([TESTING.md](../TESTING.md), version 0.8.)

Write down anything that looked wrong, and fix it on `main` before releasing.

## Before you release

1. Make sure `main` has everything you want in the release, and the latest **Build and test** run on `main` is green on the [Actions page](https://github.com/afzalmussa/am-new-pc/actions).
2. Download **AMNewPC-exe** from that run and work through [TESTING.md](../TESTING.md) on a spare PC or virtual machine. For a small fix, the sections it touches are enough. For the first release, do all of it.
3. Check the shipped settings in `src/AMNewPC.Core/Configuration/appsettings.json`: the Polar organisation id, the AM New PC Pro benefit id (`1e3d2e47-fe29-4f43-991f-5823f7ba1f2d`) and the checkout link. `sandbox` must be `false`. The tests check all of this too.
4. In Polar, check the AM New PC Pro benefit has **Limit Activations** on and set to 3.
5. Copy the notes for this version from [release-notes.md](release-notes.md), ready to paste.

## Choosing the version number

Versions look like `1.0.0`: the first number for big changes, the second for new features, the last for fixes. A version with a dash, like `1.1.0-beta.1`, is published as a pre-release, which the "latest download" link skips.

You don't need to change any file to set the version. The workflow takes it from the tag and builds it into the app, where it shows in the window and in the log.

## Publishing

On GitHub, open **Releases**, then **Draft a new release**. Type `v1.0.0` in **Choose a tag** and pick **Create new tag on publish**, keep the target as `main`, paste the notes, and click **Publish release** (not **Save draft**: a draft doesn't create the tag).

Or from a terminal in the repository, on an up-to-date `main`:

```
git tag v1.0.0
git push origin v1.0.0
```

Either way the **Release** workflow:

1. checks the tag looks like `v1.2.3` or `v1.2.3-beta.1`,
2. runs every test,
3. builds the single-file `AMNewPC.exe`,
4. writes `AMNewPC.exe.sha256` with its fingerprint,
5. attaches both files to the release. A release made on the Releases page keeps its notes; one made by pushing a tag gets notes generated from the merged pull requests.

A release made on the Releases page has no files for the few minutes the workflow takes, so the download link only works once the run on the [Actions page](https://github.com/afzalmussa/am-new-pc/actions) has finished.

The file is always called `AMNewPC.exe`, so [the download link](https://github.com/afzalmussa/am-new-pc/releases/latest/download/AMNewPC.exe) in the README always gets the newest release.

## After it's published

1. Open the release page and check both files are there.
2. Download `AMNewPC.exe` with the README's download link, run `Get-FileHash AMNewPC.exe` in PowerShell and check it matches the `.sha256` file.
3. Open it on a clean PC. Windows SmartScreen will show "Windows protected your PC" until the app is code-signed or enough people have run it. That's expected, and the README explains it.

## If something goes wrong

- **The release has no files.** Check the [Actions page](https://github.com/afzalmussa/am-new-pc/actions) for a **Release** run. If there isn't one, GitHub didn't start it (this can happen with a release first saved as a draft). Open **Release** on the left, click **Run workflow**, type the release's tag (for example `v1.0.0`) and click the green **Run workflow** button. It builds that tag and adds the files, keeping the notes.
- **The workflow failed.** Nothing is published. Open the run, fix the problem on `main`, delete the tag (on the Releases page, or `git push origin :refs/tags/v1.0.0` and `git tag -d v1.0.0`) and tag again.
- **A bad release went out.** Don't change it in place. Fix it on `main` and release the next fix version, for example `v1.0.1`. If it's serious, mark the bad release as a pre-release so the download link goes back to the one before.

## Code signing

The app isn't code-signed yet. When there's a certificate, signing goes in the release workflow after **Publish single-file app** and before the checksum is written, so the checksum matches the signed file.
