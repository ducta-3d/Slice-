using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SliceDemo.Editor
{
    [InitializeOnLoad]
    public static class SliceDemoSetup
    {
        private const string MeshPath = "Assets/_Base/Mesh/M_Watermelon.fbx";
        private const string OrangeMeshPath = "Assets/_Base/Mesh/M_orange.fbx";
        private const string PrefabPath = "Assets/Prefabs/Watermelon.prefab";
        private const string OrangePrefabPath = "Assets/Prefabs/Orange.prefab";
        private const string ScenePath = "Assets/Scenes/SliceGameplay.unity";
        private const string OuterMatPath = "Assets/Materials/Mat_WatermelonOuter.mat";
        private const string InnerMatPath = "Assets/Materials/Mat_WatermelonInner.mat";
        private const string OrangeOuterMatPath = "Assets/Materials/Mat_OrangeOuter.mat";
        private const string OrangeInnerMatPath = "Assets/Materials/Mat_OrangeInner.mat";
        private const string TableMatPath = "Assets/Materials/Mat_Table.mat";
        private const string UrpAssetPath = "Assets/Settings/URP_Asset.asset";
        private const string UrpRendererPath = "Assets/Settings/URP_Renderer.asset";

        static SliceDemoSetup()
        {
            EditorApplication.delayCall += EnsureProjectSetup;
        }

        private static void EnsureProjectSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            EnsureUrpConfigured();
            EnsureCustomMeshAssigned();
            EnsureSceneHasCameraOrbitAndOrange();
        }

        private static void EnsureSceneHasCameraOrbitAndOrange()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != ScenePath) return;

            bool dirty = false;
            Camera cam = Camera.main;
            if (cam != null && cam.GetComponent<CameraOrbitZoom>() == null)
            {
                cam.gameObject.AddComponent<CameraOrbitZoom>();
                dirty = true;
            }

            GameObject orangePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OrangePrefabPath);
            if (orangePrefab != null && GameObject.Find("Orange") == null)
            {
                GameObject melon = GameObject.Find("Watermelon");
                if (melon != null)
                {
                    melon.transform.position = new Vector3(-0.75f, 0.75f, 0f);
                }

                GameObject orange = (GameObject)PrefabUtility.InstantiatePrefab(orangePrefab);
                orange.transform.position = new Vector3(0.75f, 0.75f, 0f);
                orange.transform.eulerAngles = new Vector3(0f, -15f, 0f);
                dirty = true;
            }

            SliceController controller = Object.FindFirstObjectByType<SliceController>();
            if (controller != null && orangePrefab != null && controller.orangePrefab != orangePrefab)
            {
                controller.orangePrefab = orangePrefab;
                controller.spawnPosition = new Vector3(-0.75f, 0.75f, 0f);
                controller.orangeSpawnPosition = new Vector3(0.75f, 0.75f, 0f);
                EditorUtility.SetDirty(controller);
                dirty = true;
            }

            if (dirty)
            {
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[SliceDemo] Updated SliceGameplay.unity with CameraOrbitZoom and Orange.");
            }
        }

        private static void EnsureUrpConfigured()
        {
            var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(UrpRendererPath);

            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, UrpRendererPath);
                AssetDatabase.SaveAssets();
            }

            if (urpAsset != null)
            {
                var so = new SerializedObject(urpAsset);
                var listProp = so.FindProperty("m_RendererDataList");
                var defaultIdxProp = so.FindProperty("m_DefaultRendererIndex");
                if (listProp != null)
                {
                    if (listProp.arraySize == 0)
                        listProp.InsertArrayElementAtIndex(0);

                    var elem = listProp.GetArrayElementAtIndex(0);
                    if (elem.objectReferenceValue != rendererData)
                    {
                        elem.objectReferenceValue = rendererData;
                        if (defaultIdxProp != null) defaultIdxProp.intValue = 0;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(urpAsset);
                        AssetDatabase.SaveAssets();
                    }
                }

                if (GraphicsSettings.defaultRenderPipeline != urpAsset)
                {
                    GraphicsSettings.defaultRenderPipeline = urpAsset;
                }
            }
        }

        private static void EnsureCustomMeshAssigned()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            EnsureFruitPrefab(MeshPath, PrefabPath, OuterMatPath, InnerMatPath, 1.15f);
            EnsureFruitPrefab(OrangeMeshPath, OrangePrefabPath, OrangeOuterMatPath, OrangeInnerMatPath, 0.82f);
        }

        private static void EnsureFruitPrefab(string meshPath, string prefabPath, string outerMatPath, string innerMatPath, float targetSize)
        {
            Mesh customMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (customMesh == null) return;

            ModelImporter importer = AssetImporter.GetAtPath(meshPath) as ModelImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                customMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;

            MeshFilter pfMf = prefab.GetComponent<MeshFilter>();
            if (pfMf != null && pfMf.sharedMesh == customMesh)
                return;

            ConfigurePrefabWithCustomMesh(meshPath, customMesh, prefabPath, outerMatPath, innerMatPath, targetSize);
        }

        [MenuItem("Tools/Slice Demo/Apply M_Watermelon & Rebuild Scene")]
        public static void ApplyAndRebuild()
        {
            EnsureFruitPrefab(MeshPath, PrefabPath, OuterMatPath, InnerMatPath, 1.15f);
            EnsureFruitPrefab(OrangeMeshPath, OrangePrefabPath, OrangeOuterMatPath, OrangeInnerMatPath, 0.82f);
            RebuildDemoScene();
        }

        private static void ConfigurePrefabWithCustomMesh(
            string meshPath,
            Mesh customMesh,
            string prefabPath,
            string outerMatPath,
            string innerMatPath,
            float targetSize)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                MeshFilter mf = root.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = customMesh;

                MeshCollider col = root.GetComponent<MeshCollider>();
                if (col != null)
                {
                    col.convex = true;
                    col.sharedMesh = customMesh;
                }

                MeshRenderer mr = root.GetComponent<MeshRenderer>();
                Material outerMat = AssetDatabase.LoadAssetAtPath<Material>(outerMatPath);
                if (mr != null && outerMat != null)
                {
                    mr.sharedMaterial = outerMat;
                }

                SliceableObject sliceable = root.GetComponent<SliceableObject>();
                Material innerMat = AssetDatabase.LoadAssetAtPath<Material>(innerMatPath);
                if (sliceable != null && innerMat != null)
                {
                    sliceable.innerMaterial = innerMat;
                }

                // Auto-normalize scale so the fruit fits nicely on the table
                Vector3 size = customMesh.bounds.size;
                float maxDim = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                if (maxDim > 0.0001f)
                {
                    float scaleFactor = targetSize / maxDim;
                    root.transform.localScale = Vector3.one * scaleFactor;
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log($"[SliceDemo] Assigned {customMesh.name} (bounds={size}, scale={root.transform.localScale}) to {prefabPath}.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [MenuItem("Tools/Slice Demo/Rebuild Demo Scene")]
        public static void RebuildDemoScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.transform.position = new Vector3(0f, 2.15f, -3.2f);
                cam.transform.eulerAngles = new Vector3(28f, 0f, 0f);
                cam.fieldOfView = 45f;
                if (cam.GetComponent<CameraOrbitZoom>() == null)
                    cam.gameObject.AddComponent<CameraOrbitZoom>();
            }

            GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "WoodenTable";
            table.transform.position = new Vector3(0f, -0.15f, 0f);
            table.transform.localScale = new Vector3(6f, 0.3f, 4f);
            Material tableMat = AssetDatabase.LoadAssetAtPath<Material>(TableMatPath);
            if (tableMat != null) table.GetComponent<MeshRenderer>().sharedMaterial = tableMat;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            GameObject melon = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab)
                : new GameObject("Watermelon");
            melon.transform.position = new Vector3(-0.75f, 0.75f, 0f);
            melon.transform.eulerAngles = new Vector3(0f, 20f, 0f);

            GameObject orangePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(OrangePrefabPath);
            if (orangePrefab != null)
            {
                GameObject orange = (GameObject)PrefabUtility.InstantiatePrefab(orangePrefab);
                orange.transform.position = new Vector3(0.75f, 0.75f, 0f);
                orange.transform.eulerAngles = new Vector3(0f, -15f, 0f);
            }

            GameObject gm = new GameObject("GameManager");
            var controller = gm.AddComponent<SliceController>();
            controller.mainCamera = cam;
            controller.defaultInnerMaterial = AssetDatabase.LoadAssetAtPath<Material>(InnerMatPath);
            controller.watermelonPrefab = prefab;
            controller.spawnPosition = new Vector3(-0.75f, 0.75f, 0f);
            controller.orangePrefab = orangePrefab;
            controller.orangeSpawnPosition = new Vector3(0.75f, 0.75f, 0f);

            var ui = gm.AddComponent<GameUI>();
            ui.sliceController = controller;

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[SliceDemo] Rebuilt Assets/Scenes/SliceGameplay.unity successfully.");
        }
    }
}
