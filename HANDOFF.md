# Handoff

State of the project, what changed, and what is left to do. Written for someone joining
who has not seen the earlier work.

## Where the project stands

SatTrak is a Unity satellite visualization. It downloads TLE orbital elements, propagates
them with SGP4 and renders the full active catalogue, about 16000 satellites, around a globe.

The goal is to publish it as a WebGL build served from a container, installable with
`docker compose pull` like PicHunter, SolarFlow and the Spesen generator.

| | |
| --- | --- |
| Unity | 6000.6.7f1 |
| Runs in the editor | yes, no account or API key needed |
| WebGL build | works, 21 MB first load, models stream on demand, 5 to 10 minutes on a warm library |
| Container | rebuilt on Unity 6 and verified end to end through nginx, music cache rule included |
| Release | every `v*` tag builds and publishes the image and the release; `v0.6.0` was the first with the city and satellite views |
| Open blocker | none — the menu, the localization and the language switch all work in the browser |

Cesium is gone, the TLE path no longer uses APIs WebGL lacks, and the asset budget has been
cut far enough that the build loads quickly in a browser.

What has been verified, and how, matters here. The current build was run from the container
image, built locally with `docker build`, and driven by hand in a browser. Every response type
carries the right headers: the `.br` files go out with `Content-Encoding: br` and the right MIME
type, the loader and `index.html` with `no-cache`, `/tle/active.txt` with ten minutes, and
`/StreamingAssets/music/` as `audio/mpeg` with the one year immutable rule. In the browser the
menu renders, the TLE file comes from `/tle/active.txt` rather than the bundled fallback, a
track streams, and the game scene loads with the globe and its satellites within about ten
seconds.

**Do not measure anything in a browser pane you cannot see.** Chrome throttles
`requestAnimationFrame` in a hidden pane to about one frame per second, and Unity's player loop
runs on it. Under that throttle the satellites took a minute to appear and the ISS model took
twelve minutes to load, and both looked like bugs. Everything measured here was measured in a
headless Chrome started with `--disable-background-timer-throttling
--disable-renderer-backgrounding --use-angle=metal`, driven over the DevTools protocol, which
renders on the GPU at a steady 60 frames per second in the menu.

The image itself has only been built on an arm64 Mac. The `linux/amd64` half and the CI
licence are still proven only by the first tagged Unity 6 run.

## Getting it running

```bash
git lfs install
git clone https://github.com/JanVogt06/SatTrak_Satellite-Visualization.git
cd SatTrak_Satellite-Visualization
git lfs pull
```

`git lfs pull` is not optional. Without it the satellite models and the city database are
130-byte pointer files and the project will not run.

Add `unity/` as a project in Unity Hub. There is no token or config file to fill in.

## What changed

120 commits, in ten blocks.

**Cleanup.** The repository was restructured: `unity/Assets/Project` holds everything
written for this project, `unity/Assets/ThirdParty` holds vendored assets. Dead code and
duplicate assets were removed, nine scripts were converted from Windows-1252 to UTF-8,
explanatory comments were stripped, and German identifiers, log messages and inspector
labels were translated. `.gitignore` used to point at `UnityProject/` while the folder was
called `UnityProjekt/`, so none of its rules had ever applied.

**Cesium removal.** Cesium for Unity is a native plugin with no WebGL target, and it
required a personal Cesium Ion token. It has been replaced by four components under
`unity/Assets/Project/Scripts/Geo`:

| Script | Responsibility |
| --- | --- |
| `Wgs84` | Ellipsoid math: geodetic ↔ ECEF, East-Up-North basis |
| `Georeference` | Local frame origin, ECEF transforms, floating origin |
| `GlobeAnchor` | Keeps a transform fixed to a geographic position |
| `EarthGlobe` | Generates the textured globe mesh |

`Georeference` is a drop-in replacement for `CesiumGeoreference`: same fields, same
runtime-movable origin. The scene still lives in an East-Up-North frame anchored near Jena
(51.21796° N, 11.66699° E, 400 m) whose origin follows the camera. That is deliberate — it
keeps float precision usable near the ground.

The axis convention is **+X East, +Y up, +Z North**, taken from Cesium's own source
(`CesiumGeoreference.cs:73`). The basis has determinant −1 because ECEF is right-handed and
Unity is left-handed.

The math was verified against the ECEF values Cesium itself had written into the scene:
agreement to 0.0000 mm, determinant −1.000, and the earth centre lands at
(0, −6365550.7, +20890.5) in the local frame, matching an independent calculation. Of the
65536 globe triangles, 65024 face outward, 0 face inward and 512 are degenerate (the poles).

**TLE data flow.** See the next section.

**Shipping.** The asset budget was cut, the container and the release pipeline were built and
`v0.1.0` was tagged. See the two sections after that.

**Unity 6.** The project moved from 2022.3.62f3 to 6000.6.0f1, and later to the patch release
6000.6.7f1, which changed nothing but four package versions. Unity Hub installs editors without
the WebGL module unless it is ticked; a build without it fails with *SBP ErrorError* after
*Switching to WebGLSupport is disabled*. It cost far less than the
`unity6-upgrade` branch suggested: exactly one compile error in the whole project
(`TMP_Text.enableWordWrapping`, now `textWrappingMode`) and one file the API updater fixed by
itself (`Rigidbody2D.velocity`, now `linearVelocity`). URP went 14.0.12 to 17.6.0 without a
single shader or material breaking, because the project has no renderer features, no shader
graphs and six materials.

