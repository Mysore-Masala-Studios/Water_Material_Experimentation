using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class WaterCurrentZone : MonoBehaviour
{
    public WaterBody body;
    public Vector3 size = Vector3.one * 3f;
    public Vector3 localVelocity = Vector3.forward;

    static readonly List<WaterCurrentZone> Zones = new List<WaterCurrentZone>();

    void OnEnable() => Zones.Add(this);
    void OnDisable() => Zones.Remove(this);

    internal static Vector3 Sample(WaterBody body, Vector3 worldPosition)
    {
        var velocity = Vector3.zero;
        foreach (var zone in Zones)
        {
            if (zone.body != body) continue;
            if (new Bounds(Vector3.zero, zone.size).Contains(zone.transform.InverseTransformPoint(worldPosition)))
                velocity += zone.transform.TransformDirection(zone.localVelocity);
        }
        return velocity;
    }
}
