using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using Unity.XR.Oculus;

namespace OrbitalCourier.Editor
{
    public static class ProjectTools
    {
        public const string ScenePath = "Assets/Scenes/Flight.unity";

        [MenuItem("Orbital Courier/Create flight scene")]
        public static void CreateScene()
        {
            if (File.Exists(ScenePath))
                EditorSceneManager.OpenScene(ScenePath);
            else
            {
                Directory.CreateDirectory("Assets/Scenes");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Orbital Courier", typeof(FlightGame));
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            // Для графики, создаваемой во время игры, явно включаем шейдеры в сборку
            var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var shaders = graphics.FindProperty("m_AlwaysIncludedShaders");
            foreach (string name in new[] { "Standard", "Unlit/Color" })
            {
                var shader = Shader.Find(name);
                if (!shader) throw new Exception("Missing shader: " + name);
                bool exists = false;
                for (int i = 0; i < shaders.arraySize; i++)
                    if (shaders.GetArrayElementAtIndex(i).objectReferenceValue == shader) exists = true;
                if (!exists)
                {
                    int i = shaders.arraySize; shaders.InsertArrayElementAtIndex(i);
                    shaders.GetArrayElementAtIndex(i).objectReferenceValue = shader;
                }
            }
            graphics.ApplyModifiedPropertiesWithoutUndo();
            PlayerSettings.companyName = "OrbitalCourier";
            PlayerSettings.productName = "Orbital Courier";
            PlayerSettings.defaultScreenWidth = 1600; PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = false;
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Orbital Courier/Build Windows")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/OrbitalCourier.exe");

        [MenuItem("Orbital Courier/Build Windows Quest (Oculus)")]
        public static void BuildWindowsQuest() => Build(BuildTarget.StandaloneWindows64, "Builds/WindowsQuest/OrbitalCourier.exe", true);

        [MenuItem("Orbital Courier/Build Linux")]
        public static void BuildLinux() => Build(BuildTarget.StandaloneLinux64, "Builds/Linux/OrbitalCourier.x86_64");

        private static void Build(BuildTarget target, string path, bool quest = false)
        {
            if (Application.unityVersion != "6000.3.10f1")
                throw new Exception("Use Unity 6000.3.10f1 for this project.");
            var defines = PlayerSettings.GetScriptingDefineSymbols(UnityEditor.Build.NamedBuildTarget.Standalone).Split(';');
            // В OpenXR 1.16.1 для настройки контроллеров Touch в FinishSetup необходим StickControl
            // Тип данных позы должен соответствовать версии Input System в проекте
            foreach (string define in new[] { "USE_STICK_CONTROL_THUMBSTICKS", "USE_INPUT_SYSTEM_POSE_CONTROL" })
                if (Array.IndexOf(defines, define) < 0)
                    throw new Exception("Missing Standalone scripting define: " + define + ". Restore the project settings and let Unity recompile before building.");
            if (EditorUserBuildSettings.activeBuildTarget != target
                && !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, target))
                throw new Exception("Select the build target first; in batch mode pass -buildTarget Win64 or Linux64.");
            CreateScene();
            if (target == BuildTarget.StandaloneWindows64)
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.Direct3D11 });
            }
            ConfigureXr(target == BuildTarget.StandaloneWindows64, quest);
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath }, locationPathName = path, target = target,
                    options = BuildOptions.Development
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new Exception("Build failed: " + report.summary.result);
                Debug.Log("COURIER_BUILD_OK " + path);
            }
            finally
            {
                // Возвращаем настройки для обычного запуска в редакторе на Linux
                // Настройки загрузчика для Windows к этому моменту уже записаны в сборку
                ConfigureXr(false);
            }
        }

        public static void ConfigureWindowsXr() => ConfigureXr(true);
        public static void ConfigureMonitorMode() => ConfigureXr(false);

        private static void ConfigureXr(bool windows, bool quest = false)
        {
            const string path = "Assets/XR/XRGeneralSettings.asset";
            Directory.CreateDirectory("Assets/XR");
            AssetDatabase.Refresh();
            var settings = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(path);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(settings, path);
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);
            if (!settings.HasManagerSettingsForBuildTarget(BuildTargetGroup.Standalone))
                settings.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
            var general = settings.SettingsForBuildTarget(BuildTargetGroup.Standalone);
            general.InitManagerOnStart = false;
            general.Manager.automaticLoading = false;
            general.Manager.automaticRunning = false;
            const string openxr = "UnityEngine.XR.OpenXR.OpenXRLoader";
            const string oculus = "Unity.XR.Oculus.OculusLoader";
            // Первый загрузчик определяет начальную настройку нативной подсистемы ещё до запуска кода C#
            // Поэтому для каждого поставщика XR создаём отдельную сборку
            XRPackageMetadataStore.RemoveLoader(general.Manager, openxr, BuildTargetGroup.Standalone);
            XRPackageMetadataStore.RemoveLoader(general.Manager, oculus, BuildTargetGroup.Standalone);
            if (windows)
            {
                string loader = quest ? oculus : openxr;
                if (!XRPackageMetadataStore.AssignLoader(general.Manager, loader, BuildTargetGroup.Standalone))
                    throw new Exception("Cannot assign XR loader: " + loader);
                if (general.Manager.activeLoaders.Count != 1)
                    throw new Exception("Expected exactly one XR provider in the player");
                if (quest)
                {
                    const string key = "Unity.XR.Oculus.Settings";
                    if (!EditorBuildSettings.TryGetConfigObject<OculusSettings>(key, out var xr) || !xr)
                    {
                        const string settingsPath = "Assets/XR/Settings/Oculus Settings.asset";
                        xr = AssetDatabase.LoadAssetAtPath<OculusSettings>(settingsPath);
                        if (!xr)
                        {
                            Directory.CreateDirectory("Assets/XR/Settings");
                            AssetDatabase.Refresh();
                            xr = ScriptableObject.CreateInstance<OculusSettings>();
                            AssetDatabase.CreateAsset(xr, settingsPath);
                        }
                        EditorBuildSettings.AddConfigObject(key, xr, true);
                    }
                    xr.m_StereoRenderingModeDesktop = OculusSettings.StereoRenderingModeDesktop.MultiPass;
                    xr.SharedDepthBuffer = true;
                    xr.DashSupport = true;
                    EditorUtility.SetDirty(xr);
                }
                else
                {
                    var xr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
                    xr.renderMode = OpenXRSettings.RenderMode.MultiPass;
                    var touch = xr.GetFeature<OculusTouchControllerProfile>();
                    if (touch != null) { touch.enabled = true; EditorUtility.SetDirty(touch); }
                    EditorUtility.SetDirty(xr);
                }
            }
            EditorUtility.SetDirty(general); EditorUtility.SetDirty(general.Manager); EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
        }
    }
}
