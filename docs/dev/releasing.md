# Releasing CODE Looper

How a release is made, for Windows and for the Mac, and what is open now. The rules of
[CLAUDE.md](../../CLAUDE.md) hold throughout: a release is published only on the owner's word, nothing is
force-pushed, the amp gets no store and no sound without the owner.

## Versions

- **Windows: 1.x**, the WPF app (`src/CodeLooper.App`), until the switch to the Avalonia window. The version is
  `<Version>` in `src/CodeLooper.App/CodeLooper.App.csproj`, and the same in
  `src/CodeLooper.Desktop/CodeLooper.Desktop.csproj` so both stay in step. Tag `v1.x.y` on the commit
  "Version 1.x.y" on `main`; the release is marked Latest.
- **Mac: 2.0 previews**, the Avalonia app (`src/CodeLooper.Desktop`), tag `v2.0.0-preview.N`, marked Pre-release and
  never Latest (so the Windows release stays the one GitHub shows first). The version is given to the build
  script; the projects keep 1.x until 2.0.
- **2.0** for both systems comes with the Windows switch (see [mac-port.md](mac-port.md), "The Windows switch").

## Release notes

English, in the style of 1.0 to 1.1.1: one opening line; **Download** (the zip, what to unzip and run, the
requirements, the first-run warning); **What's new** (or what's in it); the line of guide links in 11 languages;
**Full list of changes** as a compare link from the previous tag; and "CODE Looper is an independent project, not
affiliated with Marshall Amplification." No names of people, no serial numbers.

## Windows

On Windows, from the repository's folder, on `main` with the version commit:

```powershell
git switch main
git pull
dotnet build CodeLooper.sln -p:EnforceCodeStyleInBuild=true
dotnet test
dotnet publish src\CodeLooper.App -c Release -r win-x64 --self-contained false -o publish\v1.1.1\CodeLooper
Copy-Item LICENSE publish\v1.1.1\CodeLooper\
python -c "import shutil; shutil.make_archive('publish/CodeLooper-1.1.1-win-x64', 'zip', 'publish/v1.1.1', 'CodeLooper')"
```

- The zip holds one folder, `CodeLooper`, with the program's files and `LICENSE`, as in 1.0.0, 1.1.0 and 1.1.1:
  unzipped, it gives the program folder that the release notes tell the player to replace. It needs the .NET 9
  Desktop Runtime. Since the shared host (steps 2 and 3 of the port) it has `CodeLooper.Host.dll` and
  `CodeLooper.Platform.Windows.dll` (with their `.pdb`) besides 1.1.0's files; compare with 1.1.0's zip before
  replacing a release's zip. (Windows PowerShell's `Compress-Archive` can write `\` into the zip's paths, which
  other unzip programs take as part of a file name; Python's `shutil` writes `/`.)
- The owner checks it: unzip into a new folder, run `CodeLooper.exe` with the CODE (both dots green, a loop, the
  tuner), close it.
- The draft: `gh release create v1.1.1 --draft --target <sha of "Version 1.1.1"> --title "CODE Looper 1.1.1"
  --notes-file notes.md publish\CodeLooper-1.1.1-win-x64.zip`; a newer zip replaces the old one with
  `gh release upload v1.1.1 publish\CodeLooper-1.1.1-win-x64.zip --clobber`.
- On the owner's word: `gh release edit v1.1.1 --draft=false --latest`.

## Mac

On the Mac, from the repository's folder, on `main`, with the looper closed:

```bash
tools/mac-app/make-app.sh --version 2.0.0-preview.1
tools/mac-app/make-app.sh --version 2.0.0-preview.1 --rid osx-x64
```

- Each makes `dist/<rid>/CODE Looper.app` and `dist/CodeLooper-<version>-mac-<arm64|x64>.zip`, self-contained, signed
  ad hoc, macOS 15 or newer (see [mac-port.md](mac-port.md), "Step 4: the app bundle"). The script stops if the
  publish output has anything it does not expect or the signature does not verify.
- Checks without a screen, from the bundle: `"dist/osx-arm64/CODE Looper.app/Contents/MacOS/CodeLooper" --guide
  <folder> --lang ru` (the guide's pictures) and `--snapshot <file>.png` (silent, the system's devices); the Intel
  build the same under Rosetta with `arch -x86_64`.
- The owner opens the `.app` with the CODE. The journal (`~/Library/Application Support/CodeLooper/looper.log`)
  then says `«CODE» → «CODE»` for the audio, and `midi-monitor.log` grows when a footswitch button is pressed; the
  MacBook's own microphone and speakers there mean the CODE was not found.
- The draft: `gh release create v2.0.0-preview.N --draft --prerelease --target <sha> --title "CODE Looper 2.0
  preview N for Mac" --notes-file notes.md dist/CodeLooper-…-mac-arm64.zip dist/CodeLooper-…-mac-x64.zip`. The
  owner downloads a zip from the draft with a browser and opens it (Open Anyway): only a downloaded copy shows
  macOS's block.
- On the owner's word: `gh release edit v2.0.0-preview.N --draft=false --prerelease --latest=false`.

## Open now (20 December 2026)

- **2.0.0-preview.1 for the Mac is published** (tag on `65c037b`), with the arm64 and the Intel zip. Not checked
  yet: the `.app` with the CODE and the footswitch (the owner's runs on 20 December had no CODE connected, per the
  journal), a copy downloaded from GitHub, an Intel Mac.
- **1.1.1 for Windows is published** and Latest (tag on `3de5aac`, "Version 1.1.1"), 20 December 2026. Its zip was
  built on Windows from `main` (the same code as `3de5aac`), compared with 1.1.0's and run by the owner with the CODE
  and the footswitch; it replaced the zip the Mac had built. The Mac preview's link to the latest release leads to
  it.

### For the session on Windows

1. `git pull` on `main`, then build, test and make the zip as under [Windows](#windows).
2. Compare its files with 1.1.0's (`gh release download v1.1.0 -p "*.zip" -D publish\v1.1.0`, then list both):
   the same, plus the shared host's two libraries.
3. The owner runs it with the CODE: both dots green, a loop, the tuner (the low E reads E2; a string is ticked
   only once it has settled).
4. Replace the draft's zip (`--clobber`) and show the owner the draft's notes. Publish only on their word, then
   check that 1.1.1 is Latest and that the Mac preview's link to the latest release leads to it.
5. Then the Avalonia app on Windows (`dotnet run --project src\CodeLooper.Desktop -c Release`), what step 3 has not
   confirmed there yet: exclusive mode, Restart audio, a pulled cable, a sleep, a second copy, the screen kept on.
   The journal (`%APPDATA%\CodeLooper\looper.log`) records each of them. Write what was seen into
   [mac-port.md](mac-port.md), "Step 3 on Windows"; commit and push only when the owner asks.
