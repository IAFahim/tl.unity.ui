using Tl;
using Tl.Unity;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace TlUi
{
    public sealed class TlUiTimelinesBaker : Baker<TlUiTimelines>
    {
        public override void Bake(TlUiTimelines authoring)
        {
            var host = GetEntity(TransformUsageFlags.None);
            var slots = AddBuffer<UiTimelineSlot>(host);
            var director = GetComponent<PlayableDirector>();
            AddSlot(slots, director != null ? director.playableAsset : null);
            var alsoPlays = GetComponent<TlAlsoPlays>();
            if (alsoPlays != null)
                foreach (var timeline in alsoPlays.Timelines)
                    AddSlot(slots, timeline);
            var targetNames = AddBuffer<UiTargetName>(host);
            for (var id = 0; id < authoring.TargetNames.Count && id < TlUiTimelines.MostTargetNames; id++)
            {
                var name = default(FixedString64Bytes);
                var authored = authoring.TargetNames[id];
                if (!TlUiTimelines.TargetNameFits(authored))
                    UnityEngine.Debug.LogError("Tl UI target " + id + " on " + authoring.name + ". " + TlUiTimelines.TargetNameTooLong, authoring);
                else if (!string.IsNullOrEmpty(authored))
                    name.CopyFromTruncated(authored);
                targetNames.Add(new UiTargetName { Name = name });
            }
            AddBuffer<UiCommandInbox>(host);
            AddBuffer<UiTextInbox>(host);
            AddComponent<UiInputState>(host);
        }

        void AddSlot(DynamicBuffer<UiTimelineSlot> slots, PlayableAsset asset)
        {
            slots.Add(new UiTimelineSlot { Timeline = TlBaking.GetTimeline(this, asset), Asset = asset as TimelineAsset });
        }
    }
}