The risk worth recording is the one that did *not* fire. `com.atteneder.gltfast` was pinned
to nothing — a bare git URL resolving to whatever `HEAD` was — and had to become
`com.unity.cloud.gltfast`, which reimports all 25 `.glb` files. Scenes reference those models
as `{fileID, guid}`, and the `.glb.meta` files carry an empty `internalIDToNameTable`, so the
ids are generated at import rather than pinned. Had the new importer numbered them
differently, every model reference in both scenes would have broken silently. Capture the
mapping before such a change and diff it afterwards:

```bash
grep -oE "fileID: -?[0-9]+, guid: \w+" unity/Assets/Project/Scenes/*.unity
```

All 25 came back identical — glTFast derives the id from the node name, and the Unity fork
kept that scheme. Scenes and prefabs were not touched at all; of 590 changed files, 572 were
`.meta` files getting importer format bumps.

**Coordinates and time.** Checking the terminator turned up three faults that predate every
change here and that nobody could have seen from orbit, because a cloud of 16000 dots around a
sphere looks right in any orientation. All three are fixed and verified in the browser.

- *Satellites were drawn in the wrong frame.* `ToSphericalEcef` in the vendored SGP code
  returns `(-r cos φ cos λ, r sin φ, r cos φ sin λ)` — Y as the polar axis, X mirrored — and
  that went straight into the true ECEF to local matrix. The globe uses WGS84 ECEF with Z at
  the pole, so the whole constellation was rotated 180° about an oblique axis: a satellite
  over Jena was drawn over Indonesia at 7° N, 128° E, and the geostationary belt ran over the
  poles. `ConversionExtensions.ToEcef` now rotates the ECI position by GMST, the same angle
  SGP's own `ToGeodetic` uses. **The check to repeat:** look at the earth from the equator and
  the geostationary belt must be a horizontal line through it.
- *Satellites ran ahead by the UTC offset.* `TimeSlider` keeps local time, and
  `CurrentTime - Epoch` subtracts a local from a UTC `DateTime`, which ignores `Kind`. In
  Germany that put every satellite one or two hours ahead — more than an orbit for anything
  in LEO. `TimeSlider.CurrentSimulatedTimeUtc` exists for consumers; the display stays local.
- *The sun was in a frame that does not exist.* `DayNightSystem` built the sun direction with
  +Y as the earth's axis and used it as a world direction, but the world is East-Up-North at
  an origin that follows the camera. Europe sat in the dark at noon. The sun position now comes
  from the Astronomical Almanac's low precision formula (about 0.01°), rotated by GMST into
  ECEF and mapped through `Georeference`. Checked against the equation of time for three dates,
  then in the browser: Europe and Africa lit at 13:00 UTC, the Arctic in polar night and
  Antarctica in sunlight a week after the equinox.

The terminator was a transparent blue and white sphere around the globe then. It hid the map and
is gone; see the globe entry under cities, earth view and satellite shapes.

**Terrain and the web page.** Earth mode streams real terrain and Sentinel-2 imagery without a
key, and the Unity page is replaced by a SatTrak template. Both are written up under open items.

**Speed, models and text.** Space mode went from 15 to 60 frames per second, every satellite
model now streams on demand, the first load halved again to about 26 MB, satellite tracking
uses real coordinates, and the text renders sharp after the TextMesh Pro shaders were brought
up to date. The project moved to Unity 6000.6.7f1. Each is written up below.

**City search and the ISS.** Picking a city flew to the first place with that name, because
the rows were looked up by name: of the two Jenas, the one in Germany was never reachable. The
row now hands its own entry over, and exact matches sort first, then prefixes. In space mode
the ISS is its own model, about 1500 km across so it reads at globe distance, with a grey
`emissiveFactor` through a property block so it stays visible on the night side; earth mode
clears the block. The other satellites were instanced spheres then; see the entry on satellite
shapes below.

**Code review, December 2026.** The whole project was read once. What changed in behaviour:

- *View changes can overlap.* `ViewModeController` has one fade target and one place that stops
  running flights, `SearchPanelController` one pending selection. The last choice wins; before,
  picking a city right after a satellite left the camera tied to the satellite.
- *Free flight ends with the pointer lock.* Browsers release the pointer on `Esc`, but
  `Cursor.lockState` stays `Locked` then, so `FreeFlyCamera` asks the page through
  `PointerLockButton.HasPointer`. It moves in `Update` now, `FixedUpdate`
  made it stutter.
- *Height filter.* `SatelliteManager` checks heights continuously from the current positions, 2000
  satellites per frame. The old one ran once when the slider moved and stopped at the first
  satellite that had decayed.
- *Heatmap* counts only satellites that are shown and spreads its work over four frames.
- *Day and night off* now lights cities and terrain evenly too, not just the globe.
- *Speed slider* is curved (`SpeedCurve`), so low speeds can be set. Simulated time is a double.
- *Orbits* are recomputed when 20 simulated seconds have passed instead of every frame.
- *Saved settings.* Quality, crosshair and pointer are applied on start. The language follows the
  system until one is chosen, see `LanguageSetting`.
- *Language events* are unsubscribed. Every handler on `SelectedLocaleChanged` must be, the event
  outlives the scene.
- *Failed downloads.* City tiles and music are asked for again after a pause.
- *Server.* nginx compresses the TLE file, 2.7 MB become 1 MB, and answers unknown paths with 404
  instead of the start page.

