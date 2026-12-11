using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class WaterUnderwaterShowcaseBuilder
{
    const string Root = "Assets/WaterShowcase";
    const string SceneFile = Root + "/WaterShowcase_Underwater.unity";
    const string Media = "Outputs/WaterSystem/Underwater";
    static readonly string[] Styles = { "Realistic", "LightlyStylized", "StronglyStylized", "Graphic" };

    [MenuItem("Water/Open Underwater Showcase")]
    public static void Open()
    {
        if (!File.Exists(SceneFile)) Create();
        else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(SceneFile);
    }

    public static void Create()
    {
        WaterUnderwaterSetup.Install();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        RenderSettings.ambientIntensity = 1.25f;
        var tour = new GameObject("Underwater camera tour").AddComponent<WaterUnderwaterShowcase>();
        tour.planeStyles = Styles.Select(style => Preset(style, "Plane")).ToArray();
        tour.volumeStyles = Styles.Select(style => Preset(style, "Volume")).ToArray();

        var camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camera.tag = "MainCamera";
        tour.viewCamera = camera.GetComponent<Camera>();
        tour.viewCamera.backgroundColor = new Color(.36f, .62f, .82f);
        tour.viewCamera.farClipPlane = 160f;
        tour.viewCamera.nearClipPlane = .16f;
        tour.viewCamera.fieldOfView = 55f;
        tour.viewCamera.GetUniversalAdditionalCameraData().requiresDepthTexture = true;
        tour.viewCamera.GetUniversalAdditionalCameraData().requiresColorTexture = true;

        tour.sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
        tour.sun.type = LightType.Directional;
        tour.sun.shadows = LightShadows.Soft;
        tour.sun.intensity = 2.1f;
        tour.sun.color = new Color(1f, .91f, .75f);
        RenderSettings.sun = tour.sun;

        var sand = Surface("Underwater Sand", new Color(.53f, .41f, .27f));
        var rock = Surface("Underwater Basalt", new Color(.14f, .22f, .24f));
        var coral = Surface("Underwater Coral", new Color(.74f, .24f, .14f));
        var suit = Surface("Diver Suit", new Color(.105f, .22f, .24f));
        var brass = Surface("Diver Equipment", new Color(.84f, .44f, .095f));
        var visor = Surface("Diver Visor", new Color(.08f, .38f, .47f), .7f);
        var glass = Surface("Underwater Glass", new Color(.32f, .8f, .84f, .42f), shaderName: "Water System/Examples/Underwater Glass");
        var bubbles = Surface("Underwater Bubbles", new Color(.68f, .87f, .93f, .88f), shaderName: "Water System/Underwater Bubble");
        var sky = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
        if (sky) RenderSettings.skybox = sky;
        Shape("Sandy seabed", PrimitiveType.Cube, new Vector3(0f, -4.4f, 2f), new Vector3(46f, 1f, 42f), sand);
        for (int i = 0; i < 19; i++)
        {
            float x = Mathf.Sin(i * 2.38f) * 9.2f;
            float z = Mathf.Cos(i * 2.38f) * 9.2f + 1.2f;
            float width = 1.4f + .7f * Mathf.Sin(i);
            var stone = Shape("Basalt ledge", PrimitiveType.Sphere, new Vector3(x, -3.94f, z),
                new Vector3(width * 2.3f, width * .9f, width * 1.7f), rock);
            stone.transform.rotation = Quaternion.Euler(0, i * 37f, i % 3 * 15f);
            if (i % 3 != 0) continue;
            for (int j = 0; j < 5; j++)
            {
                var branch = Shape("Reef branch", PrimitiveType.Capsule, new Vector3(x + j * .13f, -3.22f, z + .2f),
                    new Vector3(.16f, .4f + j * .08f, .16f), coral);
                branch.transform.rotation = Quaternion.Euler(j * 7f, 0, 30f - j * 17f);
            }
        }
        Shape("Near marker", PrimitiveType.Cylinder, new Vector3(-2.1f, -3.35f, -1f), new Vector3(.65f, .75f, .65f), brass);
        Shape("Far marker", PrimitiveType.Cylinder, new Vector3(2.7f, -3.35f, 8.4f), new Vector3(.65f, .75f, .65f), brass);
        Shape("Fog-aware glass float", PrimitiveType.Sphere, new Vector3(2.4f, -2.3f, 5.2f), Vector3.one * .8f, glass);
        Shape("Rock rising from the seabed", PrimitiveType.Sphere, new Vector3(5f, -1.8f, 11f), new Vector3(6f, 5.7f, 5f), rock);

        Mesh grid = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "/WaterGrid.asset");
        Mesh volume = AssetDatabase.LoadAssetAtPath<Mesh>(Root + "/WaterVolumeBox.asset");
        var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh sphereMesh = sphere.GetComponent<MeshFilter>().sharedMesh;
        UnityEngine.Object.DestroyImmediate(sphere);
        tour.pool = Body("Bounded pool", grid, tour.planeStyles[0], WaterBody.Boundary.BoundedPlane,
            Vector3.zero, new Vector3(19f / grid.GetSubMesh(0).bounds.size.x, 1f, 19f / grid.GetSubMesh(0).bounds.size.z));
        tour.box = Body("Closed box", volume, tour.volumeStyles[0], WaterBody.Boundary.ConvexVolume,
            new Vector3(-11f, .4f, 0f), new Vector3(5.8f / volume.bounds.size.x, 3.8f / volume.bounds.size.y, 5f / volume.bounds.size.z));
        tour.sphere = Body("Closed sphere", sphereMesh, tour.volumeStyles[0], WaterBody.Boundary.ConvexVolume,
            new Vector3(-3.8f, -1.35f, 0f), Vector3.one * 4.25f);
        tour.sphere.gameObject.AddComponent<WaterCurvedSample>();
        tour.ocean = Body("Open ocean", grid, tour.planeStyles[0], WaterBody.Boundary.Ocean,
            Vector3.zero, Vector3.one);
        tour.ocean.GetComponent<MeshFilter>().sharedMesh = grid;
        tour.ocean.gameObject.AddComponent<WaterOceanGrid>().targetCamera = tour.viewCamera;
        tour.pool.bottomDepth = 4f;
        tour.pool.localCurrent = new Vector3(.14f, 0f, .2f);
        var zone = new GameObject("Local current").AddComponent<WaterCurrentZone>();
        zone.transform.position = new Vector3(-4f, -.7f, 5f);
        zone.size = new Vector3(5f, 3f, 5f);
        zone.body = tour.pool;
        zone.localVelocity = new Vector3(.19f, 0f, -.38f);

        tour.swimmer = new GameObject("Diver proxy").transform;
        tour.diverBubbles = Emitter("Diver bubbles", Vector3.zero, sphereMesh, bubbles, 0f, .02f);
        tour.diverBubbles.riseSpeed = .43f;
        tour.diverBubbles.spread = .036f;
        tour.seabedBubbles = Emitter("Optional seabed bubbles", new Vector3(1.8f, -3.5f, -1.6f),
            sphereMesh, bubbles, 0f, .04f);
        Limb("Torso", PrimitiveType.Capsule, new Vector3(0f, .28f, 0f), new Vector3(.57f, .65f, .36f), suit, tour.swimmer);
        Limb("Helmet", PrimitiveType.Sphere, new Vector3(0f, .91f, 0f), new Vector3(.44f, .47f, .43f), brass, tour.swimmer);
        Limb("Visor", PrimitiveType.Sphere, new Vector3(.04f, .91f, -.14f), new Vector3(.32f, .29f, .25f), visor, tour.swimmer);
        Limb("Air tank", PrimitiveType.Capsule, new Vector3(0f, .33f, .23f), new Vector3(.3f, .52f, .27f), brass, tour.swimmer);
        for (int side = -1; side <= 1; side += 2)
        {
            Limb("Arm", PrimitiveType.Capsule, new Vector3(side * .34f, .25f, -.04f), new Vector3(.19f, .43f, .2f), suit, tour.swimmer)
                .localRotation = Quaternion.Euler(30f, 0f, side * 20f);
            Limb("Leg", PrimitiveType.Capsule, new Vector3(side * .15f, -.53f, .045f), new Vector3(.24f, .5f, .23f), suit, tour.swimmer);
            Limb("Fin", PrimitiveType.Cube, new Vector3(side * .16f, -.99f, -.13f), new Vector3(.25f, .12f, .58f), brass, tour.swimmer);
        }
        tour.realisticPoolProfile = ShowcaseProfile();
        tour.floatMarker = Shape("Current marker", PrimitiveType.Sphere, new Vector3(-4f, .04f, 5f),
            new Vector3(.3f, .21f, .3f), brass).transform;
        tour.viewCamera.gameObject.AddComponent<WaterImmersionProbe>();
        tour.swimmer.gameObject.AddComponent<WaterImmersionProbe>();
        tour.Pose(0, 0f);
        EditorSceneManager.SaveScene(scene, SceneFile);
        AssetDatabase.SaveAssets();
    }

    public static void Capture()
    {
        if (!File.Exists(SceneFile)) Create();
        EditorSceneManager.OpenScene(SceneFile);
        var tour = UnityEngine.Object.FindAnyObjectByType<WaterUnderwaterShowcase>();
        if (!tour) throw new InvalidOperationException("Underwater showcase is missing.");
        Directory.CreateDirectory(Media);
        var profile = ScriptableObject.CreateInstance<WaterUnderwaterProfile>();
        var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        var frame = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        var feature = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline
            ? AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset").OfType<WaterUnderwaterFeature>().Single()
            : throw new InvalidOperationException("Expected the showcase URP pipeline.");
        try
        {
            tour.Pose(0, .04f);
            feature.SetActive(false);
            Render(tour, target, frame, 1f);
            Still("baseline-exterior", tour, target, frame, 1f);
            feature.SetActive(true);
            Render(tour, target, frame, 1f);
            Still("updated-exterior", tour, target, frame, 1f);
            tour.Pose(0, .46f);
            Still("01-waterline", tour, target, frame, 1.5f);
            tour.Pose(0, .89f);
            Still("01-underside", tour, target, frame, 2.8f);
            tour.Pose(1, .4f);
            tour.pool.profile = profile;
            profile.density = 0f;
            profile.sunlight = 0f;
            Still("02-depth-off", tour, target, frame, 2f);
            profile.density = .19f;
            Still("02-depth-on", tour, target, frame, 2f);
            tour.pool.profile = null;
            tour.Pose(2, .48f, interact: false);
            Still("03-caustics", tour, target, frame, 3.5f);
            tour.Pose(5, .38f);
            Still("04-rising-bubbles", tour, target, frame, .95f);
            tour.Pose(3, .375f);
            Still("05-closed-box", tour, target, frame, 2.3f);
            tour.Pose(3, .82f);
            Still("05-closed-sphere", tour, target, frame, 2.3f);
            tour.Pose(4, .58f);
            Still("05-open-ocean", tour, target, frame, 2.3f);
            for (int style = 0; style < Styles.Length; style++)
            {
                tour.Pose(0, .85f, style);
                Still("05-" + Styles[style], tour, target, frame, 2.1f);
            }
            if (!Environment.GetCommandLineArgs().Contains("-underwater-stills-only"))
            {
                Clip("01-first-dive", 96, tour, target, frame, (_, p) => tour.Pose(0, p));
                Clip("02-sunlight", 72, tour, target, frame, (_, p) => tour.Pose(1, p));
                Clip("03-caustic-receiver", 96, tour, target, frame, (_, p) => tour.Pose(2, p, interact: false));
                Clip("04-surface-disturbance", 96, tour, target, frame, (_, p) => tour.Pose(2, p));
                Clip("04-rising-bubbles", 88, tour, target, frame, (_, p) => tour.Pose(5, p));
                Clip("05-four-styles", 144, tour, target, frame, (i, _) => tour.Pose(0, (i % 36) / 35f, i / 36));
                Clip("06-release-reel", 180, tour, target, frame, (i, _) =>
                {
                    int shot = i / 36;
                    tour.Pose(shot == 3 ? 5 : shot == 4 ? 3 : shot, (i % 36) / 35f);
                });
            }
        }
        finally
        {
            tour.diverBubbles.Clear();
            tour.seabedBubbles.Clear();
            Shader.SetGlobalVector("_WaterCaptureClock", Vector4.zero);
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(profile);
            UnityEngine.Object.DestroyImmediate(frame);
            UnityEngine.Object.DestroyImmediate(target);
            feature.SetActive(true);
        }
    }

    public static void RebuildAndCapture()
    {
        Create();
        Capture();
    }

    static void Still(string name, WaterUnderwaterShowcase tour, RenderTexture target, Texture2D frame, float t)
    {
        Render(tour, target, frame, t);
        File.WriteAllBytes(Path.Combine(Media, name + ".png"), frame.EncodeToPNG());
    }

    static void Clip(string name, int frames, WaterUnderwaterShowcase tour, RenderTexture target, Texture2D frame,
        Action<int, float> pose)
    {
        const int fps = 24;
        var settings = new VideoTrackAttributes
        {
            width = (uint)target.width, height = (uint)target.height, frameRate = new MediaRational(fps),
            bitRateMode = VideoBitrateMode.High
        };
        using var encoder = new MediaEncoder(Path.Combine(Media, name + ".mp4"), settings);
        for (int i = 0; i < frames; i++)
        {
            Shader.SetGlobalVector("_WaterCaptureClock", new Vector4(1f, i / (float)fps, 0f, 0f));
            pose(i, i / (float)(frames - 1));
            Render(tour, target, frame, i / (float)fps);
            if (!encoder.AddFrame(frame)) throw new InvalidOperationException("Could not encode frame " + i + " of " + name);
        }
    }

    static void Render(WaterUnderwaterShowcase tour, RenderTexture target, Texture2D frame, float time)
    {
        Shader.SetGlobalVector("_WaterCaptureClock", new Vector4(1f, time, 0f, 0f));
        tour.AdvanceBubbles(time);
        RenderPipeline.SubmitRenderRequest(tour.viewCamera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
        RenderTexture.active = target;
        frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
        frame.Apply(false);
        RenderTexture.active = null;
    }

    static Material Preset(string style, string geometry) =>
        AssetDatabase.LoadAssetAtPath<Material>(Root + "/M_Water_" + style + "_" + geometry + ".mat");

    static WaterBubbleEmitter Emitter(string name, Vector3 position, Mesh mesh, Material material, float rate, float radius)
    {
        var emitter = new GameObject(name).AddComponent<WaterBubbleEmitter>();
        emitter.transform.position = position;
        emitter.bubbleMesh = mesh;
        emitter.bubbleMaterial = material;
        emitter.bubblesPerSecond = rate;
        emitter.radius = radius;
        emitter.playAutomatically = false;
        return emitter;
    }

    static WaterUnderwaterProfile ShowcaseProfile()
    {
        const string path = Root + "/UnderwaterRealisticShowcase.asset";
        var profile = AssetDatabase.LoadAssetAtPath<WaterUnderwaterProfile>(path);
        if (!profile)
        {
            profile = ScriptableObject.CreateInstance<WaterUnderwaterProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }
        profile.scattering = new Color(.042f, .22f, .28f);
        profile.density = .14f;
        profile.sunlight = .38f;
        profile.shafts = .19f;
        EditorUtility.SetDirty(profile);
        return profile;
    }

    static Material Surface(string name, Color color, float smoothness = .23f,
        string shaderName = "Universal Render Pipeline/Lit")
    {
        string path = Root + "/M_" + name.Replace(' ', '_') + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(Shader.Find(shaderName));
            AssetDatabase.CreateAsset(material, path);
        }
        if (material.HasProperty("_Tint")) material.SetColor("_Tint", color);
        else
        {
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    static GameObject Shape(string name, PrimitiveType type, Vector3 position, Vector3 size, Material material)
    {
        var shape = GameObject.CreatePrimitive(type);
        shape.name = name;
        UnityEngine.Object.DestroyImmediate(shape.GetComponent<Collider>());
        shape.transform.SetPositionAndRotation(position, Quaternion.identity);
        shape.transform.localScale = size;
        shape.GetComponent<Renderer>().sharedMaterial = material;
        return shape;
    }

    static Transform Limb(string name, PrimitiveType type, Vector3 position, Vector3 size, Material material, Transform parent)
    {
        var limb = Shape(name, type, position, size, material).transform;
        limb.SetParent(parent, false);
        return limb;
    }

    static WaterBody Body(string name, Mesh mesh, Material material, WaterBody.Boundary geometry, Vector3 pos, Vector3 scale)
    {
        var water = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        water.transform.position = pos;
        water.transform.localScale = scale;
        water.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = water.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        var body = water.AddComponent<WaterBody>();
        body.geometry = geometry;
        if (geometry == WaterBody.Boundary.ConvexVolume) water.layer = 30;
        return body;
    }
}
