# Tl Unity UI: rules for every contributor

## What this is

Two UPM packages that let a Unity 7 game drive UI Toolkit screens from Tl timelines and ECS data, with no per-frame allocation.

- **Who uses it.** Designers build screens in UXML, USS and UI Builder, and timelines in the Timeline window. Programmers write unmanaged ECS structs and Burst systems.
- **How data moves.**
  - Time: Tl UI clips on a timeline write two Tl columns, `UiSwitches` (bit masks per Id) and `UiChannels` (16 slots, each a target, a property and a float). The panel applies only what changed.
  - Game to UI: an unmanaged singleton is shown through UI Toolkit data binding (`TlUiData<T>`), and Burst systems raise `UiSignal` codes.
  - UI to game: clicks, values, text and hotkeys become integer codes in the `UiCommandInbox` and `UiTextInbox` buffers, or timeline requests. Game code never references the UI.

| Layer | Package | Job | Input | Output |
|---|---|---|---|---|
| Rules | [`com.tl.ui`](com.tl.ui/) | what each clip writes and how clips combine; engine-free, builds as .NET | clip data, ticks | `UiSwitches`, `UiChannels`, a look per target |
| Host | [`com.tl.unity.ui`](com.tl.unity.ui/) | applies looks to UI Toolkit, binds ECS data, sends input back | Tl columns, ECS singletons and buffers, UI Toolkit events | element styles and classes, inbox buffers, timeline requests |

Use [playback](https://github.com/IAFahim/tl/tree/main/unity/com.tl.unity/) from external/tl-kinds.

## Start here

- Before any work, pull IAFahim/unity-cli-skill and read `skills/unity-cli-field-notes/SKILL.md`. Before you finish, push what you learned back to its `main`.
- Use only the newest Unity 7 editor (`unity install 7 --yes --accept-eula`).
- Direct pushes to `main` are authorized: `git pull --rebase origin main`, then `git push origin HEAD:main`, never `--force`. Ask the owner before you create or move tags, or change visibility.
- Never hand-edit Unity-serialized files (`.asset`, `.unity`, `.prefab`, `.meta`). Create them through Unity.
- ECS code is `ISystem`, Burst and unmanaged data only.
- Designers wire references in the Inspector, never by name or path at runtime.
- No code comments. Zero compiler warnings from these packages.
- Keep one flat folder per assembly at each package root (`com.tl.ui/` and `com.tl.unity.ui/`), named identically to its `.asmdef` `"name"`. Keep `.csproj` and `Directory.Build.props` files outside UPM packages (`src/Tl.Ui/Tl.Ui.csproj`, repo-root `Directory.Build.props`), keep `Tests~/` and `Samples~/`, gate optional integrations with `versionDefines`+`defineConstraints`, and keep test assemblies `autoReferenced: false` with `UNITY_INCLUDE_TESTS`.
- Every documented example is built and run in Unity before it is published.

## Gates

```bash
git clone --recurse-submodules https://github.com/IAFahim/tl.unity.ui.git
cd tl.unity.ui
```

```bash
dotnet test com.tl.ui/Tests~/Tl.Ui.Tests
```

Then, in a fresh Unity 7 project:
1. Add the packages with `file:` paths and `"testables": ["com.tl.unity.ui"]`. Unity hides warnings for Git-URL packages, so only a `file:` install shows them.
2. Compile, and check `error CS` and own warnings are 0.
3. Run EditMode tests (17: the Timeline menu, the target action, the Id guard for new names, scrub preview, the designer flow in Play mode, and the designer helpers), then PlayMode tests (42 package tests plus 3 with both Stats and Inventory installed). Run PlayMode twice with the samples imported; the allocation checks must read 0 B both times.
4. Import a sample, run its **Tl UI > Samples > Build** item, and run its test.
5. Before a tag, install the exact commit by Git URL and run the PlayMode tests again.

## Studio demo media

The ten image URLs in [studio-demos.json](com.tl.unity.ui/studio-demos.json) use the [media release in IAFahim/tl.unity.ui](https://github.com/IAFahim/tl.unity.ui/releases/tag/media). Keep that repository, release and its asset URLs publicly accessible. Studio downloads the images from there when it displays the demos.
