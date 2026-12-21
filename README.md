# Crab Fight Till Death

Two pixel crabs fight to the death across your whole screen, on Windows, Mac or Android, over the top of whatever you are doing, and get better at it by practising.

![An ice wall, a K.O., a meteor strike, and both crabs healing](docs/fight.png)

## Install

### Windows

**[Download CrabFightSetup.exe](https://github.com/Maze006/crab-fight-till-death/releases/latest/download/CrabFightSetup.exe)** and open it. That's all: it installs and the fight starts.

- Works on 64-bit Windows 10 and 11. No administrator rights, nothing else to install.
- The app isn't code-signed, so Windows may say it protected your PC. If you trust it, click **More info**, then **Run anyway**.
- To start it again, open **Crab Fight** from the desktop or Start menu. To remove it, go to **Settings > Apps > Installed apps > Crab Fight > Uninstall**.

### Mac

**[Download CrabFight.dmg](https://github.com/Maze006/crab-fight-till-death/releases/latest/download/CrabFight.dmg)**, open it, drag **Crab Fight** onto **Applications**, and open it from there.

- Works on Apple silicon and Intel Macs with macOS 14 or newer.
- The app isn't signed with an Apple certificate, so the first time macOS will refuse to open it. If you trust it, go to **System Settings > Privacy & Security**, scroll down and click **Open Anyway**. You only need to do this once.
- To remove it, drag it from Applications to the Bin. What the crabs learned is in `~/Library/Application Support/Crab Fight`.

### Android

**[Download CrabFight.apk](https://github.com/Maze006/crab-fight-till-death/releases/latest/download/CrabFight.apk)** on your phone and open it. Android asks whether your browser may install apps: allow it, then tap **Install**.

- Works on Android 8 or newer.
- It isn't from the Play Store, so Play Protect may warn you. If you trust it, tap **More details**, then **Install anyway**.
- The crabs fight in the app. Tap **Over other apps** to let them loose over everything else, as on a computer: the first time, Android asks you to allow **Display over other apps** for Crab Fight, then come back to the app. Over other apps they are a little see-through, because Android only lets your taps through a layer that is at most 80% opaque.
- To bring them home, tap the red **STOP** button or open the app again. While they are out, Android shows a notification for them.
- On a phone there is no Ollama, so the crabs practise alone, and only while it charges.
- A new version may need you to remove the old one first, because each one is signed with a new key.

### Stopping it

Click the red **STOP** button at the top right. It is there whenever the crabs are.

## The fight

- The whole screen is the floor. Your clicks go straight through the crabs, and they hide while a full-screen game or video is open.
- **Weapons** parachute in and the first crab there keeps them: gun, bow, bomb, hammer and shield. Everyone has a spear.
- **Magic:** fireball, ice, lightning, meteor, gust, teleport, ice wall, and a heal that takes five seconds and is lost to any hit.
- **Blocking** with a shield stops 99% of the damage, with any other weapon 60%, but nobody can attack while blocking.
- Heavy hits leave craters, cracks and scorch marks. Every round ends in a finishing leap.

Right-click the crab by the clock (on a Mac, click the one in the menu bar) to pause, change the size, or turn learning off.

## How they learn

Each crab has its own small neural network. While the app is open it practises quietly in the background, in simulated rounds against the other crab, its own past selves and a scripted fighter. A new brain only goes on screen after beating the old one, and the crab gains a level.

If you have [Ollama](https://ollama.com), a language model on your computer becomes their trainer. Every few minutes it looks at how a crab has been fighting and decides what it should practise next. Pick the model under **Trainer model** in the crab's menu, or choose **None**. By default it uses `qwen3.5:9b`, or your smallest model if you don't have that one. Without Ollama the crabs simply practise alone.

Everything happens on your computer. The app only ever talks to Ollama at `127.0.0.1`, and never sends anything over the internet. Practice stops on battery power and during full-screen apps.

## Build it yourself

On Windows, everything needed is already there:

```
build.cmd    builds "Crab Fight.exe" and CrabFightSetup.exe
test.cmd     runs the tests
```

On a Mac, with the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Apple's command line tools:

```
mac/build.sh                                 builds mac/build/CrabFight.dmg
dotnet run --project mac/tests -c Release    runs the tests
```

For Android, with the .NET 10 SDK and `dotnet workload install android`:

```
dotnet publish android/CrabFight.Android.csproj -c Release -o android/out    builds the .apk
```

Every push is built, tested and played on an Android emulator ([android.yml](.github/workflows/android.yml)), and on an Apple silicon and an Intel Mac by [GitHub Actions](.github/workflows/mac.yml). Pushing to the `release` branch builds both apps and publishes them as a release ([release.yml](.github/workflows/release.yml)).

| File | What it does |
| --- | --- |
| `src/Fight.cs` | The rules, shared by the app and the training |
| `src/Brain.cs` | The networks and how they learn |
| `src/Trainer.cs`, `src/Coach.cs` | The Ollama trainer, and practice in the background |
| `src/Show.cs`, `src/Painter.cs`, `src/Canvas.cs`, `src/Picture.cs` | Rounds, effects and drawing |
| `src/Settings.cs`, `src/Json.cs` | Saved settings, and reading and writing JSON |
| `src/Overlay.cs`, `src/Setup.cs` | Windows: the window, menu and stop button, and the installer |
| `mac/main.swift`, `mac/core/Engine.cs` | Mac: the window, menu and stop button, and the way in to the shared code |
| `android/MainActivity.cs`, `android/CrabService.cs`, `android/Arena.cs` | Android: the app's screen, the crabs over other apps with their stop button, and the way in to the shared code |
