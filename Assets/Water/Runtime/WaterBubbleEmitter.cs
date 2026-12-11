using UnityEngine;

public sealed class WaterBubbleEmitter : MonoBehaviour
{
    public Mesh bubbleMesh;
    public Material bubbleMaterial;
    public bool playAutomatically = true;
    [Range(1, 64)] public int capacity = 28;
    [Min(0f)] public float bubblesPerSecond = 8f;
    [Min(.01f)] public float riseSpeed = .65f;
    [Min(.002f)] public float radius = .045f;
    [Min(0f)] public float spread = .14f;

    struct Bubble
    {
        public Transform visual;
        public WaterBody body;
        public float age, radius, phase;
    }

    Bubble[] bubbles;
    MaterialPropertyBlock shapeProperties;
    static readonly int Shape = Shader.PropertyToID("_BubbleShape");
    float emission;
    int cursor;
    int sequence;

    void Update()
    {
        if (playAutomatically) Advance(Time.deltaTime);
    }

    /// <summary>Advances the emitter. Useful when driving effects from a replay or capture clock.</summary>
    public void Advance(float deltaTime)
    {
        if (!bubbleMesh || !bubbleMaterial || deltaTime <= 0f) return;
        bubbles ??= new Bubble[Mathf.Clamp(capacity, 1, 64)];
        for (int i = 0; i < bubbles.Length; i++)
        {
            ref Bubble bubble = ref bubbles[i];
            if (!bubble.visual || !bubble.visual.gameObject.activeSelf) continue;
            if (!bubble.body || !bubble.body.TrySamplePoint(bubble.visual.position, out var sample) ||
                sample.ImmersionDepth < bubble.radius || bubble.age > 5f)
            {
                bubble.visual.gameObject.SetActive(false);
                continue;
            }
            bubble.age += deltaTime;
            float sway = bubble.phase + bubble.age * 5.5f;
            var drift = new Vector3(Mathf.Sin(sway) * .14f, riseSpeed * (.85f + .3f * Mathf.Repeat(bubble.phase, 1f)),
                Mathf.Cos(sway * .72f) * .11f);
            bubble.visual.position += (sample.CurrentVelocity + drift) * deltaTime;
            float growth = 1 + bubble.age * .12f;
            bubble.visual.localScale = new Vector3(1f, .71f + Mathf.Sin(sway) * .16f, .86f + Mathf.Cos(sway) * .09f)
                * (bubble.radius * 2f * growth);
            bubble.visual.rotation = Quaternion.Euler(Mathf.Sin(sway) * 21f, bubble.phase * 24f, Mathf.Cos(sway * .7f) * 23f);
        }

        emission += bubblesPerSecond * deltaTime;
        int count = Mathf.Min(Mathf.FloorToInt(emission), bubbles.Length);
        emission -= Mathf.Floor(emission);
        EmitBurst(count);
    }

    /// <summary>Spawns a group of bubbles at the emitter's current position.</summary>
    public void EmitBurst(int count)
    {
        if (!bubbleMesh || !bubbleMaterial || count <= 0) return;
        bubbles ??= new Bubble[Mathf.Clamp(capacity, 1, 64)];
        for (int i = 0; i < Mathf.Min(count, bubbles.Length); i++) Emit();
    }

    void Emit()
    {
        float seed = ++sequence * 2.399963f;
        float distance = spread * Mathf.Sqrt(Mathf.Repeat(seed * .375f, 1f));
        var origin = transform.position + new Vector3(Mathf.Sin(seed), Mathf.Sin(seed * 1.7f) * .22f, Mathf.Cos(seed)) * distance;
        if (!WaterBody.TrySample(origin, out var sample) || sample.ImmersionDepth < radius * 1.5f) return;
        ref Bubble bubble = ref bubbles[cursor];
        cursor = (cursor + 1) % bubbles.Length;
        if (!bubble.visual)
        {
            var visual = new GameObject("Rising water bubble", typeof(MeshFilter), typeof(MeshRenderer));
            visual.hideFlags = HideFlags.HideAndDontSave;
            visual.GetComponent<MeshFilter>().sharedMesh = bubbleMesh;
            var renderer = visual.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = bubbleMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            bubble.visual = visual.transform;
        }
        bubble.visual.position = origin;
        bubble.visual.gameObject.SetActive(true);
        bubble.body = sample.Body;
        bubble.age = 0;
        bubble.radius = radius * (.53f + Mathf.Repeat(seed, .86f));
        bubble.phase = seed;
        bubble.visual.localScale = Vector3.one * (bubble.radius * 2f);
        shapeProperties ??= new MaterialPropertyBlock();
        shapeProperties.SetVector(Shape, new Vector4(seed, Mathf.Repeat(seed * .67f, 1f), 0f, 0f));
        bubble.visual.GetComponent<MeshRenderer>().SetPropertyBlock(shapeProperties);
    }

    public void Clear()
    {
        if (bubbles == null) return;
        foreach (var bubble in bubbles)
        {
            if (!bubble.visual) continue;
            if (Application.isPlaying) Destroy(bubble.visual.gameObject);
            else DestroyImmediate(bubble.visual.gameObject);
        }
        bubbles = null;
        emission = 0f;
        cursor = 0;
        sequence = 0;
    }

    void OnDisable() => Clear();
}
