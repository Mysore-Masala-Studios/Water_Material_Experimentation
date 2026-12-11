using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(WaterBody))]
public sealed class WaterOceanGrid : MonoBehaviour
{
    public Camera targetCamera;
    [Min(0.01f)] public float uvPerUnit = .1f;

    const int HalfResolution = 52;
    const int Side = HalfResolution * 2 + 1;
    const float Cell = .45f;
    const float Snap = 4f;

    WaterBody body;
    MeshFilter filter;
    Mesh original;
    Mesh grid;
    Vector2 center = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
    Vector3[] vertices;
    Vector2[] uv;

    void OnEnable()
    {
        body = GetComponent<WaterBody>();
        filter = GetComponent<MeshFilter>();
        original = filter.sharedMesh;
    }

    void LateUpdate()
    {
        if (!Application.isPlaying) return;
        var camera = targetCamera ? targetCamera : Camera.main;
        if (body.geometry != WaterBody.Boundary.Ocean || !camera) return;
        UpdateGrid(camera.transform.position);
    }

    public void UpdateGrid(Vector3 cameraPosition)
    {
        if (!filter) OnEnable();
        var local = transform.InverseTransformPoint(cameraPosition);
        var next = new Vector2(Mathf.Floor(local.x / Snap), Mathf.Floor(local.z / Snap)) * Snap;
        if (grid && next == center) return;
        center = next;

        if (!grid) CreateGrid();
        float y = original ? original.bounds.center.y : 0f;
        for (int z = 0; z < Side; z++)
        for (int x = 0; x < Side; x++)
        {
            int index = z * Side + x;
            float px = center.x + GridOffset(x - HalfResolution);
            float pz = center.y + GridOffset(z - HalfResolution);
            vertices[index] = new Vector3(px, y, pz);
            uv[index] = new Vector2(px, pz) * uvPerUnit;
        }
        grid.vertices = vertices;
        grid.uv = uv;
        grid.bounds = new Bounds(new Vector3(center.x, y, center.y),
            new Vector3(body.oceanRadius * 2f, 8f, body.oceanRadius * 2f));
        filter.sharedMesh = grid;
    }

    float GridOffset(int step)
    {
        const int inner = 32;
        float outer = Mathf.Clamp01((Mathf.Abs(step) - inner) / (float)(HalfResolution - inner));
        float distance = Mathf.Min(inner, Mathf.Abs(step)) * Cell +
            outer * outer * (body.oceanRadius - inner * Cell);
        return Mathf.Sign(step) * distance;
    }

    void CreateGrid()
    {
        grid = new Mesh { name = "Ocean surface", hideFlags = HideFlags.DontSave };
        grid.MarkDynamic();
        vertices = new Vector3[Side * Side];
        uv = new Vector2[vertices.Length];
        var normals = new Vector3[vertices.Length];
        var tangents = new Vector4[vertices.Length];
        for (int i = 0; i < normals.Length; i++)
        {
            normals[i] = Vector3.up;
            tangents[i] = new Vector4(1f, 0f, 0f, -1f);
        }

        var indices = new int[(Side - 1) * (Side - 1) * 6];
        int cursor = 0;
        for (int z = 0; z < Side - 1; z++)
        for (int x = 0; x < Side - 1; x++)
        {
            int a = z * Side + x;
            indices[cursor++] = a;
            indices[cursor++] = a + Side;
            indices[cursor++] = a + 1;
            indices[cursor++] = a + 1;
            indices[cursor++] = a + Side;
            indices[cursor++] = a + Side + 1;
        }
        grid.vertices = vertices;
        grid.normals = normals;
        grid.tangents = tangents;
        grid.triangles = indices;
    }

    void OnDisable()
    {
        if (!grid) return;
        if (filter && filter.sharedMesh == grid) filter.sharedMesh = original;
        if (Application.isPlaying) Destroy(grid);
        else DestroyImmediate(grid);
        grid = null;
    }
}