`ThirdParty/Skyboxes` and the old icon packs in `Art/UI`, 232 MB, are gone; no scene used them.

**Passes, city lights, groups, ground track and touch, December 2026.**

- *Input.* `PointerGestures` turns mouse, trackpad and touch into turn, move, twist and zoom, measured
  in screen heights, and all cameras read only that. Unity sees a trackpad swipe as a mouse wheel, so
  in the browser `PointerGestures.jslib` listens itself: a wheel with full 120 steps zooms, everything
  else turns, `ctrl` or a Safari gesture event is a pinch.
- *Globe.* `GlobeRotationController` keeps longitude, latitude and height. It used to turn around an
  axis through the start place, so dragging sideways rolled the picture. The place under the pointer
  now stays there.
- *Touch.* Flying without a pointer lock works with `FlightTouch`. `ResponsiveCanvas` holds the
  positions that differ on small screens, one list held sideways and one held upright; everything
  else keeps the layout of the scene.
- *Passes.* `PassFinder` looks five days ahead. A pass counts while the place is dark, sun lower than
  6 degrees below the horizon, and the satellite is in sunlight. It skips the time a satellite needs
  at least to come into reach, so the search takes a few frames. Which satellites are bright enough is
  a list of names, the catalogue has no brightness. The result is only as good as the orbit data,
  after two weeks times are off by minutes.
- *City lights.* `CityLights.jpg` is Black Marble 2016 reduced to the lights: red minus half of blue
  removes the bluish land. `CityLights` in `Atmosphere.hlsl` is used by globe and terrain and fades
  out when the camera comes down, there the streets glow.
- *Groups.* `SatelliteGroup` goes by the beginning of the name, or by any part after `*`. The first
  match counts, the rest is geostationary or other. The colour is an instanced property, written only
  while colouring is on.
- *Bloom* is clamped to 6. A satellite mirroring the sun lit up half the sky otherwise.
- *Ground track.* Lines on the ground are drawn nearer to the camera in the depth buffer (`_Lift`),
  the globe would flicker through them otherwise.

**New look, December 2026.** The game now carries on what the loading page starts: thin word mark,
blue glow on the horizon, orbits with a bright head.

- *Sky.* `Art/Sky/Stars.shader` computes the stars, `SpaceSkybox.mat` uses it. They are kept small
  and dim on purpose, brighter ones look like satellites. `Geo/Halo.shader` draws the glow around
  the globe on the inside of a larger sphere; `Atmosphere` fades it in between the two heights of
  `_haloHeight`. `plain_starfield_1.png` and `StarsBG.PNG` are no longer used.
- *Menu.* `MenuGlobe` hangs below the camera, so the earth keeps its place while the stars turn. It
  sets the shader globals that `Atmosphere` sets in the game. The light hangs below the camera too.
- *Panels.* `VerticalGradient` shades the white shapes from top to bottom through the vertex
  colours. `HudButton.marker` is switched on and off as an object now, with everything below it.
- *Satellite card.* `OrbitCard` asks the propagator five times a second. `OrbitDiagram` draws the
  ellipse from the elements at epoch, so the point drifts a little when the data is weeks old; the
  numbers beside it do not. The colours of the orbit classes are in `OrbitClass`.
- *Orbits.* `SatelliteOrbit` builds a ribbon and `OrbitLine.shader` widens it on the screen, so it is
  as thin up close as from afar. It covers one revolution, three hours at least.
- *Own canvases.* `StatusBar` and the satellite card have a nested canvas each. They change all the
  time, and without it the whole interface was rebuilt every frame: 49 instead of 59 frames per
  second.
- *Digits.* `GameText.Digits` sets numbers in fixed width, otherwise the clock jumps every second.
- *Thin font.* `LeagueSpartan-Thin SDF` lacks K, digits and more, `LeagueSpartan-ThinLatin SDF` is
  its first fallback and fills the gaps.

**New interface, December 2026.** Both scenes were laid out again on the existing objects.

- *Look.* Everything is built from the white shapes and line icons in `Art/Interface`, drawn for
  this project and tinted on the `Image`. `panel` and `panel_line` are nine-sliced, the corner
  radius is 40 divided by `Pixels Per Unit Multiplier`. Colours: panel `0B101C`, text `EEF1F8`,
  muted `9AA5BC`, accent `FFB400`; panels run from `1A2540` to `080C18`, controls are tinted
  `A9C4FF`.
- *Behaviour.* `SlidePanel` moves and fades a panel, `HudButton` tints icon and label for the
  normal, selected and disabled state. They replace the animator controllers and the sprite and
  colour swaps that were spread over five scripts. The time panel stays active while closed,
  because the clock runs on it.
- *Menu.* The entries in `MenuManager.desktopOnly` (quit, resolution) are hidden in the browser.
  The help texts are `UI/HelpContent/*.md`, their pictures `Resources/HelpImages`.
- *Pointer lock.* Safari only lets a page lock the pointer inside the input event itself, and
  Unity asks one frame later, which raised an error dialog on every switch to free flight.
  `PointerLockButton` tells the page when the mouse is over the button, and the script in the
  WebGL template then locks inside the click. Chrome is more lenient, so test this with Safari or
  with a page that refuses `requestPointerLock` outside of an event. The fix was checked in Chrome
  under that simulated rule, not in Safari itself.
