using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

public sealed class WaterUnderwaterFeature : ScriptableRendererFeature
{
    public enum View { Beauty, EntryAndExit, Distance, ExitNormals }

    [SerializeField] Shader boundaryShader;
    [SerializeField] Shader compositeShader;
    public View debugView;

    Material boundaryMaterial;
    Material compositeMaterial;
    UnderwaterPass pass;

    internal static readonly int Active = Shader.PropertyToID("_WaterUnderwaterActive");

    public override void Create()
    {
        CoreUtils.Destroy(boundaryMaterial);
        CoreUtils.Destroy(compositeMaterial);
        if (!boundaryShader) boundaryShader = Shader.Find("Hidden/Water/UnderwaterBoundary");
        if (!compositeShader) compositeShader = Shader.Find("Hidden/Water/UnderwaterComposite");
        if (!boundaryShader || !compositeShader) return;
        boundaryMaterial = CoreUtils.CreateEngineMaterial(boundaryShader);
        compositeMaterial = CoreUtils.CreateEngineMaterial(compositeShader);
        pass = new UnderwaterPass(boundaryMaterial, compositeMaterial)
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents,
            requiresIntermediateTexture = true
        };
        pass.ConfigureInput(ScriptableRenderPassInput.Depth);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(boundaryMaterial);
        CoreUtils.Destroy(compositeMaterial);
        pass = null;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        var camera = renderingData.cameraData;
        if (pass == null || camera.renderType != CameraRenderType.Base ||
            camera.camera.orthographic || camera.camera.stereoEnabled ||
            (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView))
            return;

