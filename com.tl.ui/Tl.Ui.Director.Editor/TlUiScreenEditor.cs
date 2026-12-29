using System;
using System.Collections.Generic;
using System.Linq;
using Tl.Ui;
using Tl.Unity;
using UnityEditor;
using UnityEditor.Timeline;
using UnityEditor.Timeline.Actions;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TlUi.Editor
{
    [CustomEditor(typeof(TlUiScreen))]
    public sealed class TlUiScreenEditor : UnityEditor.Editor
    {
        PlayableDirector player;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var screen = (TlUiScreen)target;
            player = (PlayableDirector)EditorGUILayout.ObjectField("Timeline source", player, typeof(PlayableDirector), true);
            if (player == null || !(player.playableAsset is TimelineAsset timeline))
            {
                EditorGUILayout.HelpBox("Choose the Playable Director with your UI timeline to add receivers.", MessageType.Info);
                return;
            }
            foreach (var output in timeline.GetOutputTracks())
            {
                if (!(output is TlTrack track) || track.Template == null || track.Pick != null)
                    continue;
                var receiver = ReceiverFor(track.Template.ClipType);
                if (receiver == null)
                    continue;
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                {
                    var bound = player.GetGenericBinding(track);
                    var complete = bound == screen.gameObject && screen.GetComponent(receiver) != null;
                    using (new EditorGUI.DisabledScope(complete))
                        if (GUILayout.Button((complete ? "Bound   " : "Bind   ") + track.name))
                            Bind(player, track, screen);
                }
            }
        }

        public static void Bind(PlayableDirector director, TlTrack track, TlUiScreen screen)
        {
            var receiver = ReceiverFor(track.Template.ClipType);
            if (receiver == null || track.Pick != null)
                throw new ArgumentException("Choose a UI track with Track Binding as its target.", nameof(track));
            if (director.GetComponent<TlDirector>() == null)
                Undo.AddComponent<TlDirector>(director.gameObject);
            if (screen.GetComponent(receiver) == null)
                Undo.AddComponent(screen.gameObject, receiver);
            Undo.RecordObject(director, "Bind UI track");
            director.SetGenericBinding(track, screen.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(director);
            EditorUtility.SetDirty(director);
        }

        static Type ReceiverFor(Type type)
        {
            if (type == typeof(AddClassClip)) return typeof(TlUiAddClass);
            if (type == typeof(AnimateClip)) return typeof(TlUiAnimate);
            if (type == typeof(AttachClip)) return typeof(TlUiAttach);
            if (type == typeof(DisableClip)) return typeof(TlUiDisable);
            if (type == typeof(EnableClip)) return typeof(TlUiEnable);
            if (type == typeof(FocusClip)) return typeof(TlUiFocus);
            if (type == typeof(HideClip)) return typeof(TlUiHide);
            if (type == typeof(RemoveClassClip)) return typeof(TlUiRemoveClass);
            if (type == typeof(ShowClip)) return typeof(TlUiShow);
            if (type == typeof(SignalClip)) return typeof(TlUiSignal);
            if (type == typeof(TextClip)) return typeof(TlUiText);
            return null;
        }
    }

    [MenuEntry("Tl UI Screen Target…", MenuPriority.CustomClipActionSection.start)]
    public sealed class TlUiScreenTargetAction : ClipAction
    {
        static TlUiScreen BoundScreen(PlayableDirector source, TimelineClip clip)
        {
            if (source == null || !source.TryGetComponent<TlDirector>(out _) || !(clip?.asset is TlClip asset)
                || !(clip.GetParentTrack() is TlTrack track) || asset.Data?.GetType().GetField(nameof(ShowClip.Target))?.FieldType != typeof(UiTargetRef))
                return null;
            var target = TlTrack.TargetOf(source, track);
            return target == null ? null : target.GetComponent<TlUiScreen>();
        }

        public override ActionValidity Validate(IEnumerable<TimelineClip> clips)
        {
            var screen = BoundScreen(TimelineEditor.inspectedDirector, clips.FirstOrDefault());
            return screen != null && clips.All(clip => BoundScreen(TimelineEditor.inspectedDirector, clip) == screen)
                ? ActionValidity.Valid : ActionValidity.NotApplicable;
        }

        public static bool Assign(PlayableDirector source, IReadOnlyList<TimelineClip> clips, int index)
        {
            if (clips.Count == 0)
                return false;
            var screen = BoundScreen(source, clips[0]);
            if (screen == null || index < 0 || index > UiIds.HighestId || index >= screen.TargetNames.Count ||
                string.IsNullOrEmpty(screen.TargetNames[index]) || clips.Any(clip => BoundScreen(source, clip) != screen))
                return false;
            foreach (var clip in clips)
            {
                var asset = (TlClip)clip.asset;
                Undo.RecordObject(asset, "Assign UI screen target");
                asset.Data.GetType().GetField(nameof(ShowClip.Target)).SetValue(asset.Data, new UiTargetRef { Id = (byte)index });
                EditorUtility.SetDirty(asset);
            }
            TimelineEditor.Refresh(RefreshReason.ContentsModified);
            return true;
        }

        public override bool Execute(IEnumerable<TimelineClip> clips)
        {
            var source = TimelineEditor.inspectedDirector;
            var picked = clips.ToArray();
            var screen = BoundScreen(source, picked.FirstOrDefault());
            if (screen == null)
                return false;
            var menu = new GenericMenu();
            for (var index = 0; index < screen.TargetNames.Count && index <= UiIds.HighestId; index++)
            {
                var slot = index;
                var name = screen.TargetNames[slot];
                if (!string.IsNullOrEmpty(name))
                    menu.AddItem(new GUIContent(slot + "   " + name.Replace('/', '∕')), false, () => Assign(source, picked, slot));
            }
            if (menu.GetItemCount() == 0)
                menu.AddDisabledItem(new GUIContent("Fill Target Names on the bound Tl UI Screen first"));
            menu.ShowAsContext();
            return true;
        }
    }
}
