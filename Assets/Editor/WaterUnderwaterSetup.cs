using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class WaterUnderwaterSetup
{
    [MenuItem("Water/Enable Underwater on Active URP Renderer")]
    public static void Install()
    {
        var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (!pipeline) throw new InvalidOperationException("Select a URP pipeline before enabling underwater.");
        var renderers = new SerializedObject(pipeline).FindProperty("m_RendererDataList");
        var boundary = Shader.Find("Hidden/Water/UnderwaterBoundary");
        var composite = Shader.Find("Hidden/Water/UnderwaterComposite");
        if (!boundary || !composite)
            throw new InvalidOperationException("Import the underwater shaders before running setup.");
        var targets = Enumerable.Range(0, renderers.arraySize)
            .Select(i => renderers.GetArrayElementAtIndex(i).objectReferenceValue)
            .OfType<UniversalRendererData>().ToArray();
        if (targets.Length == 0) throw new InvalidOperationException("The active URP asset has no Universal Renderer.");
        Undo.RecordObject(pipeline, "Enable water camera textures");
        pipeline.supportsCameraDepthTexture = true;
        pipeline.supportsCameraOpaqueTexture = true;
        EditorUtility.SetDirty(pipeline);
        foreach (var renderer in targets) InstallOn(renderer, boundary, composite);
        AssetDatabase.SaveAssets();
    }

    static void InstallOn(UniversalRendererData renderer, Shader boundary, Shader composite)
    {
        Undo.RecordObject(renderer, "Enable underwater rendering");
        var feature = renderer.rendererFeatures.OfType<WaterUnderwaterFeature>().FirstOrDefault();
        if (!feature)
        {
            feature = ScriptableObject.CreateInstance<WaterUnderwaterFeature>();
            feature.name = "Water underwater rendering";
            AssetDatabase.AddObjectToAsset(feature, renderer);
            Undo.RegisterCreatedObjectUndo(feature, "Create underwater renderer feature");
            renderer.rendererFeatures.Add(feature);
        }
        var data = new SerializedObject(feature);
        data.FindProperty("boundaryShader").objectReferenceValue = boundary;
        data.FindProperty("compositeShader").objectReferenceValue = composite;
        data.ApplyModifiedProperties();
        feature.SetActive(true);
        var rendererData = new SerializedObject(renderer);
        var map = rendererData.FindProperty("m_RendererFeatureMap");
        map.arraySize = renderer.rendererFeatures.Count;
        for (int i = 0; i < map.arraySize; i++)
        {
            if (renderer.rendererFeatures[i] &&
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i], out _, out long fileId))
                map.GetArrayElementAtIndex(i).longValue = fileId;
        }
        rendererData.ApplyModifiedPropertiesWithoutUndo();
        feature.Create();
        renderer.SetDirty();
        EditorUtility.SetDirty(feature);
        EditorUtility.SetDirty(renderer);
    }
}
