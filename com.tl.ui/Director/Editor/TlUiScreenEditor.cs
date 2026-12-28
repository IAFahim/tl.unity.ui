using System;
using Tl.Ui;
using Tl.Unity;
using UnityEditor;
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
}