- *Globe under the terrain.* `TerrainTiles` copies the main texture of the globe material, so the
  globe shader has to mark `_BaseMap` as `[MainTexture]`; without it the globe turns plain white.

**Cities, earth view and satellite shapes, December 2026.** Built for
WebGL with 6000.6.12f1 and the pinned packages, then driven with mouse and keyboard in Chrome on
an M3 at 1440x810: city search, flight, ground camera, wheel zoom, satellite tracking and the way
back to space work, at 55 to 60 frames per second in space and over Dresden and Denver. The first
load is 27 MB. The container image was not rebuilt.

- *City search.* `tools/build-city-database.py` builds the database from the GeoNames dumps:
  64768 places with region, population and elevation in German and English. Districts and
  duplicates are gone and no two rows read the same. The flight used to stop above the city
  while looking 40 degrees past it, so the city was never in view; `GlobeFlight` now aims at it.
- *Earth view.* `Geo/City` turns OpenStreetMap vector tiles from OpenFreeMap into buildings,
  streets, water and parks within 7 km of the camera. No key and no account. The tile address
  comes from the TileJSON on `CityTiles`; another OpenMapTiles server or a self-hosted one works
  by changing that field. Without the service the terrain is still there. Terrain tiles load by
  urgency, and `Geo/Atmosphere` adds sky and haze. `GroundOrbitCamera` turns, zooms and moves
  the view with the mouse.
- *Globe.* `Geo/EarthGlobe.shader` lights the map itself: full colour by day, dim but readable at
  night, brighter water and a blue rim. All of it is adjustable on `Earth.mat`. With the day and
  night cycle off or the heatmap on, `Atmosphere` sets `_DayNightAmount` to 0 and the whole globe
  is lit evenly.
- *Satellite shapes.* `tools/build-satellite-shapes.py` (Blender) reduces every glb to 420 and 60
  triangles with one colour per face, 252 KB for all of them. `SelectSatelliteShapesJob` picks
  size, detail and orientation and skips what is off screen or behind the earth. The full glb
  only loads within 400 km. In the editor space mode went from 56 to 69 frames per second
  against the instanced spheres. `modelRules` on `SatelliteManager` maps names to models; the
  model of a satellite that has no rule only stands for its family. Run the script again after
  adding a model.

**Performance and caching.** The ISS model now loads on demand, distant satellite models are
hidden in earth mode, the build files carry content hashes, and the free fly speed follows the
altitude. Each is written up below, under the asset budget and the open items.

**Making it work in a browser.** The music left the build and now streams from
`StreamingAssets`, which halved the first load. Then the reason nobody had noticed how broken
the web build was: no text rendered at all, in either scene. That turned out to be the TMP
shader, not localization — and behind it a second fault, two Addressables operations that
never complete on the web. Both are written up under "Open items and known issues", along
with the near clip plane, the camera speed, the dangling lighting settings asset and a
`Shader.Find` that asked for a built-in shader under URP.

## How TLE data reaches the app

Clients never contact CelesTrak. `TleSource` tries two sources in order:

1. `tle/active.txt` on the hosting server, relative to the page
2. the snapshot bundled in `unity/Assets/StreamingAssets/tle/active.txt`

Both URLs are inspector fields on `SatelliteManager`. `StreamingAssets` matters: unlike
`Resources`, its files ship as loose files next to the build and are fetched over HTTP, so
**the container can replace the TLE file without rebuilding Unity**.

Refresh the committed snapshot with:

```bash
./tools/update-tle-snapshot.sh
```

### Two traps worth knowing

CelesTrak throttles repeated downloads of the same group. When it does, it answers with
**HTTP 200** and a plain-text notice instead of element sets:

```
GP data has not updated since your last successful
download of GROUP=active at 2026-08-31 15:13:07 UTC.
Data is updated once every 2 hours.
```

Both `TleSource` and `tools/update-tle-snapshot.sh` reject anything that is not in
three-line TLE format, so this can no longer be mistaken for data. Do not poll CelesTrak in
a loop — doing so gets the IP answered with HTTP 403 for a while.

TLE data ages. Along-track displacement caused by atmospheric drag, computed from a real
ISS element set:

| Age | Displacement |
| --- | --- |
| 1 day | 2 km |
| 7 days | 111 km |
| 30 days | 2047 km |
| 90 days | 18425 km |

SGP4 models this, so it is not raw error, but the model's uncertainty grows the same way
because drag depends on solar activity. This is why the container refreshes the file every
two hours rather than relying on the release cadence.

The committed snapshot holds the full active catalogue, 16046 element sets. Refresh it
before a release so the bundled fallback is not stale.

## How a release works

The version follows the tag on its own. The workflow passes `-sattrakVersion <tag>` to
`BuildWebGL.Run`, which sets `PlayerSettings.bundleVersion` for the build and puts the old value
back afterwards, so nothing is committed. `v0.4.4` shows as `Version: 0.4.4` in the main menu,
in the page's info dialog and as Unity's `productVersion`. Manual runs show `dev-<commit>`;
local builds without the argument use `git describe`. Do not type a version anywhere.

Tagging is the whole process:

```bash
git tag -a v0.4.0 -m "..." && git push origin v0.4.0
```

`.github/workflows/release.yml` then refreshes the TLE snapshot, builds WebGL through GameCI,
pushes a `linux/amd64` and `linux/arm64` image to `ghcr.io/janvogt06/sattrak` and creates the
GitHub release. Consumers run:

