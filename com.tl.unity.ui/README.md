# Tl Unity UI

UI Toolkit for Tl timelines and Unity ECS. Designers make a UI Toolkit screen as usual (UXML, USS, UI Builder) and drive it from three places:

- **Time**: UI clips on a Tl timeline (Show, Hide, Enable, Disable, Add Class, Remove Class, Attach, Animate, Text, Signal, Focus).
- **Game data**: an unmanaged ECS singleton, written from Burst, shown through UI Toolkit data binding.
- **Player input**: clicks, value changes and hotkeys that play UI timelines or send codes to game systems.

The clips and their rules are engine-free and live in `com.tl.ui`; this package is the Unity side. Once warm, its per-frame code allocates nothing.

## Install

This package and `com.tl.ui` come from [tl.unity.ui](https://github.com/IAFahim/tl.unity.ui). Playback, `com.tl.unity`, comes from [tl](https://github.com/IAFahim/tl). Add all three to `dependencies` in `Packages/manifest.json`:

```json
"com.tl.unity": "https://github.com/IAFahim/tl.git?path=/unity/com.tl.unity#ff26e6f89f879415d17ca84bdc33b991b2818621",
"com.tl.ui": "https://github.com/IAFahim/tl.unity.ui.git?path=/com.tl.ui#main",
"com.tl.unity.ui": "https://github.com/IAFahim/tl.unity.ui.git?path=/com.tl.unity.ui#main"
```

To see the enemies in the **Inventory** sample, use a URP project and also add `"com.unity.entities.graphics": "7.0.0"`. `com.tl.unity` does not install it.

Use `file:` paths for both UI packages and playback in `external/tl-kinds/unity/com.tl.unity` after cloning with submodules. Run `bash eng/unity/test-com-tl-unity.sh` from the UI root with UNITY pointing to the editor. Set `TL_UNITY_PACKS=ui` for Stats and Inventory from `demos/shared`. Set `TL_UNITY_PACKS=1` to include the Motion submodule in the full test run. Use `git submodule update --init --recursive` to populate the pinned sources. The Force demo ships in `com.tl.unity` as a sample.

## Set up a screen

**GameObject > Tl UI > Screen** (or right-click in the Hierarchy) does all four steps below. Save the scene, choose an asset folder and click **Create Screen**. Undo removes the scene objects. The five files stay in the selected folder. **Show generated folder** in the Screen Inspector reveals them.
- a starter screen with a Hello label, and a starter timeline whose **Fade hello** and **Move hello Y** clips play on Play;
- `hello` as the first target name;
- the timelines SubScene opened for editing, with its director bound in the Timeline window so scrubbing previews right away.

To build it by hand:

1. **The timeline object.** In a SubScene, make a GameObject with a **Playable Director** and add **Tl UI Timelines**. Its Playable is timeline slot 0; its **Also Plays** list holds slots 1 and up, which buttons can play.
2. **The screen.** In the main scene, make a GameObject with a **Panel Renderer** (Unity 7's UI Toolkit component; UI Document is Legacy) holding your Panel Settings and UXML, and add **Tl UI Panel**. Assign the SubScene from step 1 to **Screen Timelines**.
3. **Targets.** Clips target elements by **name**. Click a UI clip and pick its **Target** in the Inspector, or right-click clips in the Timeline window and pick **Tl UI Target…**: both list the element names in your screens' UXML. The name is added to **Tl UI Timelines > Target Names**, and the clip stores its position there.
   - Names are baked into ECS as `FixedString64Bytes` (`UiTargetName` on the timeline object). The name of an element used as a target can use up to 61 UTF-8 bytes.
   - To target by type or class instead, or from code, give an element an Id (0 to 63) another way: a **Target** component in UXML or UI Builder (see below), or a row in Tl UI Panel's **Targets** table with a selector. `#name` is one element, `.class` every element with that class, `Button` every button, and words combine (`.shop-card Button`).
   - A new name takes the first Id that nothing on the linked screens uses by number: no Targets, Lists or Commands row, no UXML `TlTarget`, and no clip without a name. The positions it skips stay empty. Picking an existing name whose Id is also used by number logs a warning.
4. **Clips.** In the Timeline window, click **+**, pick a block under **UI** (Show, Hide, and so on), right-click the new track, and pick **Add Tl Clip**.

**Preview while scrubbing.** With the director bound in the Timeline window, dragging the playhead previews the panels linked to its Screen Timelines. Tl bakes the director and runs its real systems once per edit, recording the UI state for every tick, so scrubbing is a lookup and matches Play mode. Signals, focus and commands do not fire in preview. When preview ends, every element is back to what the UXML says.

## Blocks

| Clip | While it is on |
|---|---|
| Show | the targets are visible (`display: flex`) |
| Hide | the targets are hidden; **Keep Space** makes them invisible in place instead |
| Enable / Disable | the targets can or cannot be used |
| Add Class / Remove Class | a USS class from the **Class Slots** list is added or removed; USS transitions animate the change |
| Attach | a UXML template from **Template Slots** is shown inside the targets (created once, then shown and hidden) |
| Animate | the target's **Property** goes **From** → **To**, shaped by **Ease** (a 0 to 1 curve): Opacity, Move X, Move Y (pixels), Scale, Rotate (degrees), Width Percent, Height Percent, Reveal (typing, 0 to 1) or Value (a slider, progress bar, whole-number Slider Int or Integer Field, which rounds, or custom element). **Hold** keeps To after the clip |
| Text | the target shows a text from **Text Slots** |
| Signal | once, at its start: the **Signals** table's reaction for its code: play, stop or restart a UI timeline, send a code to game systems, and a UnityEvent (sound, particles, any method) |
| Focus | once, at its start: keyboard and gamepad focus moves to the target |

Show, Hide, Enable, Disable, Add Class, Remove Class and Attach act only while their timeline plays. A timeline whose end is **Hold** stops on its last tick and stops applying them, so the targets go back to what the UXML says. To keep a screen up until another timeline takes its channel, set its end to **Loop**.

The Inspector shows every clip's Target, Class, Text and Template as names, and explains what Animate's numbers mean for the chosen Property. Clips name themselves by what they do (**Hide title**, **Fade hello**, **Move hand Y**), and rename when the Property changes unless you typed a name.

Designer helpers, so setup is clicks:
- The Inspector of a Screen (Tl UI Panel) and of Screen Timelines starts with an **Edit** bar:
  - **Layout** opens the UXML in UI Builder.
  - **Timeline** opens the Screen Timelines SubScene for editing and locks the Timeline window on the screen's timeline.
  - **Other timelines** opens another timeline of the screen, or makes a **New timeline…**. Save Screen Timelines to keep the new assignment.
- Double-clicking a `.playable` that a Screen Timelines plays opens it the same way. Every timeline a screen plays gets the Target name list.
- Animate has a **Preset** dropdown (Fade in, Slide in, Pop, Shake, Type out…) that fills in every field and the clip's length. An untouched Animate clip's Ease is turned uphill, so From → To plays forwards.
- Commands and Signals pick their **Timeline** by asset. **New timeline…** creates one, adds it to Also Plays and picks it. Reselect a timeline on a numbered row to keep its assignment when the list changes. To preserve existing number-based bindings, including `TlPlay` in UXML, clear an **Also Plays** field to keep its empty slot.

Rules when clips disagree: Hide beats Show, Disable beats Enable, Remove Class beats Add Class. With no clip on, a target is exactly what the UXML and USS made it. Clips with different Ids overlap freely; two clips that overlap on one track count only the first, so give overlapping work its own track.

## Commands

Commands also have **Cancel** (Escape, gamepad East, sent to the focused element and bubbling up), for Back on a screen. Hotkeys are ignored while a TextField has focus.

Every click in Tl UI also answers **Submit** (Enter, or gamepad South while the element has focus), because UI Toolkit raises `ClickEvent` only for pointers; a Button turns Submit into `clicked`, never into `ClickEvent`. The **Commands** table turns a target's Click (pointer or Submit), Pointer Enter, Pointer Leave or Value Changed event, or an Input Action **Hotkey** (heard through the action's `performed` event, not polled), into one action: play, stop, pause, resume or restart a timeline slot, **Send To Game** (a code and payload appended to the timeline object's `UiCommandInbox` buffer, read and cleared by your Burst systems), or a UnityEvent.

```csharp
foreach (var inbox in SystemAPI.Query<DynamicBuffer<UiCommandInbox>>())
{
    for (var command = 0; command < inbox.Length; command++)
        if (inbox[command].Code == rules.HealCode)
            hud.Health = math.min(hud.MaxHealth, hud.Health + rules.HealAmount);
    inbox.Clear();
}
```

## Author in UXML with UI Toolkit components

Unity 7 lets a struct ride on any element as a UI Toolkit component. Tl UI ships four you can author in UXML, so a screen needs no table rows for them. In UXML a component is a child node named by its struct:

```xml
<ui:UXML xmlns:ui="UnityEngine.UIElements" xmlns:tl="TlUi">
    <ui:Label name="title" text="Shop">
        <tl:TlTarget id="0" />
    </ui:Label>
    <ui:Button text="Heal">
        <tl:TlSend code="1" />
    </ui:Button>
    <ui:Button text="Flash">
        <tl:TlPlay timeline="1" verb="Restart" />
    </ui:Button>
    <ui:Slider low-value="0" high-value="1">
        <tl:TlSendValue code="4" scale="100" />
    </ui:Slider>
</ui:UXML>
```

| Component | Does |
|---|---|
| `TlTarget id` | puts the element in that Id, like a Targets row |
| `TlSend code payload row-as-payload` | a click appends the code to the `UiCommandInbox`; with **Row As Payload** the payload is the index of the list row the button sits in |
| `TlSendValue code scale` | a float, int or bool value change sends the code with the new value (floats times **Scale**, rounded) |
| `TlPlay timeline verb` | a click plays, stops, pauses, resumes or restarts a timeline slot (UXML reserves `slot`, so the attribute is `timeline`) |

From code it is the same struct: `button.AddComponent(new TlSend { Code = 1 })`. TlSend and TlPlay make their element focusable, so keyboard and gamepad navigation reach it and Submit acts like a click. TlSend and TlPlay stop the click there, so a button inside a list row does not also click the row. List rows carry two code-only components the panel adds itself: `TlRow` (list and row index, row clicks) and `TlRowDrag` (drag onto another row).

The handlers are static and registered once per type, the state is an unmanaged struct UI Toolkit keeps in native memory, and nothing is allocated per element or per click. UI Toolkit components are **experimental** in Unity 7000.0.0a20. They need no setting at runtime. **Project Settings > UI Toolkit > Enable UI Components** only adds the Components section to the UI Builder inspector, so a designer can add them there. The Targets and Commands tables work without components. Use the tables for anything that needs an asset or an event: Input Action hotkeys, UnityEvents.

## Game data

Write an unmanaged singleton from any system, add a one-line view, and drag the view into Tl UI Panel's **Data Source**:

```csharp
[GeneratePropertyBag]
public struct HudData : IComponentData
{
    public float Health;
    public int Coins;
    public bool LowHealth;
}

public sealed class HudView : TlUiData<HudData>
{
}
```

Bind in UI Builder or UXML with paths relative to the struct (`Health`, `Coins`). The view copies the singleton once per frame and changes its version only when the bytes change, so UI Toolkit re-evaluates bindings only then. Converters for bindings:

| Converter | From | To |
|---|---|---|
| `tl-integer` | int or float | text, rounded; 0 to 9,999 are cached, so they cost nothing after the first time |
| `tl-percent` | float 0 to 1 | `"45%"`, cached |
| `tl-clock` | seconds | `"m:ss"`, cached to 99:59 |
| `tl-visible` / `tl-hidden` | bool | `display` |
| `tl-invisible` | bool | `visibility` (keeps the space) |
| `tl-not` | bool | bool, for `enabledSelf` and the like |

Three binding types go in an element's Bindings, next to ordinary bindings. Each reads a bool, int or float without boxing:

```xml
<ui:Label name="lowHealth" text="Low health">
    <Bindings>
        <tl:TlClassBinding property="danger-class" data-source-path="LowHealth" uss-class="danger" />
        <tl:TlTriggerBinding property="pulse" data-source-path="LowHealth" timeline="2" when-on="Play" when-off="Stop" />
    </Bindings>
</ui:Label>
<ui:ProgressBar name="healthBar">
    <Bindings>
        <tl:TlSmoothBinding property="value" data-source-path="HealthFraction" seconds="0.3" />
    </Bindings>
</ui:ProgressBar>
```

| Binding | Does |
|---|---|
| `TlClassBinding uss-class invert` | a USS class is on while the value is true or non-zero |
| `TlTriggerBinding timeline when-on when-off` | plays, stops or restarts a UI timeline on each edge of the value (a looping pulse while health is low) |
| `TlSmoothBinding seconds` | eases a value control (ProgressBar, Slider, Tl Radial Fill) or a Label's number to the new value over the given time, on one reused scheduled item |

For enabled and disabled, bind `enabledSelf` directly, with `tl-not` to invert it.

**Tl Radial Fill** (`<tl:TlRadialFill>`) is a ring drawn with Painter2D. Its `value` (0 to 1) is bindable, smoothable, and driven by an Animate clip on Value. Style it with `--tl-fill-color`, `--tl-track-color` and `--tl-thickness`.

A ScriptableObject works as the Data Source too, for settings and catalogs.

## Player input the game needs to know about

- **UiInputState** on the timeline object says whether the pointer is over UI and whether the player is typing, so Burst gameplay can ignore clicks and keys the UI took. It reflects the layout UI Toolkit finished last frame, so it can be one frame behind; that way the panel never forces a layout pass mid-frame. "Over UI" means over any pickable element, so give full-screen layout containers `picking-mode="Ignore"`, as the samples do; otherwise the whole screen counts as UI.
- **`<tl:TlSendText code="5"/>`** on a TextField sends its text to the `UiTextInbox` buffer (`FixedString128Bytes`, truncated) each time the field's value changes.
- **TlSendValue** on a DropdownField sends the chosen index. A dropdown's `index` also binds TwoWay directly.

## Game moments

Game code never calls the UI. A Burst system can raise the same event as a Signal clip for a level up, quest completion or low health. With multiple linked screens in a world, raise the signal on the intended screen’s timeline host:

```csharp
SystemAPI.GetBuffer<TimelineEvent<UiSignal>>(gameEvents).Raise(LevelUpCode);
```

The Signals table decides what the code does: play the Level Up UI timeline, send a code back, call a UnityEvent. The game knows only codes; it holds no reference, pointer or callback into managed UI code, and the panel drains the buffer every frame.

## Tooltips

UI Toolkit keeps a `tooltip` string on every element (the Tooltip field in UI Builder) but shows it only in the Editor. Add **Tl UI Tooltips** next to the Panel Renderer to show it at runtime: after **Delay Ms** of hovering an element or any child, or at once when keyboard or gamepad focus lands on it. One label with the `tl-tooltip` class is made per panel; style it in USS. Moving between tooltips allocates nothing.

## Lists and entity views

The **Lists** table shows rows in a target: a ListView (virtualized) or any container (rows pooled and hidden when unused). Rows come from a **Tl UI Asset Rows** asset (a list of ScriptableObjects, for shops and catalogs) or a **Tl UI Buffer Rows** component that copies an ECS buffer, and each row binds its UXML template with paths relative to the row (`Name`, `Count`). A row is chosen by a click or by Submit, which sends **Click Code** with the row index. A ListView keeps all of UI Toolkit's own interaction:
- Up and Down navigation moves the selection, and **Select Code** reports the selected row.
- Submit chooses the selected row.
- With a **Drag Code**, UI Toolkit's reordering drag (with its insertion line) sends the dragged row and the row it lands on. The ListView does not reorder the rows itself; your system does, and the rows follow.

Container rows are focusable. With a **Drag Code** on their list, or a **Drop Code** on a container list of the panel, they get Tl UI's row drag:
- The row lifts after 6 px, and a ghost made from the same row template and data follows the pointer on top of the screen.
- Dropped on another row of its own list, it sends **Drag Code**.
- Dropped on another container list, or on one of its rows, it sends that list's **Drop Code**: payload is the dragged row, target is the row it lands on (-1 for empty space), and `UiCommandInbox.FromList` says which list it came from.
- USS classes while it runs:
  - `tl-drag-ghost`: the ghost. Style it by its own classes, because it sits at the top of the screen and not inside the list.
  - `tl-dragging`: the row left behind.
  - `tl-drop-target`: the row or list it would land on.
- Style `:hover` and `:focus` in USS.

Two-way controls need no Tl code: bind a slider or toggle with `binding-mode="TwoWay"`. With a ScriptableObject data source, UI Toolkit writes the asset. With a Tl UI Data source, the next frame writes the ECS singleton, and game writes still reach the control.

```csharp
public sealed class BagRows : TlUiBufferRows<InventorySlot>
{
}
```

By default the rows come from the first entity that has the buffer. Set **Target** (an Entity) from game code to show one entity's buffer instead, such as the local player's backpack. A Target that is gone, or has no buffer, shows no rows. When you bind the rows to another world, set Target again. They stay empty until you select an entity or set Target to Entity.Null to resume automatic selection.

**Tl UI Entity Data** shows one entity's `IComponentData`. The game sets **Target**. Without **Panel** it is a panel's Data Source; with **Panel** and **Container Id** it binds one element of that panel, so one screen shows the player, the item in the hand and the backpack. Its values are read only: a TwoWay or ToSource binding on them logs a warning that names the binding.

To let UI Builder list the fields while you design, set `data-source-type` on the element whose data source the script sets, with the type's full name and assembly:

```xml
<ui:VisualElement name="hand" data-source-type="HudSample.ItemHud, Tl.Unity.UI.Samples.Hud">
    <tl:TlTarget id="3" />
    <ui:Label>
        <Bindings>
            <ui:DataBinding property="text" data-source-path="Health" source-to-ui-converters="tl-integer" />
        </Bindings>
    </ui:Label>
</ui:VisualElement>
```

UI Builder uses it only as a hint; at run time the script's data source wins. Do the same on a row template's root with the buffer element type. The Hud sample shows a hand and a backpack this way.

**Ready views for the Tl packs.** When the project has [`com.tl.pack.stats`](https://github.com/IAFahim/tl/tree/main/demos/shared/Stats) or [`com.tl.pack.inventory`](https://github.com/IAFahim/tl/tree/main/demos/shared/Inventory), two views show those packs with no code. Add one to the screen (**Add Component > Tl UI**), then drag it into the Tl UI Panel's **Data Source**, or set its **Panel** and **Container Id** to fill one element.

| View | Shows | Names to bind |
|---|---|---|
| Tl UI Stats View | the Health and Attack of an entity with Tl Stats (`Tl > Stats`) | `Health`, `MaxHealth`, `HealthFraction` (0 to 1, for a ProgressBar with High Value 1), `Attack` (base plus Buff bonus), `AttackBase`, `AttackBonus` |
| Tl UI Bag View | the item counts of an entity with a Tl Bag (`Tl > Bag`) | `Wood`, `Stone`, `Plank`, `Potion`, `Sword`, `Coin`, `Key`, `Gem` |

**Show First Found** (on by default) shows the first entity that has the values when no script sets **Target**, and picks again when that entity is gone, so a one-player screen needs nothing else. Turn it off when game code sets **Target**, for example one view per player. The values are read only, like Tl UI Entity Data: the packs' timeline clips change them. For UI Builder, `data-source-type` is `TlUi.Packs.TlUiStats, Tl.Unity.UI.Pack.Stats` or `TlUi.Packs.TlUiBag, Tl.Unity.UI.Pack.Inventory`.

The view follows its panel's ECS world. To bind a view to a specific world in game code, call `Bind(world)` before setting `Target`. Assign a new target after changing worlds.

You can call `Bind(world)` and set `Target` before activating the screen. The first binding keeps your selection. Rebinding to the same world keeps it too. You can also send panel commands before activation. If you override `Awake` on a data source or entity view, call `base.Awake()` to register its UI Toolkit properties immediately. If you override `OnDestroy`, call `base.OnDestroy()` to release the query while the world is still running.

**Tl UI Entity Views** gives every entity with an unmanaged component a view from a UXML template inside a container target, placed over the entity on screen each frame and bound to that entity's component: nameplates, health bars, markers. Views of destroyed entities are hidden and reused.

```csharp
public sealed class NameplateViews : TlUiEntityViews<Nameplate>
{
}
```

## Monitor

**Window > Tl UI > Monitor** shows, while playing, every enabled Tl UI Panel's dump: switches, what is animating (target, property and value), and each target's display, visibility, usable state, opacity, classes and text. `TlUiPanel.DumpEveryPanel()` returns the same text for tests.

## Measured

Historical measurements before integration on Unity 7000.0.0a16 with 0.1.x, `-batchmode -nographics`, PlayMode tests in a fresh project whose only extra packages are these three; the same checks pass on 7000.0.0a20 with 0.2.0:

- Basics: every block matches its clip to the tick (a 0 to 1 s clip at 60 Hz is on for ticks 0 to 59). On the third play the Tl UI Panel's code allocates 0 B (over 19,025 to 34,369 frames, depending on the run).
- Hud: Tl UI Data and Tl UI Panel allocate 0 B over 240 frames in which the singleton changes every frame; the whole main thread allocated 158,776 B in those frames against 157,440 B with the data paused, so the binding updates add about 6 B per frame.
- Inventory: rows show the ECS buffer through `tl-fixed-text` and `tl-integer`; a row click uses an item, a synthesized drag swaps two slots, a shop row click buys. Nameplates follow their entities within 3 px, and a destroyed entity's view is hidden for reuse. Bag Rows, Nameplate Views and the panel allocate 0 B over 240 frames while two nameplates move and change every frame.
- Package tests: selectors for one element, a class and a type; Hide with Keep Space, Enable on an authored-disabled button, Remove Class; Move X, Move Y, Scale, Rotate and Width Percent written by target and property; Pointer Enter, Pointer Leave and Value Changed commands into the inbox; Play, Stop, Pause and Resume clicks into the request buffer; a ScriptableObject data source through `tl-percent` and `tl-hidden`; every component added from code and authored in UXML, with every attribute set to a non-default value.
- UI Toolkit components: 1,000 rounds of `GetComponent`, `HasComponent`, a click through a static handler and `MarkComponentDirty` allocate 0 B once warm.
- UI Toolkit's own panel update (`UIElementsUpdatePanels`, measured by `UiToolkitTickProbe`): 0 B over 239 ticks while the Hud data changes every frame, with its smooth, trigger and radial bindings, and 0 B over 120 frames of the Menu.
- Every UI Toolkit call the panel makes (style display, set enabled, label text, progress value, focus, attach, detach) allocates 0 B once warm.

The first play of a timeline pays one-time costs: UI Toolkit focus and blur paths, Attach creating its template, Tl filling its per-stage event cache. Rendering was not part of these runs.

## Production checks before integration

| Check | Result |
|---|---|
| Editor tests, `-batchmode -nographics`, Unity `7000.0.0a21` (Windows 11) | `10/10` EditMode and `26/26` PlayMode (two passes) from `file:`, plus `10/10` EditMode and `21/21` package PlayMode from fresh `#main` Git-URL install |
| Engine-free rules | `15/15` .NET tests pass (`0` warnings, `tl` `d87d1998`) |
| Windows player, CoreCLR (`0.3.0-preview.6`) | builds with `0` errors and `0` warnings; loads all five sample scenes headless and passes `34/34` checks on 3 consecutive runs |
| Linux players, CoreCLR & IL2CPP (`0.3.0-preview.4`) | `34/34` checks (3 CoreCLR runs, 2 IL2CPP runs on `7000.0.0a20`) |
| UXML in a player | TlTarget, TlSend, TlPlay, the three Tl bindings and Tl Radial Fill all load from UXML and work under CoreCLR (Windows/Linux) and IL2CPP (Linux) |
| Allocation in a player | once warm (full health, every UI timeline finished), UI Toolkit's panel update allocates `0 B` over 240 ticks while the Hud data changes every frame (3/3 Windows CoreCLR runs on `0.3.0-preview.6`) |
| Allocation in the Editor | Tl UI Panel and Tl UI Data allocate `0 B` per frame on a third play of the Basics sample and while the Hud data changes every frame |
| Git URL install | a fresh project on `#main` compiles with `0` errors / `0` own warnings, Tl writes the 11 menu entries, and `10/10` EditMode + `21/21` PlayMode pass |
| Static state | Unity 7 resets every static (`[AutoStaticsCleanup]` or `SubsystemRegistration`), so it is safe with domain reload off; `0` statics warnings |

"Once warm" means after first-time costs, which UI Toolkit pays itself:
- Before `0.3.0-preview.6`, a CoreCLR player occasionally hit one-time lazy `TlUiConverters` string allocations (`24 B`) or an `88 B` style/layout pass (`0 B` with IL2CPP). `0.3.0-preview.6` pre-warms common `tl-integer`, `tl-percent`, and `tl-clock` string caches on registration (`0 B` across 3/3 Windows CoreCLR runs).
- Tl UI Panel reads the pointer before applying clips, so it never forces UI Toolkit's style and layout pass early inside its own update. `Pick` starts with `ValidateLayout()`.

The smoke scene and player build script used for those measurements lived in a separate test project.

Not checked yet on `0.3.0-preview.6`:
- Windows IL2CPP player build and re-running Linux players on `0.3.0-preview.6`;
- other platforms (macOS, mobile, consoles, WebGL);
- what anything looks like (headless batch runs), including scrub preview in a windowed Editor's Game view on `7000.0.0a21`;
- authoring in UI Builder's own panels;
- interactive windowed Editor clicks on `0.3.0-preview.6` (covered by EditMode tests and checked visually on `0.3.0-preview.5`).

## Limits

- Scrub preview and the Timeline **+** menu use `com.tl.unity`'s own hooks: `TlPreview.Evaluated`, `Version` and `Record`, and `[assembly: TlMenuEntries]`.
- 64 Ids (or names) and 8 slots of each kind per screen; at most 16 properties animate at once (held ones count).
- Every MonoBehaviour (a Tl UI Buffer Rows or Tl UI Data subclass too) goes in a file named after it. On 7000.0.0a20, one declared in a file named after another class saves without a script reference and is missing when the scene loads.
- Ids are shared by every timeline in the World: any timeline with an Id 3 clip drives every target with Id 3.
- Animate writes inline styles; a USS transition on the same property eases the timeline's values.
- One timeline object (Tl UI Timelines) per World receives commands.
- Ids are shared by the whole World, so a timeline cannot play per list row or per entity. Per-entity motion belongs in ECS data shown by Tl UI Entity Views.
- Tl timelines run in `FixedStepSimulationSystemGroup`, so `Time.timeScale = 0` freezes UI timelines too. Pause the game with an ECS flag instead (see the Menu sample).
- An element can hold one component of each type, so one TlTarget and one TlSend per element.
- A TwoWay binding inside a Tl UI Entity Views template writes the view's copy only; nothing carries it back to the entity.
- UI Toolkit shows tooltips and context menus only in Editor panels. Tl UI Tooltips covers tooltips at runtime; context menus are not covered.
- Ids come from the panel's own UXML. A `TlTarget` inside a row, Attach or entity-view template does nothing and logs one warning; `TlSend` and `TlPlay` work anywhere under the panel.

## Samples

- **Basics**: every time block on one screen, with a test that checks each against its clip.
- **Hud**: ECS data binding, converters, the command inbox and a button that plays a timeline, all authored in UXML with Target, Send and Play components.
- **Inventory**: a bag from an ECS buffer (click to use, drag to swap, drag onto Equipment to equip and back to unequip), a shop ListView from ScriptableObjects (click to buy) with tooltips bound per row, and nameplates that follow three moving enemies.
- **Cards**: a hand and a table from ECS buffers. Drag a card onto the table to play it, back to take it back, onto another card to reorder; energy and score in a Burst system; a Card Set asset is the deck; hover lift and ghost tilt in USS; a refused play raises a signal whose timeline shakes the energy box; End Turn plays a banner timeline.
- **Menu**: screen flow with no screen C#. Two screens are looping Tl timelines on one channel, so buttons swap them. Settings bind TwoWay to an ECS singleton; Cancel goes back; a hotkey pauses.

Import a sample, run **Tl UI > Samples > Build Basics** (or **Build Hud**, **Build Inventory**, **Build Cards**, **Build Menu**), open the built scene and press Play.

Reimport the sample when testing a different package checkout. Unity runs the imported scripts under `Assets/Samples`, so updating a `file:` package leaves the previous test copy in place until you reimport it.
