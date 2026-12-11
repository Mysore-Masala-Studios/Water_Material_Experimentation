using System;
using UnityEngine;

public sealed class WaterImmersionProbe : MonoBehaviour
{
    public event Action<WaterBody> Entered;
    public event Action<WaterBody> Exited;
    public WaterSample Sample { get; private set; }

    void LateUpdate()
    {
        var previous = Sample.Body;
        WaterBody.TrySample(transform.position, out var sample);
        Sample = sample;
        if (previous == Sample.Body) return;
        if (previous) Exited?.Invoke(previous);
        if (Sample.Body) Entered?.Invoke(Sample.Body);
    }

    void OnDisable()
    {
        var previous = Sample.Body;
        Sample = default;
        if (previous) Exited?.Invoke(previous);
    }
}
