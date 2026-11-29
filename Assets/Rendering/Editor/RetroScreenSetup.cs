using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Editor-only helper. The first time Unity loads it, it adds the RetroScreen effect to every
// URP renderer in the project (PC_Renderer and Mobile_Renderer), so the whole game uses it.
//
// To turn the effect off: select Assets/Settings/PC_Renderer and untick "Retro Screen".
// To add it again later: menu Tools > Retro Screen > Add To Renderers.
[InitializeOnLoad]
public static class RetroScreenSetup
{
    const string MaterialPath = "Assets/Rendering/RetroScreen.mat";
    const string FeatureName = "Retro Screen";
    const string DoneKey = "TallaghtKnights.RetroScreenSetupDone";

    static RetroScreenSetup()
    {
        // Only do this automatically once, so if you remove the effect it stays removed.
        if (EditorPrefs.GetBool(DoneKey, false)) return;

        // Wait until Unity has finished loading before touching assets.
        EditorApplication.delayCall += () =>
        {
            if (AddToAllRenderers())
                EditorPrefs.SetBool(DoneKey, true);
        };
    }

    [MenuItem("Tools/Retro Screen/Add To Renderers")]
    static void AddFromMenu()
    {
        AddToAllRenderers();
    }

    // Returns true if the material was found (so setup could run).
    static bool AddToAllRenderers()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null) return false;

        // Find every URP renderer asset in the project.
        foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            UniversalRendererData renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (renderer == null || HasEffect(renderer, material)) continue;

            // Create a "Full Screen Pass" feature that draws our material over the whole screen.
            var feature = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
            feature.name = FeatureName;
            feature.passMaterial = material;
            feature.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.AfterRenderingPostProcessing;

            // Save it inside the renderer asset and add it to the renderer's feature list.
            AssetDatabase.AddObjectToAsset(feature, renderer);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);

            var serialized = new SerializedObject(renderer);
            SerializedProperty features = serialized.FindProperty("m_RendererFeatures");
            SerializedProperty map = serialized.FindProperty("m_RendererFeatureMap");

            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            serialized.ApplyModifiedProperties();

            EditorUtility.SetDirty(renderer);
            Debug.Log($"[RetroScreen] Added the retro screen effect to {path}");
        }

        AssetDatabase.SaveAssets();
        return true;
    }

    static bool HasEffect(UniversalRendererData renderer, Material material)
    {
        foreach (ScriptableRendererFeature f in renderer.rendererFeatures)
        {
            if (f is FullScreenPassRendererFeature fullScreen && fullScreen.passMaterial == material)
                return true;
        }
        return false;
    }
}
