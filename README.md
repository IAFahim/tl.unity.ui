# Tl Unity UI

UI Toolkit screens driven by [Tl](https://github.com/IAFahim/tl) timelines and Unity ECS. Built for Unity 7 (`7000.0.0a22` or newer).

For ordinary GameObjects, [bind a UI Toolkit screen to Tl Director](docs/DIRECTOR.md). Install `com.tl.ui` with Tl playback to apply clips directly to named elements on the panel. Use the ECS setup below for screens driven by data from Burst systems.

You make the screen the usual UI Toolkit way, with UXML, USS and UI Builder. Then three things drive it:

- **Timelines move the screen.** Show, hide, add a class, animate a value or type out text, all from clips in Unity's Timeline window.
- **Game data shows on screen.** A Burst system writes a plain ECS struct, and UI Toolkit bindings display it. Nothing is allocated per frame.
- **Input goes back to the game.** Clicks, slider changes and hotkeys become small integer codes that your Burst systems read.

Game code never calls the UI and never holds a reference to it. Game code writes data and codes, and the UI reads them.

## Designers: start here (no code)

**Visual guide, with a picture of every step and day-to-day recipes: [docs/DESIGNER-GUIDE.md](docs/DESIGNER-GUIDE.md).**

![Where things are in the Unity Editor](docs/images/editor-map.svg)

### 1. Make your first screen

1. Save your scene.
2. In the **Hierarchy** (the list of objects, top left), right-click on empty space and pick **Tl UI > Screen**.
3. Choose a folder inside **Assets** and click **Create Screen**.
4. Press **Play** (top middle). A blue **Hello** fades in and slides up.

![Step 1: make a screen](docs/images/step-1-create-screen.svg)

That's the whole loop. The rest of this section shows where that motion lives and how to change it.

### 2. Find the motion: the Timeline window

When you made the screen, the **Timeline** window opened at the bottom and **Screen** was selected. Screen's Inspector starts with an **Edit** bar:
- **Layout** opens the screen in UI Builder.
- **Timeline** opens its timeline in the Timeline window, ready to scrub, with element names in the Inspector.
- **Other timelines** opens the screen's other timelines, or makes a new one.

In Unity, right after **Tl UI > Screen**:

![The real Unity Editor right after Tl UI > Screen](docs/images/unity-new-screen.png)

Come back any time with the same button. The Timeline window stays on the screen's timeline (a padlock at its top right) while you click other things; click the padlock to let it follow your selection again. Double-clicking a `.playable` in the Project window also works, and right-clicking **Screen** in the Hierarchy offers **Tl UI > Edit Timeline** and **Edit Layout**.

Each row in the Timeline is a **track**, and each block on a track is a **clip**. A clip changes something on the screen from where it starts until where it ends. The starter has two clips:
- **Fade hello**
- **Move hello Y**

Drag the white playhead (the vertical line) left and right. The Game view shows the screen at that moment, without pressing Play.

![Step 3: animate it in the Timeline window](docs/images/step-3-timeline.svg)

### 3. Read a clip: the Inspector

Click **Fade hello**. The **Inspector** (right side) shows, under **Tl Clip**:

![Step 4: tell the clip what to change](docs/images/step-4-inspector.svg)

| Field | What it means | Fade hello |
|---|---|---|
| **Target** | which element on the screen changes. Pick it from the list; it shows every element you gave a **Name** in UI Builder | hello |
| **Property** | what changes: Opacity, Move X, Move Y, Scale, Rotate, Width Percent, Height Percent, Reveal (typing) or Value (sliders, bars). The grey box under it says what the numbers mean | Opacity |
| **Preset** | a ready-made animation: Fade in, Slide in from the left, Pop in, Shake, Blink, Type out the text… It fills in every field here and the clip's length. No typing | |
| **From** | the value when the clip starts | 0 (invisible) |
| **To** | the value when the clip ends | 1 (as designed) |
| **Ease** | the shape of the change, from From at the left to To at the right | fast, then slow |
| **Hold** | ticked: keep To after the clip ends. Unticked: go back to how the UXML looks | ticked |

In Unity, the Preset list:

![The Preset list on an Animate clip](docs/images/unity-preset-menu.png)

Try it: pick **Preset > Attention > Shake**, then drag the playhead. Or drag the word **To** left until it reads 0.3: Hello only gets faint. If From and To are the same, or the clip would play backwards, the Inspector says so.

Change **timing** by dragging the clip left or right, or by dragging its right edge to make it longer or shorter.

### 4. Add a block

1. In the Timeline window, click **+** (top left of the track list) and open **UI**. Every block is there:

| Block | What it does while the clip is on |
|---|---|
| **Show** | shows the target, even if the UXML hides it |
| **Hide** | hides the target. **Keep Space** hides it but leaves its gap |
| **Enable** / **Disable** | makes a button or field usable, or greys it out |
| **Add Class** / **Remove Class** | adds or removes a USS class, so your stylesheet decides the look (glow, red, bigger) |
| **Attach** | puts a small UXML template inside the target, like a badge |
| **Animate** | moves one property from From to To (see the table above) |
| **Text** | swaps the target's text for another text |
| **Signal** | fires once at the clip's start: play a sound, start another timeline, tell the game |
| **Focus** | moves keyboard and gamepad focus to the target |

2. Right-click the new track and pick **Add Tl Clip**.
3. Click the clip and pick its **Target** in the Inspector. The clip renames itself, for example **Hide title** or **Move title Y**. On an Animate clip, pick a **Preset** next.

Class, Text and Template fields are lists too. Choose **New class name…** or **New text…** at the bottom to add one without leaving the Inspector.

### 5. Add your own element

1. Click **Layout** on the Screen's Edit bar. UI Builder opens.
2. Drag a **Label**, **Button** or any element onto the screen, and type a **Name** for it in UI Builder's Inspector (for example `title`).
3. Save. The name now shows in every clip's **Target** list.

![Step 2: design the screen in UI Builder](docs/images/step-2-ui-builder.svg)

Names are stored on the linked **Screen Timelines** object (**Tl UI Timelines > Target Names**) and baked into ECS as fixed strings. A target name can use up to 61 UTF-8 bytes.

### 6. Cards, inventory, drag and drop

Import the samples from **Window > Package Manager > Tl Unity UI > Samples**. After importing one, build it from the menu bar, for example **Tl UI > Samples > Build Cards**, then open its scene and press Play.

| Cards, rendered by Unity | Dragging a card onto the table | Inventory: equipping the Sword |
|---|---|---|
| ![Cards](docs/images/cards.png) | ![Dragging a card](docs/images/cards-drag.png) | ![Inventory drag](docs/images/inventory-drag.png) |

**Cards** is a card table:
- Hover a card and it lifts.
- Drag it onto the green table to play it. That spends energy and adds score.
- Drag it back to take it back, or drop it on another card in your hand to reorder.
- **Draw** and **End turn** are buttons.
- Try playing a card you can't afford: the energy box shakes.

| To change | Open | Change |
|---|---|---|
| which cards, their cost, power and colour | `Card Set.asset` | the Cards list (Inspector) |
| how cards look, lift and tilt | `Cards.uss` | `.card`, `.hand TemplateContainer:hover .card`, `.tl-drag-ghost .card` |
| the shake when energy runs out | `Cards Not Enough Energy.playable` | Move energy X: From, To, Ease, length |
| the "Your turn" banner | `Cards New Turn.playable` | Show banner, Scale banner, Fade banner |
| the intro | `Cards Intro.playable` | Fade title, Move hand Y, … |
| hand size, energy per turn, shuffle | **UI Sequence** object in `Cards Objects` | the **Cards** component |

**Inventory** is a bag:
- Click to use an item.
- Drag an item onto another slot to swap them.
- Drag a bag item onto **Equipment** (Weapon, Armor, Ring) to equip it, and drag it back to unequip.
- Click a shop row to buy. Enemies carry nameplates.

![Step 5: buttons, lists and drag and drop](docs/images/step-5-panel.svg)

How dragging works:
- Cross-list drops need a VisualElement container. ListView supports reordering within its own list.
- **Drag Code**: what to send when a row is dropped on another row of the same list, to swap or reorder.
- **Drop Code**: what to send when a row from another list lands on this one, like hand → table or bag → equipment.
- While you drag, a copy of the row follows the pointer. Style it in USS:
  - `tl-drag-ghost`: the copy;
  - `tl-dragging`: the row it came from;
  - `tl-drop-target`: where it would land.
- The game rules (energy, stacking, swapping) live in a small Burst system. A designer changes numbers and looks in the files in the table, not code.

### 7. Nothing moves? Check these

- **The clip's Target says "(no name: pick one)".** Pick a name.
- **The Inspector shows "Target Id" and a blue note instead of names.** Click the button under the note: **Open Screen Timelines**, or **Add this timeline to Screen Timelines**.
- **From and To are equal.** The Inspector says so under Property. Pick a **Preset**.
- **The clip plays backwards.** Its Ease curve goes downhill; the Inspector says so. Pick **Preset > Make Ease go uphill**.
- **The clip is outside the timeline's play range,** or the track is muted (the speaker icon on the track).
- **Add Class: the class has no style in your USS.** The class is added, but nothing changes how it looks.
- **Unity is older than 7000.0.0a22.** This version needs Unity 7 (`7000.0.0a22` or newer), the oldest editor `com.tl.unity` accepts.

## Optional UI packages

| Folder | Package | What it is |
|---|---|---|
| [`com.tl.ui`](com.tl.ui/) | Tl UI | Engine-free UI clips and rules. It also builds as a plain .NET project. |
| [`com.tl.unity.ui`](com.tl.unity.ui/) | Tl Unity UI | The Unity side: UI Toolkit, ECS, input, samples and tests. |

Both Unity packages use [Tl playback](https://github.com/IAFahim/tl/tree/main/unity/com.tl.unity/). The optional [Stats](https://github.com/IAFahim/tl/tree/main/demos/shared/Stats/) and [Inventory](https://github.com/IAFahim/tl/tree/main/demos/shared/Inventory/) packs enable the ready-made views for player stats and bags.

## Install

Add these three lines to `dependencies` in your project's `Packages/manifest.json`:

```json
"com.tl.unity": "https://github.com/IAFahim/tl.git?path=/unity/com.tl.unity#ff26e6f89f879415d17ca84bdc33b991b2818621",
"com.tl.ui": "https://github.com/IAFahim/tl.unity.ui.git?path=/com.tl.ui#main",
"com.tl.unity.ui": "https://github.com/IAFahim/tl.unity.ui.git?path=/com.tl.unity.ui#main"
```

List all three dependencies explicitly. To pin a version, give both UI packages the same UI commit, and `com.tl.unity` the tl commit that UI commit holds in `external/tl-kinds`. The package version does not identify the tl commit.

To see the enemies in the **Inventory** sample, use a URP project and also add `"com.unity.entities.graphics": "7.0.0"`. `com.tl.unity` does not install it.

## Try it in five minutes

1. Add the three lines above to an empty Unity 7 (`7000.0.0a22` or newer) project. The first time it loads, Tl writes one small menu file per UI block into `Assets/Tl Generated/Editor` and recompiles once.
2. Open **Window > Package Manager**, select **Tl Unity UI**, open **Samples** and import **Hud**.
3. Run **Tl UI > Samples > Build Hud** from the menu bar. This creates `Hud.unity`, its timelines and its Panel Settings in the imported sample folder.
4. Open `Hud.unity` and press Play.

You should see the following:
- Health drains, and **Heal** heals through an ECS system.
- **Flash** plays a timeline.
- The bar eases to the new health, and the ring follows it.
- Below 30% health, a banner pulses.

The other samples work the same way:

| Sample | Shows |
|---|---|
| **Basics** | every timeline clip on one screen |
| **Hud** | ECS data on screen, buttons that reach game systems |
| **Inventory** | a bag from an ECS buffer (click to use, drag to swap, drag onto Equipment to equip), a shop list, tooltips, and nameplates that follow enemies |
| **Cards** | a hand and a table: drag to play, drag back, reorder, energy and score in Burst, timelines for the shake and the banner |
| **Menu** | two screens that swap with no screen code, settings that write ECS, Escape to go back, and a pause hotkey |

## Make your own screen

Five files and two GameObjects. This exact example is built and tested in a fresh project.

**1. The data.** An unmanaged struct the screen shows, and the rules the game reads. `PlayerHud.cs`:

```csharp
using Unity.Entities;
using Unity.Properties;

[GeneratePropertyBag]
public struct PlayerHud : IComponentData
{
    public float Health;
    public int Coins;
}

public struct PlayerHudRules : IComponentData
{
    public int HealCode;
    public float HealAmount;
}
```

**2. The view.** One line connects the struct to UI Toolkit data binding. `PlayerHudView.cs`:

```csharp
using TlUi;

public sealed class PlayerHudView : TlUiData<PlayerHud>
{
}
```

**3. The authoring.** It bakes both structs, and a designer sets the numbers in the Inspector. `PlayerHudAuthoring.cs`:

```csharp
using Unity.Entities;
using UnityEngine;

public sealed class PlayerHudAuthoring : MonoBehaviour
{
    public float StartHealth = 100f;
    public int HealCode = 1;
    public float HealAmount = 30f;

    sealed class Baker : Baker<PlayerHudAuthoring>
    {
        public override void Bake(PlayerHudAuthoring authoring)
        {
            var entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new PlayerHud { Health = authoring.StartHealth });
            AddComponent(entity, new PlayerHudRules { HealCode = authoring.HealCode, HealAmount = authoring.HealAmount });
        }
    }
}
```

**4. The game.** A Burst system reads the codes the UI sent and writes the struct back. `PlayerHudSystem.cs`:

```csharp
using TlUi;
using Unity.Burst;
using Unity.Entities;

[BurstCompile]
public partial struct PlayerHudSystem : ISystem
{
    [BurstCompile]
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<PlayerHud>();
        state.RequireForUpdate<PlayerHudRules>();
    }

    [BurstCompile]
    public void OnUpdate(ref SystemState state)
    {
        var rules = SystemAPI.GetSingleton<PlayerHudRules>();
        var hud = SystemAPI.GetSingleton<PlayerHud>();
        foreach (var inbox in SystemAPI.Query<DynamicBuffer<UiCommandInbox>>())
        {
            for (var command = 0; command < inbox.Length; command++)
                if (inbox[command].Code == rules.HealCode)
                    hud.Health += rules.HealAmount;
            inbox.Clear();
        }
        SystemAPI.SetSingleton(hud);
    }
}
```

**5. The screen.** Bind the label to a field, and give the button the heal code. `PlayerHud.uxml`:

```xml
<ui:UXML xmlns:ui="UnityEngine.UIElements" xmlns:tl="TlUi">
    <ui:Label name="health">
        <Bindings>
            <ui:DataBinding property="text" data-source-path="Health" binding-mode="ToTarget" source-to-ui-converters="tl-integer" />
        </Bindings>
    </ui:Label>
    <ui:Button name="heal" text="Heal">
        <tl:TlSend code="1" />
    </ui:Button>
</ui:UXML>
```

**6. The scene.**
- **In a SubScene**, add a GameObject with **Tl UI Timelines** and **Player Hud Authoring**. Tl UI Timelines adds a Playable Director, and its Playable can stay empty until you have a timeline. This object gets the `UiCommandInbox`.
- **In the main scene**, add a GameObject with a **Panel Renderer** (your Panel Settings, and `PlayerHud.uxml`), **Player Hud View** and **Tl UI Panel**. On Tl UI Panel, set **Panel** to the Panel Renderer and **Data Source** to the view.

Press Play: the label shows 100, and each click on **Heal** adds 30.

To animate the screen, give elements a Name in UI Builder and pick that name on UI clips in the Timeline window (Designers: start here, above).

## Where to read next

- [`com.tl.unity.ui/README.md`](com.tl.unity.ui/README.md): every clip, component, binding, converter, list and limit.
- [`docs/LEGO-BLOCKS.md`](docs/LEGO-BLOCKS.md): every need, and which block covers it. Where UI Toolkit already covers a need, Tl UI adds nothing.

## Status

Historical results for the separate UI release `0.3.0-preview.6` before integration:
- 0 compile errors and 0 warnings from these packages; Tl writes all 11 **+** menu entries itself.
- 10 EditMode tests (`10/10` on both `file:` and `#main` Git-URL installs):
  - every block in the **+** menu;
  - naming clips, Animate included, and renaming on a property change;
  - Commands and Lists picking their element by name;
  - new names skipping Ids already used by number;
  - a slot picked from a dropdown reaching the clip;
  - scrubbing: hide and restore, the playhead exactly at the end, and the starter's fade and move;
  - the element named hello hiding in Play mode;
  - the Timeline button: finding and opening a closed Screen Timelines, element names on a timeline from Also Plays, and New timeline… becoming slot 1 in Also Plays (not Play On Awake);
  - a Commands or Signals row suggesting a timeline name (`play clicked`, `Signal 3`);
  - Animate presets: what each writes, the clip's new length and name, and Tl's downhill starting Ease being caught;
  - a Timeline field on a row that does not play a timeline showing as not used.
- 21 package PlayMode tests (`21/21` on fresh `#main` Git URL) plus the Basics, Hud, Inventory, Cards and Menu sample tests: `26/26` on `file:` (two passes). Basics, Hud, Inventory and Menu measure `0 B` of managed allocation per frame once warm.
- 15 .NET tests (`15/15`, 0 warnings).
- Windows x64 CoreCLR player runs all five samples headless and passes `34/34` checks on 3 consecutive runs, including names resolving from ECS, a card dragged onto the table, and `0 B` in UI Toolkit's panel update over 240 ticks while Hud data changes every frame.
- Linux CoreCLR and IL2CPP players (`34/34`, 3 and 2 runs, at `0.3.0-preview.4`) and windowed Editor checks (`0.3.0-preview.5`) were verified earlier; screenshots in `docs/` are from `0.3.0-preview.3`.

Outstanding checks from `0.3.0-preview.6`:
- Windows IL2CPP player build and re-running the Linux players on `0.3.0-preview.6`;
- other platforms;
- in a windowed Editor: double-clicking a `.playable`, the Hierarchy right-click items, **New timeline…** typed in its popup, and interactive clicks on `0.3.0-preview.6` (each is covered by EditMode tests of what it does);
- newer Unity alphas.
- since the run above: Animate **Value** on whole-number controls ([original issue 5](https://github.com/IAFahim/tl.unity.ui/issues/5)) and its PlayMode test `AnimateValueMovesWholeNumberControlsAndGivesBackTheirAuthoredValue` have not been compiled or run in Unity yet.

## Develop

```bash
git clone --recurse-submodules https://github.com/IAFahim/tl.unity.ui.git
cd tl.unity.ui
```

```bash
dotnet test com.tl.ui/Tests~/Tl.Ui.Tests
```

Use `file:` paths for both UI packages and playback in `external/tl-kinds/unity/com.tl.unity` after cloning with submodules. Run `bash eng/unity/test-com-tl-unity.sh` from the UI root with UNITY pointing to the editor. Set `TL_UNITY_PACKS=ui` for Stats and Inventory from `demos/shared`. Set `TL_UNITY_PACKS=1` to include the Motion submodule in the full test run. Use `git submodule update --init --recursive` to populate the pinned sources. The Force demo ships in `com.tl.unity` as a sample.

The EditMode tests need tl at or after the merge of [pull request 822](https://github.com/IAFahim/tl/pull/822) in `external/tl-kinds`. With an older tl, `SceneJsonKeepsTheScreensNumberedNamesAndPanelBindings` fails, because that tl does not check for a leftover `export.ui.json`.

## License

MIT