```bash
docker compose pull && docker compose up -d
```

Port comes from `SATTRAK_PORT`, default 8003. `TLE_REFRESH_SECONDS` controls the refresh
interval, `0` disables it.

Running the workflow manually from the Actions tab builds without publishing and attaches
the result as an artifact — use that to check a change before tagging. The first run takes
one to three hours because the Unity library cache is cold; later runs reuse it.

CI needs `UNITY_EMAIL`, `UNITY_PASSWORD` and `UNITY_LICENSE`. GameCI publishes
`unityci/editor:ubuntu-6000.6.7f1-webgl-3`. The licence is proven on Unity 6: the `v0.4.0` run
activated it and compiled the whole project.

That run still failed, and the cause is worth knowing. With **Name Files As Hashes** turned on,
Unity's build backend on the Linux runner re-ran its build program six times, each time
because one of its own intermediate files had a new timestamp, and then gave up with
*Internal build system error. Backend has requested a buildprogram run 6 times*. It is a known
Unity bug tied to that setting, and it never happened on the Mac. The setting is off again;
see the caching note under open items for what replaced it. A manual run on `main` with the
setting off then built cleanly in 36 minutes on a warm cache: 138 MB, no errors, two backend
reruns instead of six. `v0.4.0` published nothing — no image, no release — so the next tag is
the first Unity 6 release.

## What the asset budget looks like

Five builds, each measured:

| | 1 | 2 | 3 | 4 | 5 |
| --- | --- | --- | --- | --- | --- |
| Build size | 283 MB | 249 MB | 223 MB | 156 MB | **148 MB** |
| Textures uncompressed | 718 MB | 718 MB | 456 MB | 243 MB | 243 MB |
| Build time | 33 min | 11 min | 8.5 min | 6 min | 6 min |

What each step did: the binary city database, then model textures capped at 1024, then at
512 plus the earth texture at 4K, the starfield at 2K and audio quality at 0.35, then help
images at 1024.

The lesson worth passing on: **judge assets by Unity's build report, not by file size on
disk.** `starlink_spacex_satellite.glb` is 15 MB as a file and was 257 MB in the build,
because glTF stores textures PNG compressed and three 4096x4096 maps expand seventeenfold on
import. `tools/shrink-model-textures.py` rewrites the embedded images; untouched originals
live in `art-source/models/`, outside `Assets/` so Unity does not import them. The shrunk
files keep their names, meta files and GUIDs, so no scene reference breaks.

Largest remaining assets: `ISS_stationary.glb` at 48.8 MB (26 textures, none oversized on
its own), then the audio tracks at roughly 10 MB each.

The Unity 6 upgrade moved that to 140 MB on its own: `SatTrak.data.br` fell from 138 MB to
129 MB while `SatTrak.wasm.br` grew from 7.4 MB to 8.8 MB. The engine got bigger, the assets
got slightly smaller, and the picture did not change — **the engine was never the problem.**
Streaming the music then took it to where it stands today, 134 MB on disk and 66 MB of first
load.

### Where the 129 MB actually are

| | Share of the build |
| --- | --- |
| 8 music tracks | ~80 MB |
| `ISS_stationary.glb` | ~49 MB |
| everything else — engine, scenes, globe, 24 satellite models, UI, help | ~10 MB |

The application is ten megabytes. The rest is background music and one model. Two changes
would take the first load to roughly 20-30 MB, and neither needs a new engine:

**The music is out of the build — done.** The import settings had always been right
(streaming, Vorbis, quality 0.35, `preloadAudioData: 0`) but none of that applies on the web,
where Unity hands audio to the Web Audio API and the clip data sits in `.data` regardless.
`MusicManager` held a `List<AudioClip>` in the inspector, so the scene referenced all eight
and all eight shipped.

The tracks now live in `unity/Assets/StreamingAssets/music/` and load through
`UnityWebRequestMultimedia.GetAudioClip`, the same pattern the TLE path uses. File names are
inspector fields on `MusicManager`, not constants. `SatTrak.data.br` fell from **129 MB to
57 MB**; the first load is now about 66 MB and one ~9 MB track streams in behind it. nginx
serves `/StreamingAssets/music/` with a one year immutable cache.

The 320 kbps originals were 179 MB and now live in `art-source/audio/`, outside `Assets/`,
matching what `art-source/models/` does. What ships is VBR ~130 kbps, 70 MB for all eight —
that is the same bitrate the Vorbis q0.35 import was already producing, so nothing audible
changed. Re-encode from the originals if that judgement needs revisiting.

Verified by serving the build locally with brotli headers and watching the request log:
`GET /StreamingAssets/music/Quiet%20Wormhole.mp3` returned 200 and the audio context
resumed.

**The ISS model loads on demand — done, and it saved less than predicted.** The glb now lives
in `unity/Assets/StreamingAssets/models/`, where Unity does not import it, and
`SatelliteModelController` loads it through glTFast the first time the camera comes within
5000 km of the ISS in earth mode. Until then the ISS wears a random generic model. nginx serves
the file gzip compressed from a copy the Dockerfile writes, 14.0 MB on the wire instead of
21.8 MB, revalidated with an ETag rather than cached for a year.

`SatTrak.data.br` fell from 59.7 MB to 42.3 MB, and the first load from about 68 MB to about
51 MB. The 20 MB this section used to promise was wrong: the 49 MB the ISS took was the
*uncompressed* size from the build report, and after Brotli it had only ever been 17 MB of the
download.

