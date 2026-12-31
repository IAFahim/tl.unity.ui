using System;
using TlUi;
using UnityEngine;

[DefaultExecutionOrder(TlUiOrder.Panel + 1)]
public sealed class HudAllocationWindowEnd : MonoBehaviour
{
    public HudAllocationWindowStart WindowStart;
    public bool Measuring;
    public long UiCodeAllocatedBytes;
    public int MeasuredFrames;
    public long LastFrameBytes;

    void Update()
    {
        var allocatedThisFrame = GC.GetAllocatedBytesForCurrentThread() - WindowStart.AllocatedBeforeUiCode;
        LastFrameBytes = allocatedThisFrame;
        if (!Measuring)
            return;
        UiCodeAllocatedBytes += allocatedThisFrame;
        MeasuredFrames++;
    }
}
