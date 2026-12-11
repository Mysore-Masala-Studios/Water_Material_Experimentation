using System.Collections.Generic;
using UnityEngine;

public readonly struct WaterSample
{
    public readonly WaterBody Body;
    public readonly float ImmersionDepth;
    public readonly Vector3 CurrentVelocity;
    public readonly bool HasSurface;
    public readonly Vector3 SurfacePosition;
    public readonly Vector3 SurfaceNormal;
    public readonly Vector3 SurfaceVelocity;

    internal WaterSample(WaterBody body, float depth, Vector3 current, bool hasSurface,
        Vector3 surfacePosition, Vector3 surfaceNormal, Vector3 surfaceVelocity)
    {
        Body = body;
        ImmersionDepth = depth;
        CurrentVelocity = current;
        HasSurface = hasSurface;
        SurfacePosition = surfacePosition;
        SurfaceNormal = surfaceNormal;
        SurfaceVelocity = surfaceVelocity;
    }
}

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class WaterBody : MonoBehaviour
{
    public enum Boundary { BoundedPlane, Ocean, ConvexVolume }

    public Boundary geometry;
    public WaterUnderwaterProfile profile;
    [Min(0.01f)] public float bottomDepth = 8f;
    [Min(32f)] public float oceanRadius = 300f;
    public Vector3 localCurrent;

    internal const int DisturbanceLimit = 8;
    internal static readonly List<WaterBody> Active = new List<WaterBody>();

    static readonly int BodyId = Shader.PropertyToID("_WaterBodyId");
    static readonly int RippleCount = Shader.PropertyToID("_WaterRippleCount");
    static readonly int Ripples = Shader.PropertyToID("_WaterRipples");
    static readonly int RippleTiming = Shader.PropertyToID("_WaterRippleTiming");
    static readonly int SwellHeight = Shader.PropertyToID("_Swell_Height");
    static readonly int SwellLength = Shader.PropertyToID("_Swell_Length");
    static readonly int SwellSpeed = Shader.PropertyToID("_Swell_Speed");

    readonly Vector4[] ripples = new Vector4[DisturbanceLimit];
    readonly Vector4[] rippleTiming = new Vector4[DisturbanceLimit];
    MaterialPropertyBlock surfaceProperties;
    readonly List<Plane> hull = new List<Plane>();
    MeshFilter filter;
    MeshRenderer waterRenderer;
    Mesh hullSource;
    int rippleCount;
    int nextRipple;
    int id;
    static int nextId = 1;

    internal Mesh Mesh => filter ? filter.sharedMesh : null;
    internal Bounds LocalBounds
    {
        get
        {
            var mesh = Mesh;
            if (geometry != Boundary.BoundedPlane || mesh.subMeshCount == 0) return mesh.bounds;
            var bounds = mesh.GetSubMesh(0).bounds;
            for (int i = 1; i < mesh.subMeshCount; i++) bounds.Encapsulate(mesh.GetSubMesh(i).bounds);
            return bounds.size.x > 0f && bounds.size.z > 0f ? bounds : mesh.bounds;
        }
    }
    internal Material Material => waterRenderer ? waterRenderer.sharedMaterial : null;
    internal MeshRenderer WaterRenderer => waterRenderer;
    internal int Id => id;
    internal bool Ready => Mesh && Material && waterRenderer.enabled &&
        Material.shader.name == (geometry == Boundary.ConvexVolume
            ? "Water System/SG_Water_Volume" : "Water System/SG_Water_Plane");

    internal static float Clock
    {
        get
        {
            var capture = Shader.GetGlobalVector("_WaterCaptureClock");
            return capture.x > .5f ? capture.y : Application.isPlaying ? Time.time : Shader.GetGlobalVector("_Time").y;
        }
    }

    void OnEnable()
    {
        filter = GetComponent<MeshFilter>();
        waterRenderer = GetComponent<MeshRenderer>();
        surfaceProperties ??= new MaterialPropertyBlock();
        if (id == 0) id = nextId++;
        Active.Add(this);
        ApplySurfaceProperties();
    }

    void OnDisable()
    {
        Active.Remove(this);
        if (!waterRenderer) return;
        waterRenderer.GetPropertyBlock(surfaceProperties);
        surfaceProperties.SetFloat(BodyId, 0);
        surfaceProperties.SetFloat(RippleCount, 0);
        waterRenderer.SetPropertyBlock(surfaceProperties);
    }

    void LateUpdate()
    {
        ApplySurfaceProperties();
    }

    /// <summary>Queues a local ripple. Amplitude and radius use water-body local units.</summary>
    public bool AddDisturbance(Vector3 worldPosition, float amplitude, float radius, float duration = 2.5f)
    {
        if (!Ready || !isActiveAndEnabled || radius <= 0f || duration <= 0f || amplitude == 0f)
            return false;
        var local = transform.InverseTransformPoint(worldPosition);
        if (Mathf.Abs(SignedDepth(local, Clock)) > radius) return false;
        ripples[nextRipple] = new Vector4(local.x, local.z, Mathf.Clamp(amplitude, -0.2f, 0.2f), radius);
        rippleTiming[nextRipple] = new Vector4(Clock, duration, 0f, 0f);
        nextRipple = (nextRipple + 1) % DisturbanceLimit;
        rippleCount = Mathf.Min(rippleCount + 1, DisturbanceLimit);
        ApplySurfaceProperties();
        return true;
    }

    /// <summary>Finds an enabled body containing the world position.</summary>
    public static bool TrySample(Vector3 worldPosition, out WaterSample sample)
    {
        foreach (var body in Active)
            if (body.TrySamplePoint(worldPosition, out sample)) return true;
        sample = default;
        return false;
    }

    public bool TrySamplePoint(Vector3 worldPosition, out WaterSample sample)
    {
        sample = default;
        if (!Ready || !isActiveAndEnabled) return false;
        var local = transform.InverseTransformPoint(worldPosition);
        float time = Clock;
        float depth = SignedDepth(local, time);
        if (depth < 0f) return false;
        bool hasSurface = geometry != Boundary.ConvexVolume;
        var normal = Vector3.zero;
        var velocity = Vector3.zero;
        var surface = Vector3.zero;
        if (hasSurface)
        {
            float y = SurfaceHeight(local, time);
            const float step = 0.0125f;
            float xSlope = (SurfaceHeight(local + Vector3.right * step, time) -
                SurfaceHeight(local - Vector3.right * step, time)) / (step * 2f);
            float zSlope = (SurfaceHeight(local + Vector3.forward * step, time) -
                SurfaceHeight(local - Vector3.forward * step, time)) / (step * 2f);
            normal = transform.worldToLocalMatrix.transpose.MultiplyVector(new Vector3(-xSlope, 1f, -zSlope)).normalized;
            surface = transform.TransformPoint(new Vector3(local.x, y, local.z));
            velocity = transform.TransformVector(Vector3.up * (SurfaceHeight(local, time + step) - y) / step);
            depth = Vector3.Distance(worldPosition, surface);
        }
        else
        {
            var scale = transform.lossyScale;
            depth *= Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        }
        var current = transform.TransformDirection(localCurrent) + WaterCurrentZone.Sample(this, worldPosition);
        sample = new WaterSample(this, depth, current, hasSurface, surface, normal, velocity);
        return true;
    }

    internal float SignedDepth(Vector3 local, float time)
    {
        Bounds bounds = LocalBounds;
        if (geometry != Boundary.ConvexVolume)
        {
            float depth = SurfaceHeight(local, time) - local.y;
            if (geometry == Boundary.Ocean) return depth;
            depth = Mathf.Min(depth, local.y - bounds.center.y + bottomDepth);
            depth = Mathf.Min(depth, Mathf.Min(local.x - bounds.min.x, bounds.max.x - local.x));
            return Mathf.Min(depth, Mathf.Min(local.z - bounds.min.z, bounds.max.z - local.z));
        }

        BuildHull();
        GetSwell(out float height, out float length, out float speed);
        Vector3 original = local;
        for (int i = 0; i < 5; i++)
        {
            float k = 2f * Mathf.PI / Mathf.Max(length, 0.1f);
            float a = Vector3.Dot(original, new Vector3(0.83f, 0.37f, 0.54f)) * k - time * speed;
            float b = Vector3.Dot(original, new Vector3(-0.42f, 0.72f, 0.61f)) * k * 1.6f - time * speed * 0.8f;
            original = local - height * new Vector3(Mathf.Sin(a) * 0.3f,
                Mathf.Sin(b), Mathf.Cos(a) * 0.3f) - Vector3.up * RippleHeight(original, time);
        }

        float depthToHull = float.PositiveInfinity;
        foreach (Plane plane in hull)
            depthToHull = Mathf.Min(depthToHull, -plane.GetDistanceToPoint(original));
        return hull.Count > 0 ? depthToHull : float.NegativeInfinity;
    }

    float SurfaceHeight(Vector3 local, float time)
    {
        GetSwell(out float height, out float length, out float speed);
        var xz = new Vector2(local.x, local.z);
        float k = 2f * Mathf.PI / Mathf.Max(length, 0.1f);
        float a = Vector2.Dot(xz, new Vector2(1f, 0.35f).normalized) * k - time * speed;
        float b = Vector2.Dot(xz, new Vector2(-0.43f, 1f).normalized) * k * 1.63f - time * speed * 1.19f;
        return LocalBounds.center.y + (Mathf.Sin(a) + Mathf.Sin(b) * 0.42f) * height + RippleHeight(local, time);
    }

    float RippleHeight(Vector3 local, float time)
    {
        float displacement = 0;
        for (int i = 0; i < rippleCount; i++)
        {
            var ripple = ripples[i];
            var timing = rippleTiming[i];
            float age = (time - timing.x) / timing.y;
            if (age < 0f || age >= 1f) continue;
            float distance = Vector2.Distance(new Vector2(local.x, local.z),
                new Vector2(ripple.x, ripple.y)) / ripple.w;
            float envelope = Mathf.Clamp01(1f - Mathf.Abs(distance - age) * 4f) * (1f - age);
            displacement += ripple.z * envelope * Mathf.Sin((distance - age) * 24f);
        }
        return displacement;
    }

    void BuildHull()
    {
        if (hullSource == Mesh) return;
        hullSource = Mesh;
        hull.Clear();
        if (!hullSource.isReadable) return;
        var vertices = hullSource.vertices;
        var triangles = hullSource.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]];
            var b = vertices[triangles[i + 1]];
            var c = vertices[triangles[i + 2]];
            var normal = Vector3.Cross(b - a, c - a).normalized;
            if (normal == Vector3.zero) continue;
            if (Vector3.Dot(normal, a - hullSource.bounds.center) < 0f) normal = -normal;
            hull.Add(new Plane(normal, a));
        }
    }

    void ApplySurfaceProperties()
    {
        if (!waterRenderer) return;
        waterRenderer.GetPropertyBlock(surfaceProperties);
        surfaceProperties.SetFloat(BodyId, id);
        int count = 0;
        for (int i = 0; i < rippleCount; i++)
            if (Clock < rippleTiming[i].x + rippleTiming[i].y) count = i + 1;
        surfaceProperties.SetFloat(RippleCount, count);
        surfaceProperties.SetVectorArray(Ripples, ripples);
        surfaceProperties.SetVectorArray(RippleTiming, rippleTiming);
        waterRenderer.SetPropertyBlock(surfaceProperties);
    }

    internal MaterialPropertyBlock GetDrawProperties()
    {
        var block = new MaterialPropertyBlock();
        waterRenderer.GetPropertyBlock(block);
        return block;
    }

    internal float MaximumDisplacement(float swell, float textureHeight)
    {
        float reach = Mathf.Abs(swell) * 1.42f + textureHeight;
        for (int i = 0; i < rippleCount; i++)
            if (Clock < rippleTiming[i].x + rippleTiming[i].y) reach += Mathf.Abs(ripples[i].z);
        return reach;
    }

    internal void GetSwell(out float height, out float length, out float speed)
    {
        var block = GetDrawProperties();
        height = ReadFloat(block, Material, SwellHeight);
        length = ReadFloat(block, Material, SwellLength);
        speed = ReadFloat(block, Material, SwellSpeed);
    }

    internal static float ReadFloat(MaterialPropertyBlock block, Material material, int property)
    {
        return block.HasFloat(property) ? block.GetFloat(property)
            : material.HasProperty(property) ? material.GetFloat(property) : 0f;
    }
}
