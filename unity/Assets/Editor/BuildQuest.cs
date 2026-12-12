using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BlockBuilder.EditorTools
{
    /// <summary>
    /// Sets the project up for Quest and builds the APK, with no clicks in the
    /// editor, so GitHub Actions can build it from a clean checkout:
    /// player settings, OpenXR with Meta's features, the scene (Meta's camera
    /// rig with its hand and controller interactors, and the diorama with the
    /// Interaction SDK's grab), then the build.
    ///
    /// Meta's and Unity's XR types are reached by name (reflection), so a
    /// renamed type is logged and skipped instead of stopping the compile, and
    /// one run reports every problem at once. Every line it logs starts with
    /// "BB-BUILD" (grep the Unity log for it).
    /// </summary>
    public static class BuildQuest
    {
        const string ScenePath = "Assets/Scenes/Main.unity";
        const string BlocksMaterialPath = "Assets/Materials/Blocks.mat";
        const string FloorMaterialPath = "Assets/Materials/Floor.mat";
        const string XRSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        const string XRSettingsKey = "com.unity.xr.management.loader_settings";
        const string PackageName = "io.github.bubbagum88.blockbuilder";

        static readonly List<string> problems = new List<string>();

        static void Log(string msg) => Debug.Log("BB-BUILD " + msg);

        static void Problem(string msg)
        {
            problems.Add(msg);
            Debug.LogWarning("BB-BUILD PROBLEM " + msg);
        }

        /// <summary>Entry point for GitHub Actions (game-ci buildMethod).</summary>
        public static void CI()
        {
            try
            {
                Build(ArgValue("-customBuildPath") ?? "build/BlockBuilder.apk");
            }
            catch (Exception e)
            {
                Debug.LogError("BB-BUILD FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Block Builder/Build Quest APK")]
        public static void BuildFromMenu() => Build("build/BlockBuilder.apk");

        public static void Build(string apkPath)
        {
            problems.Clear();
            Log($"Unity {Application.unityVersion}, output {apkPath}");
            foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                         .OrderBy(p => p.name))
                Log($"package {p.name} {p.version}");

            SetPlayerSettings();
            SetUpXR();
            BuildScene();
            AssetDatabase.SaveAssets();

            if (problems.Count > 0)
            {
                Log($"{problems.Count} problem(s) before the build:");
                foreach (var p in problems) Log("  - " + p);
            }

            var dir = Path.GetDirectoryName(Path.GetFullPath(apkPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Log($"build {s.result}: {s.totalErrors} errors, {s.totalWarnings} warnings, " +
                $"{s.totalSize / (1024 * 1024)} MB, {s.totalTime}");
            foreach (var step in report.steps)
            foreach (var m in step.messages)
                if (m.type == LogType.Error || m.type == LogType.Exception)
                    Log($"error in '{step.name}': {m.content}");
            if (s.result != BuildResult.Succeeded)
                throw new Exception($"build {s.result}");
            if (problems.Count > 0)
                throw new Exception($"built, but {problems.Count} setup problem(s), listed above");
        }

        static string ArgValue(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        // ---------------------------------------------------------------- player

        static void SetPlayerSettings()
        {
            var android = NamedBuildTarget.Android;
            PlayerSettings.companyName = "Bubbagum88";
            PlayerSettings.productName = "Block Builder Universe";
            PlayerSettings.bundleVersion = "0.2.0";
            PlayerSettings.Android.bundleVersionCode = 2;
            PlayerSettings.SetApplicationIdentifier(android, PackageName);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            // The fixed debug key in the repo, so each new APK installs over the
            // last one. A debug key: anyone with the repo can sign with it.
            var keystore = Path.GetFullPath(Path.Combine(Application.dataPath, "../../ci/debug.keystore"));
            if (File.Exists(keystore))
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keystorePass = "android";
                PlayerSettings.Android.keyaliasName = "androiddebugkey";
                PlayerSettings.Android.keyaliasPass = "android";
                Log("signing with " + keystore);
            }
            else Problem("no debug keystore at " + keystore);
            Log("player settings set");
        }

        // -------------------------------------------------------------------- XR

        static void SetUpXR()
        {
            var android = BuildTargetGroup.Android;

            // XR Plug-in Management: per-target settings, with OpenXR as the
            // Android loader.
            var perTargetType = FindType("UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget");
            var metadataStore = FindType("UnityEditor.XR.Management.Metadata.XRPackageMetadataStore");
            if (perTargetType == null || metadataStore == null)
            {
                Problem("XR Plug-in Management editor types not found");
                return;
            }
            EditorBuildSettings.TryGetConfigObject(XRSettingsKey, out UnityEngine.Object perTarget);
            if (perTarget == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(XRSettingsPath));
                perTarget = ScriptableObject.CreateInstance(perTargetType);
                AssetDatabase.CreateAsset(perTarget, XRSettingsPath);
                EditorBuildSettings.AddConfigObject(XRSettingsKey, perTarget, true);
                Log("created " + XRSettingsPath);
            }
            if (!(Call(perTarget, "HasSettingsForBuildTarget", android) is bool hasSettings && hasSettings))
                Call(perTarget, "CreateDefaultSettingsForBuildTarget", android);
            if (!(Call(perTarget, "HasManagerSettingsForBuildTarget", android) is bool hasManager && hasManager))
                Call(perTarget, "CreateDefaultManagerSettingsForBuildTarget", android);
            var general = Call(perTarget, "SettingsForBuildTarget", android);
            var manager = general == null ? null : Get(general, "AssignedSettings") ?? Get(general, "Manager");
            if (manager == null)
            {
                Problem("no XR manager settings for Android");
                return;
            }
            Set(general, "InitManagerOnStart", true);
            var assigned = CallStatic(metadataStore, "AssignLoader",
                manager, "UnityEngine.XR.OpenXR.OpenXRLoader", android);
            Log($"OpenXR loader assigned for Android: {assigned}");
            if (!(assigned is bool ok && ok)) Problem("could not assign the OpenXR loader");

            // OpenXR: Meta's features on, single-pass rendering.
            var openxrSettingsType = FindType("UnityEngine.XR.OpenXR.OpenXRSettings");
            var openxr = openxrSettingsType == null ? null
                : CallStatic(openxrSettingsType, "GetSettingsForBuildTargetGroup", android);
            if (openxr == null)
            {
                Problem("OpenXR settings for Android not found");
                return;
            }
            var renderMode = openxrSettingsType.GetNestedType("RenderMode");
            if (renderMode != null)
                Set(openxr, "renderMode", Enum.Parse(renderMode, "SinglePassInstanced"));
            else Problem("OpenXRSettings.RenderMode not found");

            var features = Call(openxr, "GetFeatures") as Array;
            if (features == null)
            {
                Problem("OpenXR features not found");
                return;
            }
            // Turned on by type name: Meta Quest support (manifest, devices),
            // Meta's own OpenXR feature from the Core SDK, Touch controllers,
            // and hand tracking.
            string[] wanted = { "MetaQuestFeature", "MetaXRFeature", "OculusTouchControllerProfile",
                                "MetaQuestTouchPlusControllerProfile", "MetaQuestTouchProControllerProfile",
                                "HandTracking", "HandInteractionProfile" };
            var turnedOn = new HashSet<string>();
            foreach (var f in features)
            {
                var name = f.GetType().Name;
                if (wanted.Contains(name))
                {
                    Set(f, "enabled", true);
                    turnedOn.Add(name);
                }
                Log($"OpenXR feature {f.GetType().FullName} enabled={Get(f, "enabled")}");
                if (name == "MetaQuestFeature") SetQuestDevices(f);
            }
            foreach (var w in new[] { "MetaQuestFeature", "MetaXRFeature", "OculusTouchControllerProfile" })
                if (!turnedOn.Contains(w)) Problem("OpenXR feature not found: " + w);
            EditorUtility.SetDirty((UnityEngine.Object)openxr);
        }

        // Quest 2, 3, 3S and Pro; not the Quest 1 (its runtime aborts on names
        // it doesn't know, and it isn't a target).
        static void SetQuestDevices(object metaQuestFeature)
        {
            var list = GetField(metaQuestFeature, "targetDevices") as System.Collections.IList;
            if (list == null)
            {
                Problem("MetaQuestFeature.targetDevices not found");
                return;
            }
            var want = new[] { "quest2", "quest3", "quest3s", "questpro" };
            foreach (var d in list)
            {
                var manifestName = GetField(d, "manifestName") as string;
                Log($"Quest device {manifestName}: {(want.Contains(manifestName) ? "on" : "off")}");
            }
            // TargetDevice may be a struct: change a boxed copy, then put it back.
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                var name = GetField(d, "manifestName") as string;
                object boxed = d;
                SetField(boxed, "enabled", want.Contains(name));
                list[i] = boxed;
            }
        }

        // ----------------------------------------------------------------- scene

        static void BuildScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory("Assets/Materials");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Meta's camera rig with the Interaction SDK's hands and controllers
            // (grab, poke and ray interactors included).
            var rig = InstantiatePrefab("OVRCameraRigInteraction") ?? InstantiatePrefab("OVRCameraRig");
            if (rig == null) Problem("no OVR camera rig prefab found");
            else
            {
                foreach (var cam in rig.GetComponentsInChildren<Camera>(true))
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0.53f, 0.72f, 0.95f);
                }
                var ovrManager = rig.GetComponentsInChildren<Component>(true)
                    .FirstOrDefault(c => c != null && c.GetType().Name == "OVRManager");
                if (ovrManager == null) Problem("OVRManager not in the rig");
                else
                {
                    var originType = FindType("OVRManager+TrackingOrigin");
                    if (originType != null)
                        SetFieldOrProperty(ovrManager, "_trackingOriginType", "trackingOriginType",
                            Enum.Parse(originType, "FloorLevel"));
                    else Problem("OVRManager.TrackingOrigin not found");
                }
            }

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = new Vector3(2f, 1f, 2f);
            floor.GetComponent<Renderer>().sharedMaterial =
                SaveMaterial(FloorMaterialPath, "Unlit/Color", new Color(0.18f, 0.2f, 0.22f));

            var island = new GameObject("Diorama");
            island.transform.position = new Vector3(0f, 0.8f, -0.8f);
            island.transform.localScale = Vector3.one * 0.02f;
            island.AddComponent<MeshFilter>();
            island.AddComponent<MeshRenderer>().sharedMaterial =
                SaveMaterial(BlocksMaterialPath, "BlockBuilder/VertexColorUnlit", Color.white);
            island.AddComponent<Diorama>();
            var box = island.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, Diorama.SizeY / 2f, 0f);
            box.size = new Vector3(Diorama.SizeX, Diorama.SizeY, Diorama.SizeZ);
            var rb = island.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            island.AddComponent<KeepLevel>();
            AddGrab(island, rb);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Log("scene saved: " + ScenePath);
        }

        // The Interaction SDK's grab: one or both hands or controllers move,
        // turn and resize the diorama (GrabFreeTransformer handles any number
        // of grab points). KeepLevel then keeps it level and in its size range.
        static void AddGrab(GameObject go, Rigidbody rb)
        {
            var grabbable = AddByName(go, "Oculus.Interaction.Grabbable");
            var transformer = AddByName(go, "Oculus.Interaction.GrabFreeTransformer");
            if (grabbable == null || transformer == null) return;
            Call(grabbable, "InjectOptionalOneGrabTransformer", transformer);
            Call(grabbable, "InjectOptionalTwoGrabTransformer", transformer);
            Call(grabbable, "InjectOptionalRigidbody", rb);
            Call(grabbable, "InjectOptionalThrowWhenUnselected", false);
            Call(grabbable, "InjectOptionalKinematicWhileSelected", true);

            // Controllers.
            var grab = AddByName(go, "Oculus.Interaction.GrabInteractable");
            if (grab != null)
            {
                Call(grab, "InjectRigidbody", rb);
                Call(grab, "InjectOptionalPointableElement", grabbable);
            }
            // Hands.
            var handGrab = AddByName(go, "Oculus.Interaction.HandGrab.HandGrabInteractable");
            if (handGrab != null)
            {
                Call(handGrab, "InjectRigidbody", rb);
                Call(handGrab, "InjectOptionalPointableElement", grabbable);
            }
            foreach (var c in go.GetComponents<Component>()) EditorUtility.SetDirty(c);
            Log("grab components: " + string.Join(", ",
                go.GetComponents<Component>().Select(c => c.GetType().Name)));
        }

        static GameObject InstantiatePrefab(string name)
        {
            var paths = AssetDatabase.FindAssets(name + " t:Prefab")
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            Log($"prefabs matching {name}: {string.Join(" | ", paths)}");
            var path = paths.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
            if (path == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            Log("added " + path);
            return go;
        }

        static Material SaveMaterial(string path, string shaderName, Color color)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Problem("shader not found: " + shaderName);
                shader = Shader.Find("Unlit/Color");
            }
            var mat = new Material(shader) { color = color, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ------------------------------------------------------------ reflection

        static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName, false);
                if (t != null) return t;
            }
            Log("type not found: " + fullName);
            return null;
        }

        static Component AddByName(GameObject go, string typeName)
        {
            var t = FindType(typeName);
            if (t == null)
            {
                Problem("component type not found: " + typeName);
                return null;
            }
            return go.AddComponent(t);
        }

        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
                                 BindingFlags.Instance | BindingFlags.Static;

        static object Call(object target, string method, params object[] args) =>
            Invoke(target.GetType(), target, method, args);

        static object CallStatic(Type type, string method, params object[] args) =>
            Invoke(type, null, method, args);

        static object Invoke(Type type, object target, string method, object[] args)
        {
            var m = type.GetMethods(All).FirstOrDefault(x =>
                x.Name == method && !x.IsGenericMethodDefinition && x.GetParameters().Length == args.Length &&
                x.GetParameters().Select((p, i) => args[i] == null || p.ParameterType.IsInstanceOfType(args[i]))
                    .All(b => b));
            if (m == null)
            {
                Problem($"{type.FullName}.{method}({args.Length} args) not found; it has: " +
                        string.Join(", ", type.GetMethods(All).Where(x => x.DeclaringType == type)
                            .Select(x => x.Name).Distinct()));
                return null;
            }
            return m.Invoke(target, args);
        }

        static object Get(object target, string property)
        {
            var p = target.GetType().GetProperty(property, All);
            return p?.GetValue(target);
        }

        static void Set(object target, string property, object value)
        {
            var p = target.GetType().GetProperty(property, All);
            if (p == null || !p.CanWrite) Problem($"{target.GetType().Name}.{property} not settable");
            else p.SetValue(target, value);
        }

        static object GetField(object target, string field) =>
            target.GetType().GetField(field, All)?.GetValue(target);

        static void SetField(object target, string field, object value)
        {
            var f = target.GetType().GetField(field, All);
            if (f == null) Problem($"{target.GetType().Name}.{field} field not found");
            else f.SetValue(target, value);
        }

        static void SetFieldOrProperty(object target, string field, string property, object value)
        {
            var f = target.GetType().GetField(field, All);
            if (f != null)
            {
                f.SetValue(target, value);
                return;
            }
            Set(target, property, value);
        }
    }
}