**Every satellite model loads on demand now — done.** The other 24 models went the same way:
all 25 glb files live in `StreamingAssets/models/`, and `ModelLibrary` loads each one once
through glTFast, keeps it as a hidden template and hands out clones. A satellite asks for its
model the first time it should be visible, which means earth mode within 2000 km of the
camera; the main menu asks for its six decorative satellites on start, so they appear a second
or two after the menu. `SatTrak.data.br` fell from 42.3 MB to 16.9 MB and the first load from
about 51 MB to about 26 MB.

Moving the last imported glb out of `Assets` would have taken the glTF shader graph out of the
build, and every streamed model would have rendered magenta. Seven texture-free materials in
`Resources/ShaderVariants/`, one per keyword combination the models use, keep the shader and
exactly those variants in. **A new model with a different material setup — alpha blending,
another texture transform — needs its variant added there**, or it renders magenta. Import it
into `Assets` once, copy one of its materials into that folder, clear the textures, delete the
import.

Three things had to be right for this to work, and each is worth knowing before touching it:

- **Shader variants.** glTFast builds materials at runtime from shader graphs, and a build only
  contains the variants something referenced at build time. All 29 ISS materials use the
  keyword-free `glTF-pbrMetallicRoughness` variant, which 158 materials of the editor imported
  models already pull in. A model with alpha, emission or texture transforms would need its
  variants added to a shader variant collection first, or it renders magenta.
- **`UninterruptedDeferAgent`.** glTFast's default spreads a load across frames, and this one
  took about 1800 frames. At the frame rate of earth mode that was twelve minutes. Without
  deferral it takes two to six seconds with one visible hitch.
- **`ConsoleLogger`.** Without a logger glTFast fails silently.

## Open items and known issues

**Localization and text rendering are fixed.** This was two separate faults wearing one
costume, and the visible symptom — a main menu of empty outlines, no text anywhere, not even
the static `Loading...` — belonged to the second one.

*Fault one: the fonts were invisible.* `LeagueSpartan-Regular SDF` and `-Thin SDF` used the
`TextMeshPro/Distance Field` shader, which does not render on the web under Unity 6.6 and URP
17. Nothing was broken in the usual places: the font assets existed, the atlases were static
and populated, the materials resolved, and the shader compiled into the build. A runtime dump
showed every text component correct — content set, font assigned, colour white, alpha 1,
geometry generated with the right bounds — and still nothing on screen. Swapping the material
to `TextMeshPro/Mobile/Distance Field` at runtime made the whole menu appear at once. Both
font assets now use the mobile shader, which is what Unity's own `LiberationSans SDF` already
shipped with. **The tell was that Unity's IMGUI development console rendered text fine while
no TMP text did** — that is the check to repeat if this ever comes back.

The real cause surfaced later, when the text was called blurry: the shaders under
`Assets/TextMesh Pro/Shaders` were the TextMesh Pro 3 essentials from 2022, and TextMesh Pro in
ugui 2 moved the SDF scale from `texcoord1.y` into `texcoord0.w`. The old shaders read a scale
that was no longer there. The full shader drew nothing; the mobile one drew text that was too
heavy and smeared grey along the bottom of every glyph. The shaders now come from the
`TMP Essential Resources` in the ugui package, with the same GUIDs, so every material kept its
reference. **After a Unity or ugui upgrade, re-import the TMP essentials** — the package does not
update copies in `Assets`.

*Fault two: two Addressables operations never finish on the web.* Both
`LocalizationSettings.InitializationOperation` and `LocalizationSettings.SelectedLocaleAsync`
sit at `IsDone == false` forever — measured, not guessed: a 30 second poll of the first and a
15 second poll of the second both timed out while the rest of localization worked normally.
`LocalizationSettings.AvailableLocales.Locales` stays empty for the same reason. So:

- **Never yield on `InitializationOperation`.** It blocks forever. `MenuManager` gates on the
  locales `PreloadOperation` instead, which does complete.
- **Never read `LocalizationSettings.SelectedLocale`.** It is a synchronous property
  (`AsyncOperationUtility.SynchronousLoad`), and on the web `WaitForCompletion` throws
  unconditionally — there is no "already done" short circuit in `AsyncOperationBase`.
- **Never index into `AvailableLocales.Locales`.** It is empty. `ApplyLocale` now matches on
  the locale code and falls back to `Locale.CreateLocale`, which the string database accepts.
- `GetLocalizedStringAsync` works fine. The dropdowns are filled from it; the synchronous
  `GetLocalizedString` is what used to throw and abort `Awake` half way through.

Language switching now works at runtime, verified in a browser: picking German turns the
whole UI German within a second or two.

**Earth mode ran at three frames per second — fixed.** Every one of the 16045 satellites
switched its full 3D model on in earth mode, including the ones on the far side of the planet.
Measured on an M3: 3.4 frames per second with satellites shown, 51 with them hidden. Models are
now only shown within `SatelliteModelController.fullModelDistance`, 400 km by default, and
the simplified shapes take over beyond. Earth mode now runs at 33 frames per second.

**Space mode ran at 13 to 17 frames per second — fixed, it runs at the 60 fps cap.** Measured
with a stopwatch around each part on an M3: a frame took 52 ms, of which about 31 ms went to
drawing 16045 separate sphere objects, 13 ms to the SGP4 job and 8 ms to 32000 per-satellite
`Update` calls. Three changes:

