# Crab Fight Till Death

Two pixel crabs fight to the death across your whole Windows screen, over the top of whatever you are doing, and get better at it by practising.

![An ice wall, a K.O., a meteor strike, and both crabs healing](docs/fight.png)

## Install

**[Download CrabFightSetup.exe](https://github.com/Maze006/crab-fight-till-death/releases/latest/download/CrabFightSetup.exe)** and open it. That's all: it installs and the fight starts.

- Works on 64-bit Windows 10 and 11. No administrator rights, nothing else to install.
- The app isn't code-signed, so Windows may say it protected your PC. If you trust it, click **More info**, then **Run anyway**. Or [build it yourself](#build-it-yourself); it takes a few seconds.
- To stop the fight, click the red **STOP** button at the top right. To start again, open **Crab Fight** from the desktop or Start menu.
- To remove it, go to **Settings > Apps > Installed apps > Crab Fight > Uninstall**.

## The fight

- The whole screen is the floor. Your clicks go straight through the crabs, and they hide while a full-screen game or video is open.
- **Weapons** parachute in and the first crab there keeps them: gun, bow, bomb, hammer and shield. Everyone has a spear.
- **Magic:** fireball, ice, lightning, meteor, gust, teleport, ice wall, and a heal that takes five seconds and is lost to any hit.
- **Blocking** with a shield stops 99% of the damage, with any other weapon 60%, but nobody can attack while blocking.
- Heavy hits leave craters, cracks and scorch marks. Every round ends in a finishing leap.

Right-click the crab icon by the clock to pause, change the size, or turn learning off.

## How they learn

Each crab has its own small neural network. While the app is open it practises quietly in the background, in simulated rounds against the other crab, its own past selves and a scripted fighter. A new brain only goes on screen after beating the old one, and the crab gains a level.

If you have [Ollama](https://ollama.com), a language model on your computer becomes their trainer. Every few minutes it looks at how a crab has been fighting and decides what it should practise next. Pick the model under **Trainer model** in the crab icon's menu, or choose **None**. By default it uses `qwen3.5:9b`, or your smallest model if you don't have that one. Without Ollama the crabs simply practise alone.

Everything happens on your computer. The app only ever talks to Ollama at `127.0.0.1`, and never sends anything over the internet. Practice stops on battery power and during full-screen apps.

## Build it yourself

Everything needed comes with Windows:

```
build.cmd    builds "Crab Fight.exe" and CrabFightSetup.exe
test.cmd     runs the tests
```

| File | What it does |
| --- | --- |
| `src/Fight.cs` | The rules, shared by the app and the training |
| `src/Brain.cs` | The networks and how they learn |
| `src/Trainer.cs`, `src/Coach.cs` | The Ollama trainer, and practice in the background |
| `src/Show.cs`, `src/Painter.cs`, `src/Canvas.cs` | Rounds, effects and drawing |
| `src/Overlay.cs` | The see-through window, stop button and menu |
| `src/Setup.cs` | The installer |
