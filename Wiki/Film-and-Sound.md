# Film and sound

## From a game to a film

`Replay` notes the state of every unit after every event. `GameFilm` turns these moments into a film before the first picture is drawn:

1. `PlanShots` gives every event its time.
2. `PlanEffects` adds everything that flies, burns or bursts.
3. `PlanCamera` places the camera.
4. Drawing second *t* then depends on nothing but *t*.

The same second always gives the same picture, so the film can be wound back and forth, and saved at any speed.

## Drawing

- `Models.cs` builds every man, vehicle, tree and house out of simple shapes in code. There are no model files. Vehicles are made to the measures in the army book.
- `Gpu.cs` draws with Direct3D 11 into memory, so the same picture can go to the window and into a video. Without a graphics card Windows' own software does it.
- `VideoFile.cs` writes MP4 (H.264) with Media Foundation.

Both are parts of Windows and are called directly, so the program needs no packages.

On the phone `Mobile/Game/App/Gpu.cs` takes the place of `Gpu.cs`. It sends the same models to the page, where `film.js` draws them with WebGL.

## Sound

`SoundBank` works out every sound when the program starts, from noise and tones. There are no sound files. `Mixer` adds sounds up, for the loudspeakers and for the sound track of a video. `BattleSounds` chooses the sound that goes with an event.