- The satellites are drawn by `SatelliteManager` with `Graphics.RenderMeshInstanced`, first as
  spheres, now as simplified shapes.
- The job recomputes half the satellites per frame, alternating (`propagationPhases`). At 60 fps
  every satellite still moves 30 times a second.
- `SatelliteModelController` and `SatelliteOrbit` have no `Update` any more. The manager
  refreshes 2000 controllers a frame in turn, and an orbit script only runs while its line is
  shown.

A frame now takes 17 ms. One trap for anyone measuring: `Time.realtimeSinceStartupAsDouble` only
advances once per frame on the web, so use `Stopwatch`. And on the web a job runs when it is
scheduled, not when it is completed, so time the `Schedule` call.

**The build files were cached for a year under fixed names — fixed.** nginx sent every
`.br` file with `max-age=31536000, immutable`, but Unity names them `SatTrak.data.br`,
`SatTrak.wasm.br` and so on. After a release a returning browser fetched the new `index.html`
and loader and kept the old engine: the request log showed `data.br` fetched again and
`wasm.br` and `framework.js.br` not at all. Twice in testing that combination hung the page
before the menu. The first fix, content hashed file names, breaks the CI build (see the release
section), so the files keep their names and nginx now sends them with `no-cache`. The browser
asks on every visit and gets a body-less 304 unless the build changed. `BuildWebGL.Run` still
empties the `Build` folder first, which costs nothing and keeps stale files out of the image.

`no-cache` alone did not save anyone who had visited before. Browsers keep the old
`immutable` entries for a year no matter what the server says later, and the first real
deployment of `v0.4.1` showed it: a Safari that had seen an older version loaded the old engine
against the new data and printed *No translation found for 'Key Id …'* on every label, and in a
reproduction the same mix crashed with a stack overflow. Only a new URL gets past such an entry.
`BuildWebGL.Run` now hashes the files in `Build/` and writes the first twelve hex digits into
`index.html` in place of `__BUILD_ID__`, so every build loads `SatTrak.wasm.br?v=…` and friends
from a URL no browser has cached. Reproduced and fixed the same way: load `0.3.0`, switch the
container to the new build on the same port, reload — all four files are fetched again and the
menu is correct. Unity's own IndexedDB cache was never the problem; it already revalidates the
data file and the Addressables bundles.

**Plain HTTP on a LAN address broke the page twice over — fixed.** Everything above was tested
on `localhost`, which browsers treat as a secure context. A real home server is
`http://192.168.x.y`, and there two different things fail:

- *Chrome refuses Brotli without HTTPS.* It does not offer `br` in `Accept-Encoding` on an
  insecure origin and aborts with `ERR_CONTENT_DECODING_FAILED` when it gets it anyway. Safari
  decodes it. The Dockerfile now writes a gzip copy next to every `Build/*.br` file, and nginx
  serves the Brotli file to browsers that ask for `br` and rewrites to the `.br.gz` copy for
  everyone else, with `Vary: Accept-Encoding`. Over HTTP the first load is about 61 MB instead
  of 51.
- *Unity blocks its own requests over HTTP.* `insecureHttpOption` defaulted to *not allowed*,
  which makes every `UnityWebRequest` to an `http://` URL fail with *Insecure connection not
  allowed* — except on `localhost`. That took out the Addressables, so the string tables never
  loaded and every label read *No translation found for 'Key Id …'*, and it would have taken
  out the TLE file, the music and the ISS model too. It is now *always allowed*. The terrain
  services are HTTPS and were never affected.

This, not the stale cache, is almost certainly what the first deployment showed in Safari.
Both are fixed. **Test against a LAN IP, not `localhost`**, before trusting a web build:
`http://<the Mac's LAN address>:8003` in Chrome is enough to see both faults.

**The free fly speed follows the altitude now.** `FreeFlyCamera` moves at a tenth of its
altitude per second, never slower than 100 m/s, and `Shift` multiplies that by ten: 25 km/s at
the 250 km fly-to altitude, 100 m/s near the ground. The old note claimed a cubic acceleration
applied on top; it does not, `_enableSpeedAcceleration` is off in the scene. Like
`ViewModeController.nearEarth`, now 1000 m instead of 1 m, **these numbers are reasoned, not
flown.** Nobody has steered the camera with a keyboard since.

**The search filter dropdown was empty in German.** `SearchPanelController` filled it with the
synchronous `GetLocalizedString` in `Start`, before the German table had loaded. It now uses
`GetLocalizedStringAsync`, like the menu dropdowns.

**Satellite tracking uses real coordinates now — fixed.** `SearchPanelController.TheLoop` and
`ViewModeController.ZoomToPositionSatellite` used to write the satellite's Unity position in
metres as longitude, latitude and height, and the fly-in divided by zero. Both now convert the
position through ECEF into geodetic coordinates, so the local origin really sits at the
satellite. Tracking the ISS was checked in the browser: centred, model loaded, 60 fps.

**Terrain is in, without Cesium and without a key.** The requirement was that every visitor
sees terrain, that nobody needs a token, and that it costs the operator nothing. Cesium ion
fails the last two: its free Community plan wants a token in the page and covers 15 GB of
streaming a month, after which a paid plan is expected. Cesium for Unity on the web would also
have needed cross-origin isolation, which means HTTPS for anyone pulling the container.