        if (pass.Prepare(camera.camera, debugView)) renderer.EnqueuePass(pass);
    }

    sealed class UnderwaterPass : ScriptableRenderPass
    {
        static readonly int Entry = Shader.PropertyToID("_WaterEntry");
        static readonly int Exit = Shader.PropertyToID("_WaterExit");
        static readonly int Segment = Shader.PropertyToID("_WaterUnderwaterSegment");
        static readonly int Medium = Shader.PropertyToID("_WaterUnderwaterMedium");
        static readonly int UnderwaterColor = Shader.PropertyToID("_WaterUnderwaterSceneColor");
        static readonly string[] FloatProperties =
        {
            "_Swell_Height", "_Swell_Length", "_Swell_Speed",
            "_Wave_1_Scale", "_Wave_1_Height", "_Wave_1_Speed",
            "_Wave_2_Scale", "_Wave_2_Height", "_Wave_2_Speed"
        };

        readonly Material boundaryMaterial;
        readonly Material compositeMaterial;
        readonly List<BodyDraw> bodies = new List<BodyDraw>();

        sealed class BodyDraw
        {
            public Mesh mesh;
            public Matrix4x4 matrix;
            public MaterialPropertyBlock props;
        }

        sealed class BoundaryData
        {
            public BodyDraw body;
            public Material material;
            public int index;
        }

        sealed class CompositeData
        {
            public BodyDraw body;
            public Material material;
            public TextureHandle color, entry, exit;
        }

        sealed class PublishData
        {
            public TextureHandle color;
        }

        public UnderwaterPass(Material boundaryMaterial, Material compositeMaterial)
        {
            this.boundaryMaterial = boundaryMaterial;
            this.compositeMaterial = compositeMaterial;
        }

        public bool Prepare(Camera camera, View view)
        {
            bodies.Clear();
            foreach (var body in WaterBody.Active)
            {
                if (!body.Ready || (camera.cullingMask & (1 << body.gameObject.layer)) == 0) continue;
                var source = body.Material;
                var props = body.GetDrawProperties();
                foreach (var name in FloatProperties)
                {
                    int id = Shader.PropertyToID(name);
                    props.SetFloat(id, WaterBody.ReadFloat(props, source, id));
                }

                var bounds = body.LocalBounds;
                var inverse = body.transform.worldToLocalMatrix;
                var cameraLocal = inverse.MultiplyPoint3x4(camera.transform.position);
                float reach = NearPlaneReach(camera, inverse, cameraLocal);
                float swell = props.GetFloat("_Swell_Height");
                float textureHeight = Mathf.Abs(props.GetFloat("_Wave_1_Height") * props.GetFloat("_Wave_2_Height"));
                float safety = reach + body.MaximumDisplacement(swell, textureHeight);
                var min = bounds.min;
                var max = bounds.max;
                if (body.geometry != WaterBody.Boundary.ConvexVolume)
                {
                    min.y = bounds.center.y - body.bottomDepth;
                    max.y = bounds.center.y;
                }
                if (cameraLocal.y > max.y + safety) continue;
                if (body.geometry != WaterBody.Boundary.Ocean &&
                    (cameraLocal.y < min.y - safety || cameraLocal.x < min.x - safety || cameraLocal.x > max.x + safety ||
                     cameraLocal.z < min.z - safety || cameraLocal.z > max.z + safety)) continue;

                CopyVector(props, source, "_Wave_1_Direction");
                CopyVector(props, source, "_Wave_2_Direction");
                CopyVector(props, source, "_Surface_Foam_Direction");
                CopyTexture(props, source, "_Water_Map", Texture2D.blackTexture);
                CopyTexture(props, source, "_Water_Normal", Texture2D.normalTexture);
                CopyTexture(props, source, "_Caustics_Atlas", Texture2D.blackTexture);
                float style = ReadFloat(props, source, "_Style");
                float useRefraction = ReadFloat(props, source, "_Enable_Refraction");
                float refraction = useRefraction * ReadFloat(props, source, "_Refraction_Strength");
                float caustic = ReadFloat(props, source, "_Enable_Caustics") * ReadFloat(props, source, "_Caustics_Strength");
                var profile = body.profile;
                var tint = profile ? profile.scattering : (source.HasProperty("_Deep_Color")
                    ? source.GetColor("_Deep_Color") * 2f : new Color(.035f, .23f, .29f));
                float density = profile ? profile.density : ReadFloat(props, source, "_Depth_Density") * .5f;
                props.SetFloat("_WaterBoundaryKind", (int)body.geometry);
                props.SetMatrix("_WaterWorldToLocal", inverse);
                props.SetVector("_WaterMin", min);
                props.SetVector("_WaterMax", max);
                props.SetVector("_WaterScattering", new Vector4(tint.r, tint.g, tint.b, density));
                props.SetVector("_WaterOptics", new Vector4(profile ? profile.visibilityLimit : 80f,
                    profile ? profile.sunlight : .3f, profile ? profile.shafts : 0f, profile ? profile.indexOfRefraction : 1.333f));
                props.SetVector("_WaterCaustic", new Vector4(caustic,
                    ReadFloat(props, source, "_Caustics_Scale"), ReadFloat(props, source, "_Caustics_Speed"),
                    ReadFloat(props, source, "_Caustics_Fade_Depth")));
                props.SetVector("_WaterSettings", new Vector4((int)body.geometry,
                    body.geometry == WaterBody.Boundary.ConvexVolume ? body.SignedDepth(cameraLocal, WaterBody.Clock) : 0f, swell, style));
                props.SetVector("_WaterWave", new Vector4(props.GetFloat("_Swell_Length"), props.GetFloat("_Swell_Speed"),
                    refraction * 2f, (int)view));
                var grid = body.geometry == WaterBody.Boundary.Ocean ? body.GetComponent<WaterOceanGrid>() : null;
                props.SetVector("_WaterSurfaceDetail", new Vector4(ReadFloat(props, source, "_Normal_Strength"),
                    ReadFloat(props, source, "_Volume_Normal_Tiling"), grid ? grid.uvPerUnit : .1f,
                    ReadFloat(props, source, "_Foam_Bump_Strength")));
                props.SetVector("_WaterFoam", new Vector4(
                    ReadFloat(props, source, "_Enable_Surface_Foam") * ReadFloat(props, source, "_Surface_Foam_Amount"),
                    ReadFloat(props, source, "_Surface_Foam_Intensity"),
                    ReadFloat(props, source, "_Surface_Foam_Scale"), ReadFloat(props, source, "_Surface_Foam_Speed")));
                props.SetVector("_WaterFoamShape", new Vector4(ReadFloat(props, source, "_Surface_Foam_Stretch"),
                    ReadFloat(props, source, "_Foam_Intensity"), ReadFloat(props, source, "_Foam_Opacity"),
                    ReadFloat(props, source, "_Foam_Bubble_Scale")));
                props.SetVector("_WaterCrest", new Vector4(ReadFloat(props, source, "_Crest_Foam_Start"),
                    ReadFloat(props, source, "_Crest_Foam_Full"), ReadFloat(props, source, "_Detail_Strength"),
                    ReadFloat(props, source, "_Enable_Crest_Foam") * ReadFloat(props, source, "_Crest_Strength")));
                props.SetFloat("_WaterDetailScale", ReadFloat(props, source, "_Detail_Scale"));
                if (source.HasProperty("_Foam_Color")) props.SetColor("_WaterFoamColor", source.GetColor("_Foam_Color"));
                bodies.Add(new BodyDraw { mesh = body.Mesh, matrix = body.transform.localToWorldMatrix, props = props });
            }
            return bodies.Count != 0;
        }

        static float NearPlaneReach(Camera camera, Matrix4x4 inverse, Vector3 cameraLocal)
        {
            float reach = 0;
            for (int i = 0; i < 4; i++)
            {
                var corner = camera.ViewportToWorldPoint(new Vector3(i % 2, i / 2, camera.nearClipPlane));
                var delta = inverse.MultiplyPoint3x4(corner) - cameraLocal;
                reach = Mathf.Max(reach, delta.magnitude);
            }
            return reach;
        }

        static float ReadFloat(MaterialPropertyBlock props, Material source, string name)
        {
            return WaterBody.ReadFloat(props, source, Shader.PropertyToID(name));
        }

        static void CopyVector(MaterialPropertyBlock props, Material source, string name)
        {
            int id = Shader.PropertyToID(name);
            if (!props.HasVector(id) && source.HasProperty(id)) props.SetVector(id, source.GetVector(id));
        }

        static void CopyTexture(MaterialPropertyBlock props, Material source, string name, Texture fallback)
        {
            int id = Shader.PropertyToID(name);
            var texture = props.HasTexture(id) ? props.GetTexture(id) : source.HasProperty(id) ? source.GetTexture(id) : null;
            props.SetTexture(id, texture ? texture : fallback);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
            var camera = frameData.Get<UniversalCameraData>();
            var descriptor = camera.cameraTargetDescriptor;
            descriptor.msaaSamples = 1;
            descriptor.bindMS = false;
            descriptor.depthStencilFormat = GraphicsFormat.None;
            descriptor.depthBufferBits = 0;
            var source = resources.activeColorTexture;
            var color = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor, "Underwater colour", false);
            graph.AddBlitPass(source, color, Vector2.one, Vector2.zero, passName: "Copy colour for underwater");
            descriptor.graphicsFormat = GraphicsFormat.R32G32B32A32_SFloat;
            var segment = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor, "Underwater optical segment", true);
            descriptor.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            var medium = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor, "Underwater optical medium", true);
            descriptor.graphicsFormat = GraphicsFormat.R32G32B32A32_SFloat;

            foreach (var body in bodies)
            {
                var entry = CaptureBoundary(graph, descriptor, body, 0);
                var exit = CaptureBoundary(graph, descriptor, body, 1);
                using var builder = graph.AddRasterRenderPass<CompositeData>("Shade underwater", out var data);
                data.body = body;
                data.material = compositeMaterial;
                data.color = source;
                data.entry = entry;
                data.exit = exit;
                builder.UseTexture(source);
                builder.UseTexture(entry);
                builder.UseTexture(exit);
                builder.UseTexture(resources.cameraDepthTexture);
                if (resources.mainShadowsTexture.IsValid()) builder.UseTexture(resources.mainShadowsTexture);
                builder.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachment(segment, 1, AccessFlags.ReadWrite);
                builder.SetRenderAttachment(medium, 2, AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (CompositeData input, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalTexture(Entry, input.entry);
                    context.cmd.SetGlobalTexture(Exit, input.exit);
                    input.body.props.SetVector("_BlitScaleBias", new Vector4(1, 1, 0, 0));
                    context.cmd.SetGlobalTexture("_BlitTexture", input.color);
                    context.cmd.DrawProcedural(Matrix4x4.identity, input.material, 0, MeshTopology.Triangles, 3, 1, input.body.props);
                });
            }

            using (var builder = graph.AddRasterRenderPass<PublishData>("Publish underwater colour and fog", out var data))
            {
                data.color = color;
                builder.UseTexture(color);
                builder.UseTexture(segment);
                builder.UseTexture(medium);
                builder.SetRenderAttachment(source, 0, AccessFlags.Write);
                builder.SetGlobalTextureAfterPass(segment, Segment);
                builder.SetGlobalTextureAfterPass(medium, Medium);
                builder.SetGlobalTextureAfterPass(color, UnderwaterColor);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PublishData input, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, input.color, new Vector4(1, 1, 0, 0), 0f, false);
                    context.cmd.SetGlobalFloat(Active, 1f);
                });
            }
        }

        TextureHandle CaptureBoundary(RenderGraph graph, RenderTextureDescriptor descriptor, BodyDraw body, int index)
        {
            string name = index == 0 ? "Water entry" : "Water exit";
            var texture = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor, name, true);
            descriptor.graphicsFormat = GraphicsFormat.None;
            descriptor.depthStencilFormat = GraphicsFormat.D32_SFloat;
            var depth = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor, name + " Z", true);
            using var builder = graph.AddRasterRenderPass<BoundaryData>(name, out var data);
            data.body = body;
            data.material = boundaryMaterial;
            data.index = index;
            builder.SetRenderAttachment(texture, 0, AccessFlags.Write);
            builder.SetRenderAttachmentDepth(depth, AccessFlags.Write);
            builder.SetRenderFunc(static (BoundaryData input, RasterGraphContext context) =>
            {
                for (int submesh = 0; submesh < input.body.mesh.subMeshCount; submesh++)
                    context.cmd.DrawMesh(input.body.mesh, input.body.matrix, input.material, submesh, input.index, input.body.props);
            });
            return texture;
        }

        public override void OnCameraCleanup(CommandBuffer command)
        {
            command.SetGlobalFloat(Active, 0f);
        }
    }
}
