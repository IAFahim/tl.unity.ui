# Drive a UI Toolkit panel with Tl Director

For ordinary GameObjects install `com.tl.unity` and `com.tl.ui` together. Use a TL revision with the director tick-end API, such as `cac19547`. The `Tl.Ui.Director` assembly lives in `com.tl.ui/Tl.Ui.Director`. Its Unity files are excluded from the .NET rules project.

Install the packages from this repository and TL using local paths or Git package paths `/com.tl.ui` and `/unity/com.tl.unity` respectively. In a project with only the two packages, TL discovers the UI tracks through the menu declaration in the UI rules assembly. Wait for Unity to generate the Timeline menu scripts under `Assets/Tl Generated/Editor/TlMenus` and finish the second compilation before opening the Timeline **+** menu.

1. Give the controls stable names in UI Builder. Create a scene GameObject with **Panel Renderer** and set **Panel Settings** and **Visual Tree Asset**. Add **Tl UI > Tl UI Screen**.
2. Fill **Target Names** in the order stored in your UI clips. A clip with Target Id 1 addresses the name at index 1. The 64 Ids are local to a screen. Repeated names affect every match and Focus takes the first. Call `ResolveTargets()` after adding named elements dynamically.
3. Fill **Class Slots** and **Template Slots** at the class and template numbers stored on your clips, up to eight each. Fill **Text Slots** for Text. Give Focus a focusable control. Hook **On Signal** to a method accepting a dynamic integer to receive the code.
4. Add a **Playable Director** and a **Tl Director** on your timeline GameObject. Assign a Timeline asset, add Tl UI tracks and clips, and leave the target on **Track Binding**. Use separate tracks for windows that overlap. Use literal clip values.
5. Select the screen and choose the **Playable Director** in **Timeline source**. Click **Bind** next to each track for that actor. The Inspector adds only the required receivers. The binding is saved on the Playable Director. Another screen can receive other tracks on the same timeline even when both screens have the same target names. Rebind through this Inspector before replay, or call `TlDirector.Bind` to refresh live bindings after changing the track destination.
6. In the Timeline opened from that director, right-click a targeted clip and choose **Tl UI Screen Target…**. Pick the numbered name from its bound actor. Multi-select clips that share one screen to assign them together. Signal uses a code instead.
7. Save the scene, select the director and play. For each panel, give one active director ownership of its animated controls. Stop releases those controls and restores the authored classes, enabled state, text, values and inline styles. Disabling a receiver releases its screen's current presentation. A later tick applies the active windows.

## Playback and host boundaries

Tl schedules every sample, including ticks crossed by a forward seek. The screen combines these samples once at the end of each director tick using the existing switches, sixteen channels and look rules. Hide wins over Show, Disable over Enable and Remove Class over Add Class. Animate with Hold writes the endpoint on the last active tick and retains it during the following gap. Signal and Focus fire on forward starts in Play Mode. Initial positioning partway into a timeline and backward reconstruction suppress old commands. Stop and replay start a new run. The Director path applies UI Toolkit state directly. It does not need a World, SubScene or baker.

Install `com.tl.unity.ui` as well for the ECS screen host, SubScene timeline baking, ECS singleton or buffer bindings, inboxes, hotkeys, list commands, timeline slot reactions and the ECS sample scenes. The direct screen and the ECS panel use the same UI Toolkit style writer. Choose one host for each panel.

The **Tl UI > Samples > Build Basics** and other sample menus and the **Tl UI > Screen** wizard belong to the ECS package. The builders create ECS timeline hosts and SubScenes. In the ordinary GameObject setup use the Timeline **+** menu and the **Tl UI Screen** Inspector.

## Check playback

In batch mode use three Editor launches on a new host. First launch with `-batchmode -nographics -quit -projectPath "$project" -executeMethod Tl.Unity.Editor.TlMenuStubFiles.Sync` to generate the scripts. Open the same project with `-batchmode -nographics -quit -projectPath "$project"` to compile the menu assembly. Then start the tests in the same project. The mixed-host runner `eng/unity/test-com-tl-unity.sh` does both preparation steps before Edit Mode.

Add `com.tl.ui` to `testables`. Run Edit Mode assembly `Tl.Ui.Director.Editor.Tests` and Play Mode assembly `Tl.Ui.Director.Tests`. Run `dotnet test com.tl.ui/Tests~/Tl.Ui.Tests` from a checkout with its TL source dependency. Set `TL_UI_VECTOR` for .NET and `TL_UI_DIRECTOR_VECTOR` for Unity to separate absolute JSON paths. The portable fixture bakes the UI tracks and reads the resulting columns and events. The Play Mode fixture reads styles, text, classes, template visibility, focus and signal callbacks from two seconds of director playback. Compare all 120 frames by tick with a tolerance of 0.001 for opacity and exact matches for every other field.

## Run the mixed package suite

From a checkout with recursive submodules, set `UNITY` to the Editor executable. Set `TL_UNITY_PACKS=1` for Motion and the two shared UI demos. The pinned TL package includes two Editor tests for Studio JSON export. To run those tests, set `TL_UNITY_STUDIO` to the local folder containing the Studio Authoring package manifest and its Editor assembly. The standalone UI host works without Studio.

```bash
export TL_UNITY_STUDIO="/path/to/Studio/Packages/com.iafahim.studio.editor"
TL_UNITY_UI=1 TL_UNITY_PACKS=1 bash eng/unity/test-com-tl-unity.sh EditMode PlayMode
```

### Report coverage by host

The package runner installs Entities. The main Edit Mode report keeps the original counts and prints each deferred test with its exact name and reason. Full coverage requires a separate passing report for each gap.

| Test method | Required host |
|---|---|
| `StudioWritesSelectedHierarchyTimelines` | Studio Authoring installed in a GameObject project without Entities |
| `ProjectRateScratchReimportsAndRebakesAnExistingPlayable` | An empty disposable project with `-tlRateScratch`, no existing TL settings or Timeline assets |
| `RecordsByteIdenticalPicturesAcrossTwoRunsWithGraphics` | A real graphics device and render pipeline. Use `TL_UNITY_GRAPHICS=1` for the dedicated graphics run |
| `TimelineMenuAndStudioWritePortableClipsAndMarkers` | Studio Authoring installed. The runner requires this test to pass when `TL_UNITY_STUDIO` is set |

The checker matches the full NUnit name and exact skip message. Other skips, failures and inconclusive results fail validation. Keep the separate reports alongside the main XML. A failed companion run cannot establish coverage.