What ships instead is `Geo/TerrainTiles` and three helpers, about 670 lines with the shader, fed by two open tile services that
browsers fetch directly — no account, no key, CORS open, nothing proxied through the container:

| | Source | Licence |
| --- | --- | --- |
| Elevation | Mapzen Terrain Tiles on AWS Open Data, Terrarium PNG, `{z}/{x}/{y}` | open, attribution |
| Imagery | EOX Sentinel-2 cloudless 2016, layer `s2cloudless_3857` | CC BY 4.0 |

Use the 2016 layer specifically. EOX's later years are CC BY-NC-SA, which would make the
project non-commercial. Both URLs are inspector fields on `TerrainTiles`. Both services ask
for attribution: a line in the page's top left credits EOX, Mapzen, OpenStreetMap and CelesTrak, and the info
dialog carries the full list of Mapzen's upstream sources. Either service could change its terms
or go away; the globe underneath is still there when that happens, it just stays blurry.

How it works: below 1500 km altitude, `TerrainTiles` picks Web Mercator tiles in a quadtree —
roots at zoom 5 around the camera, split while the camera is closer than 3.5 tile widths, down
to zoom 14 — and drops anything past the horizon. Each tile is a 33x33 grid built in WGS84 ECEF
through `Georeference`, so it lines up with the globe and the satellites, and it is rebuilt when
the origin moves. Skirts hide cracks between levels. Four levels coarser than every wanted tile
a cover tile loads first, so the view is covered at once and sharpens as finer tiles arrive;
coarse stand-ins sink one percent of their width below the finer ones instead of fighting them
for depth. `TerrainTile.shader` multiplies the imagery by the sun's Lambert term, with a depth
offset so terrain at sea level wins over the ellipsoid.

Measured from 40 km over Denver on the M3: 234 tile requests, the screen covered after four
seconds, sharp to the horizon after thirty, 30 frames per second. The city fly-to altitude came
down from 250 km to 40 km because the view now holds up there.

Not done: no water mask away from cities, so sea level is flat imagery; heights below
zero are clamped, so the Dead Sea is flat; and the imagery is 2016.

**The web page is SatTrak's own now.** `unity/Assets/WebGLTemplates/SatTrak` replaces Unity's
default page, selected through `webGLTemplate: PROJECT:SatTrak`. It fills the window, shows a
loading screen in the game's style — thin white corner brackets, amber accent, League Spartan,
a starfield and a glowing horizon — and reports failures on the page instead of in an
`alert`. After loading, a fullscreen and an info button fade in at the top right, and the info
dialog carries controls and data credits. The font is self-hosted as subset WOFF files (SIL
OFL); Google Fonts was left out on purpose, because embedding it is a GDPR problem in Germany.
Unity's own splash screen is off, which Unity 6 allows on every licence. The render resolution
is capped at 2x the CSS pixel size to keep high DPI screens from costing frame rate.

**Globe tessellation** is 256x128 segments, so one segment spans 156 km at the equator. It now
only shows beyond the terrain, which hides it below 1500 km. Adjustable on `EarthGlobe`.

**The missing lighting settings asset is gone.** `GameScene` pointed at GUID
`8bdf27f6e3fbb4f2f9f891fbf3dbf399`, which does not exist; it is now `{fileID: 0}`, matching
`MainMenu` and matching what Unity was already doing in practice.

**`Shader.Find("Standard")`** in `SatelliteModelController` now asks for
`Universal Render Pipeline/Lit`. It was an unreachable fallback rather than a live bug, since
`globalSpaceMaterial` is assigned in `GameScene`, but it would have rendered magenta the day
that changed. `Shader.Find("Sprites/Default")` in `SatelliteOrbit` is fine — that shader is in
the Always Included list.

**The `SphereCollider` flood is gone.** `GameObject.CreatePrimitive` always adds a collider, and
engine stripping had removed the class, so the console printed *Can't add component because
class 'SphereCollider' doesn't exist!* 16000 times per start. `Primitives` builds sphere and quad
meshes itself and adds only a filter and a renderer.

**Music and models carry the release version in their URL.** `MusicManager` and `ModelLibrary`
append `?v=<version>`, so the year long `immutable` cache nginx sends for both starts over with
every release.

**CelesTrak throttling** is easy to trip. It answers with HTTP 200 and a plain text notice
rather than an error, and polling in a loop earns an HTTP 403 for a while. Both the runtime
and the update script reject anything that is not three-line TLE format, so this degrades
into "keep the previous data" rather than breaking, but do not poll it.

## Conventions used here

- Small commits, one line, English, imperative, no co-author trailers.
- No explanatory comments in project code. `ThirdParty/SGP` is vendored and left alone.
- Anything that belongs in the inspector stays in the inspector. Do not set values at
  runtime that could have been serialized — that is why the fly-to altitude and the TLE URLs
  became fields rather than constants.
- Verify Unity changes headlessly before committing. `-accept-apiupdate` matters: without it
  the API updater does not run in batch mode and you get compile errors that are not real.

  ```bash
  /Applications/Unity/Hub/Editor/6000.6.7f1/Unity.app/Contents/MacOS/Unity \
    -batchmode -quit -nographics -accept-apiupdate -buildTarget WebGL \
    -projectPath unity -logFile /tmp/unity.log
  ```

  Exit code 0 and no `error CS` lines in the log.
