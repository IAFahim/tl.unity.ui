using Tl;
using Tl.Ui;
using Tl.Unity;
using Unity.Burst;
using Unity.Entities;

namespace TlUi
{
    public static class UiSignals
    {
        public static void Raise(this DynamicBuffer<TimelineEvent<UiSignal>> signals, byte code)
        {
            signals.Add(new TimelineEvent<UiSignal> { Record = new EventRecord<UiSignal>(default, 0, signals.Length, new UiSignal { Code = code }) });
        }
    }

    struct UiEventDelivery : IComponentData
    {
        public int Receivers;
        public int DrainedFrame;
    }

    struct UiFrameEvent : IBufferElementData
    {
        public Entity Source;
        public byte Code;
        public bool Focus;
        public bool ScreenHost;
    }

    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(TlSimulationGroup))]
    partial struct PreserveUiEventsBeforeTl : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<UiEventDelivery>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.GetSingleton<UiEventDelivery>().Receivers == 0)
                return;

            var pending = SystemAPI.GetSingletonBuffer<UiFrameEvent>();
            foreach (var (signals, source) in SystemAPI.Query<DynamicBuffer<TimelineEvent<UiSignal>>>().WithAll<Tl.Unity.Playback>().WithEntityAccess())
            {
                var screenHost = SystemAPI.HasBuffer<UiTimelineSlot>(source);
                for (var index = 0; index < signals.Length; index++)
                    pending.Add(new UiFrameEvent { Source = source, Code = signals[index].Record.Value.Code, ScreenHost = screenHost });
                signals.Clear();
            }
            foreach (var (focus, source) in SystemAPI.Query<DynamicBuffer<TimelineEvent<UiFocus>>>().WithAll<Tl.Unity.Playback>().WithEntityAccess())
            {
                for (var index = 0; index < focus.Length; index++)
                    pending.Add(new UiFrameEvent { Source = source, Code = focus[index].Record.Value.Id, Focus = true });
                focus.Clear();
            }
        }
    }
}
