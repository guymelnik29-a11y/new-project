using System.Linq;
using BadAmbulance.UI;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using static BadAmbulance.EditorTools.Kit;

namespace BadAmbulance.EditorTools
{
    /// <summary>
    /// Makes the project ready to play: graphics settings, prefabs and the first scene, all from plain shapes.
    /// Runs by itself the first time the project is opened. Run it again from the menu "Bad Ambulance".
    /// The plain shapes are stand-ins. The real models replace them inside the same prefabs.
    /// </summary>
    public static class ProjectSetup
    {
        const string ScenePath = Folder + "/Scenes/Main.unity";

        [InitializeOnLoadMethod]
        static void FirstTime()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) Build();
            };
        }

        [MenuItem("Bad Ambulance/Build the first scene again")]
        public static void Build()
        {
            Prepare();
            Settings();
            GameObject ambulance = AmbulancePrefab(), stretcher = StretcherPrefab(), player = PlayerPrefab(), team = TeamPrefab();
            GameObject[] tools =
            {
                ToolPrefab("BANDAGE", "f4f1e6", PrimitiveType.Cylinder, new Vector3(0.13f, 0.05f, 0.13f)),
                ToolPrefab("SYRINGE", "5cc3f2", PrimitiveType.Capsule, new Vector3(0.08f, 0.17f, 0.08f)),
                ToolPrefab("GREEN SYRINGE", "a6e22e", PrimitiveType.Capsule, new Vector3(0.08f, 0.17f, 0.08f)),
                ToolPrefab("FIRST AID BAG", "e4392e", PrimitiveType.Cube, new Vector3(0.45f, 0.32f, 0.2f)),
            };
            Scene(ambulance, stretcher, player, team, tools);
            AssetDatabase.SaveAssets();
            Debug.Log("Bad Ambulance: the first scene is ready. Press Play.");
        }

        // ---- Settings ----

        static void Settings()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Bad Ambulance";
            EditorSettings.enterPlayModeOptionsEnabled = false; // start every Play from zero, so nothing is left over from the last one
            PlayerSettings.runInBackground = true; // or the game stops for the others when the host switches windows
            var player = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").First());
            SerializedProperty input = player.FindProperty("activeInputHandler");
            if (input != null && input.intValue != 1)
            {
                input.intValue = 1; // the new Input System. Unity asks to restart once
                player.ApplyModifiedPropertiesWithoutUndo();
            }

            UniversalRendererData renderer = Asset(Folder + "/Settings/Renderer.asset", () =>
            {
                var d = ScriptableObject.CreateInstance<UniversalRendererData>();
                d.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                return d;
            });
            UniversalRenderPipelineAsset urp = Asset(Folder + "/Settings/Graphics.asset", () => UniversalRenderPipelineAsset.Create(renderer));
            urp.shadowDistance = 90;
            urp.shadowCascadeCount = 3;
            urp.msaaSampleCount = 4;
            urp.supportsHDR = true;
            Set(urp, ("m_SoftShadowsSupported", true));
            EditorUtility.SetDirty(urp);
            GraphicsSettings.defaultRenderPipeline = urp;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urp;
            }
        }

        // ---- Prefabs ----

        static GameObject AmbulancePrefab()
        {
            Material cream = Colour("efe3cb"), red = Colour("d8392b"), teal = Colour("2f8f83"), dark = Colour("2a2730"), glass = Colour("4d7f8f", 0.85f), rust = Colour("a3512a"), floor = Colour("3d5257");
            var g = new GameObject("Ambulance");
            Transform t = g.transform;

            // Hollow, so a crew can sit and work in the back. The numbers match VehicleSpec.Ambulance.
            Block("Floor", t, new Vector3(-1.0f, 0.36f, -3.25f), new Vector3(1.0f, 0.6f, 3.0f), dark);
            Block("Floor cover", t, new Vector3(-0.94f, 0.6f, -3.2f), new Vector3(0.94f, 0.62f, 1.4f), floor, false);
            foreach (float s in new[] { -1f, 1f })
            {
                Block("Side", t, new Vector3(s * 0.96f, 0.6f, -3.25f), new Vector3(s * 1.02f, 2.7f, 1.45f), cream);
                Block("Red stripe", t, new Vector3(s * 1.021f, 1.1f, -3.2f), new Vector3(s * 1.03f, 1.35f, 1.4f), red, false);
                Block("Rust", t, new Vector3(s * 1.021f, 0.62f, -3.0f), new Vector3(s * 1.028f, 0.8f, -2.3f), rust, false);
                Block("Teal wall", t, new Vector3(s * 0.95f, 0.62f, -3.2f), new Vector3(s * 0.959f, 1.35f, 1.4f), teal, false);
                Block("Wheel arch", t, new Vector3(s * 0.96f, 0.62f, -2.1f), new Vector3(s * 0.71f, 0.82f, -1.23f), teal);
                Block("Cab side", t, new Vector3(s * 0.94f, 0.6f, 1.45f), new Vector3(s * 1.0f, 1.45f, 2.7f), cream);
                Block("Pillar", t, new Vector3(s * 0.94f, 1.45f, 2.5f), new Vector3(s * 1.0f, 2.35f, 2.6f), cream);
                Shape(PrimitiveType.Sphere, "Headlight", t, new Vector3(s * 0.72f, 0.95f, 3.28f), new Vector3(0.26f, 0.26f, 0.12f), Colour("fff3c4", 0.6f, 1.5f));
            }
            Block("Roof", t, new Vector3(-1.02f, 2.7f, -3.25f), new Vector3(1.02f, 2.76f, 1.5f), cream);
            Block("Cab roof", t, new Vector3(-1.0f, 2.35f, 1.5f), new Vector3(1.0f, 2.42f, 2.65f), cream);
            Block("Above cab", t, new Vector3(-1.0f, 2.35f, 1.45f), new Vector3(1.0f, 2.7f, 1.5f), cream);
            Block("Hood", t, new Vector3(-0.98f, 0.6f, 2.7f), new Vector3(0.98f, 1.3f, 3.25f), cream);
            Block("Dashboard", t, new Vector3(-0.92f, 1.2f, 2.45f), new Vector3(0.92f, 1.42f, 2.72f), dark, false);
            Block("Bumper", t, new Vector3(-1.02f, 0.42f, 3.22f), new Vector3(1.02f, 0.62f, 3.32f), Colour("b9bcc0", 0.6f));
            Block("Red light", t, new Vector3(-0.6f, 2.76f, 0.9f), new Vector3(-0.05f, 2.9f, 1.15f), Colour("ff3b30", 0.6f, 2), false);
            Block("Blue light", t, new Vector3(0.05f, 2.76f, 0.9f), new Vector3(0.6f, 2.9f, 1.15f), Colour("35b6ff", 0.6f, 2), false);
            Text("AMBULANCE", t, new Vector3(1.04f, 2.05f, -0.9f), -90, 0.42f, new Color32(0xd8, 0x39, 0x2b, 255));
            Text("AMBULANCE", t, new Vector3(-1.04f, 2.05f, -0.9f), 90, 0.42f, new Color32(0xd8, 0x39, 0x2b, 255));

            // Light in the back
            Block("Lamp", t, new Vector3(-0.35f, 2.66f, -2.6f), new Vector3(0.35f, 2.69f, 0.9f), Colour("fff6da", 0.3f, 2.2f), false);
            foreach (float z in new[] { -2.0f, 0.2f }) RoomLight(t, new Vector3(0, 2.3f, z), 3.2f, 3);

            // Steering wheel
            GameObject steer = Shape(PrimitiveType.Cylinder, "Steering wheel", t, new Vector3(-0.48f, 1.42f, 2.35f), new Vector3(0.4f, 0.02f, 0.4f), dark);
            steer.transform.localRotation = Quaternion.Euler(-60, 0, 0);

            var wheels = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                float x = (i & 1) == 0 ? -0.855f : 0.855f, z = i < 2 ? 2.0f : -1.665f;
                wheels[i] = Empty("Wheel " + i, t, new Vector3(x, 0.345f, z)).transform;
                GameObject tyre = Shape(PrimitiveType.Cylinder, "Tyre", wheels[i], Vector3.zero, new Vector3(0.69f, 0.12f, 0.69f), Colour("1f1d22", 0.1f));
                GameObject rim = Shape(PrimitiveType.Cylinder, "Rim", wheels[i], Vector3.zero, new Vector3(0.36f, 0.125f, 0.36f), Colour("c9c6bd", 0.5f));
                Box("Bolt", wheels[i], new Vector3(0, 0.1f, 0), new Vector3(0.26f, 0.05f, 0.05f), dark); // shows that it turns
                tyre.transform.localRotation = rim.transform.localRotation = Quaternion.Euler(0, 0, 90);
            }

            GameObject back = Empty("Rear doors", t, new Vector3(0, 0, -3.27f));
            var hinges = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                float s = i == 0 ? -1 : 1;
                hinges[i] = Empty(i == 0 ? "Left" : "Right", back.transform, new Vector3(s * 1.0f, 0, 0)).transform;
                Block("Panel", hinges[i], new Vector3(0, 0.62f, -0.03f), new Vector3(-s * 0.99f, 2.68f, 0.03f), i == 0 ? teal : cream, false);
                Trigger(hinges[i].gameObject, new Vector3(-s * 0.5f, 1.65f, 0), new Vector3(1.0f, 2.1f, 0.2f)); // swings along, so open doors do not hide what is inside
                Block("Window", hinges[i], new Vector3(-s * 0.25f, 1.75f, -0.035f), new Vector3(-s * 0.75f, 2.3f, 0.035f), glass, false);
            }
            var shut = back.AddComponent<BoxCollider>();
            shut.center = new Vector3(0, 1.65f, 0);
            shut.size = new Vector3(2.0f, 2.1f, 0.06f);
            RearDoors doors = back.AddComponent<RearDoors>();
            Set(doors, ("left", hinges[0]), ("right", hinges[1]), ("shut", shut));

            var seats = new Seat[4];
            (string name, Vector3 at, float yaw, bool driver)[] places =
            {
                ("Driver seat", new Vector3(-0.48f, 0.78f, 1.95f), 0, true), ("Front seat", new Vector3(0.48f, 0.78f, 1.95f), 0, false),
                ("Back seat 1", new Vector3(0.62f, 0.78f, 0.6f), -90, false), ("Back seat 2", new Vector3(0.62f, 0.78f, -0.5f), -90, false),
            };
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float side = Mathf.Sign(places[i].at.x);
                GameObject s = Empty(places[i].name, t, places[i].at, places[i].yaw);
                Box("Cushion", s.transform, new Vector3(0, 0.06f, -0.08f), new Vector3(0.5f, 0.12f, 0.5f), Colour("5a3a30"));
                Box("Back", s.transform, new Vector3(0, 0.4f, -0.34f), new Vector3(0.5f, 0.6f, 0.1f), Colour("5a3a30"));
                // Front seats reach out through the cab door, so you can get in from the street.
                if (front) Trigger(s, new Vector3(side * 0.3f, 0.5f, 0), new Vector3(0.75f, 1.3f, 0.9f));
                else Trigger(s, new Vector3(0, 0.45f, -0.05f), new Vector3(0.6f, 0.9f, 0.5f));
                Transform[] exits = front
                    ? new[] { Exit(t, new Vector3(side * 1.75f, 0.05f, 1.9f)), Exit(t, new Vector3(-side * 1.75f, 0.05f, 1.9f)), Exit(t, new Vector3(0, 0.05f, -4.3f)) }
                    : new[] { Exit(t, new Vector3(0, 0.05f, -4.3f)), Exit(t, new Vector3(1.75f, 0.05f, 0)), Exit(t, new Vector3(-1.75f, 0.05f, 0)) };
                seats[i] = s.AddComponent<Seat>();
                Set(seats[i], ("driver", places[i].driver), ("exits", exits));
            }

            Transform bed = Empty("Stretcher place", t, new Vector3(-0.42f, 0.62f, -1.7f)).transform;
            g.AddComponent<Rigidbody>().interpolation = RigidbodyInterpolation.Interpolate;
            Ambulance a = g.AddComponent<Ambulance>();
            Set(a, ("wheels", wheels), ("seats", seats), ("doors", doors), ("stretcherPlace", bed));
            PhysicsMaterial metal = Slippery("Metal", 0.3f);
            foreach (Collider c in g.GetComponentsInChildren<Collider>()) if (!c.isTrigger) c.sharedMaterial = metal;
            Networked(g, ownerMoves: true, rigid: true);
            return Save(g, "Ambulance");
        }

        static Transform Exit(Transform parent, Vector3 at) => Empty("Exit", parent, at).transform;

        static PhysicsMaterial Slippery(string name, float friction) => Asset($"{Folder}/Settings/{name}.physicMaterial", () => new PhysicsMaterial(name)
        {
            dynamicFriction = friction, staticFriction = friction, bounciness = 0, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum,
        });

        static GameObject StretcherPrefab()
        {
            Material orange = Colour("ef6a1f"), metal = Colour("b9bcc0", 0.6f);
            var g = new GameObject("Stretcher");
            Transform t = g.transform;
            Box("Mattress", t, new Vector3(0, 0.82f, -0.15f), new Vector3(0.6f, 0.12f, 1.4f), orange);
            GameObject head = Box("Head end", t, new Vector3(0, 0.95f, 0.75f), new Vector3(0.6f, 0.12f, 0.6f), orange);
            head.transform.localRotation = Quaternion.Euler(-28, 0, 0);
            Box("Pillow", t, new Vector3(0, 1.08f, 0.8f), new Vector3(0.42f, 0.1f, 0.26f), Colour("f4f1e6")).transform.localRotation = Quaternion.Euler(-28, 0, 0);
            Box("Frame", t, new Vector3(0, 0.73f, 0), new Vector3(0.66f, 0.05f, 2.0f), metal);
            foreach (float s in new[] { -1f, 1f })
            {
                Box("Leg", t, new Vector3(s * 0.28f, 0.42f, 0), new Vector3(0.04f, 0.04f, 1.55f), metal).transform.localRotation = Quaternion.Euler(24, 0, 0);
                Box("Leg", t, new Vector3(s * 0.28f, 0.42f, 0), new Vector3(0.04f, 0.04f, 1.55f), metal).transform.localRotation = Quaternion.Euler(-24, 0, 0);
            }
            PhysicsMaterial wheels = Slippery("Wheels", 0);
            foreach (float x in new[] { -0.27f, 0.27f }) foreach (float z in new[] { -0.72f, 0.72f })
            {
                GameObject w = Shape(PrimitiveType.Sphere, "Wheel", t, new Vector3(x, 0.1f, z), Vector3.one * 0.2f, Colour("f2b134"), true);
                w.GetComponent<Collider>().sharedMaterial = wheels;
            }
            var box = g.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 0.7f, 0);
            box.size = new Vector3(0.66f, 0.45f, 2.0f);
            box.sharedMaterial = wheels;
            var body = g.AddComponent<Rigidbody>();
            body.mass = 60;
            body.linearDamping = 0.7f; // rolls on for a while, then stops
            body.angularDamping = 2;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            Set(g.AddComponent<Stretcher>(), ("bed", Empty("Bed", t, new Vector3(0, 0.88f, 0)).transform));
            Networked(g, ownerMoves: true, rigid: true);
            return Save(g, "Stretcher");
        }

        static GameObject ToolPrefab(string title, string colour, PrimitiveType shape, Vector3 size)
        {
            var g = new GameObject(title);
            Shape(shape, "Shape", g.transform, new Vector3(0, size.y * (shape == PrimitiveType.Cube ? 0.5f : 1), 0), size, Colour(colour, 0.5f), true);
            var body = g.AddComponent<Rigidbody>();
            body.mass = 1;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; // small and thrown fast
            Set(g.AddComponent<Holdable>(), ("title", title), ("inHandPosition", new Vector3(0, -size.y * 0.5f, 0)));
            Networked(g, ownerMoves: false, rigid: true);
            return Save(g, title);
        }

        static GameObject PlayerPrefab()
        {
            var g = new GameObject("Player");
            Transform t = g.transform;
            var body = g.AddComponent<CharacterController>();
            body.height = 1.75f;
            body.radius = 0.3f;
            body.center = new Vector3(0, 0.89f, 0);
            body.stepOffset = 0.35f;
            Transform head = Empty("Head", t, new Vector3(0, 1.5f, 0)).transform;
            Transform hand = Empty("Hand", head, new Vector3(0.3f, -0.3f, 0.55f)).transform;
            GameObject looks = Empty("Look", t, Vector3.zero);
            string[] skin = { "d9a066", "7a4326", "f0bd93", "e8a98c" }, hair = { "e4572e", "2b211e", "e8742c", "36b5b0" };
            var models = new GameObject[4];
            for (int i = 0; i < 4; i++) models[i] = Medic(looks.transform, i, Colour(skin[i]), Colour(hair[i]));
            var look = looks.AddComponent<CharacterLook>();
            Set(look, ("models", models));
            Set(g.AddComponent<Player>(), ("head", head), ("hand", hand), ("look", look), ("hiddenFromSelf", new[] { looks }));
            NetworkObject o = Networked(g, ownerMoves: true, rigid: false);
            o.GetComponent<Unity.Netcode.Components.NetworkTransform>().SwitchTransformSpaceWhenParented = true;
            return Save(g, "Player");
        }

        /// <summary>A stand-in until the real character arrives: long head on a thick neck, big eyes and lips, short legs.</summary>
        static GameObject Medic(Transform parent, int i, Material skin, Material hair)
        {
            GameObject g = Empty(Player.Names[i], parent, Vector3.zero);
            Transform t = g.transform;
            Material shirt = Colour(ColorUtility.ToHtmlStringRGB(Player.Colours[i])), navy = Colour("27304a"), glove = Colour("4aa9e0"), stripe = Colour("f3e36b"), dark = Colour("1f1d22");
            foreach (float s in new[] { -1f, 1f })
            {
                Shape(PrimitiveType.Capsule, "Leg", t, new Vector3(s * 0.11f, 0.3f, 0), new Vector3(0.19f, 0.28f, 0.19f), navy);
                Shape(PrimitiveType.Sphere, "Shoe", t, new Vector3(s * 0.11f, 0.06f, 0.04f), new Vector3(0.19f, 0.13f, 0.28f), dark);
                Shape(PrimitiveType.Capsule, "Arm", t, new Vector3(s * 0.29f, 0.74f, 0), new Vector3(0.12f, 0.2f, 0.12f), shirt).transform.localRotation = Quaternion.Euler(0, 0, s * 14);
                Shape(PrimitiveType.Sphere, "Glove", t, new Vector3(s * 0.35f, 0.52f, 0), Vector3.one * 0.15f, glove);
                Shape(PrimitiveType.Sphere, "Eye", t, new Vector3(s * 0.1f, 1.5f, 0.13f), Vector3.one * 0.17f, Colour("fbf8ef", 0.6f));
                Shape(PrimitiveType.Sphere, "Pupil", t, new Vector3(s * 0.095f, 1.5f, 0.205f), Vector3.one * 0.045f, dark);
            }
            Shape(PrimitiveType.Capsule, "Body", t, new Vector3(0, 0.76f, 0), new Vector3(0.46f, 0.34f, 0.38f), shirt);
            Shape(PrimitiveType.Cylinder, "Stripe", t, new Vector3(0, 0.7f, 0), new Vector3(0.475f, 0.025f, 0.395f), stripe);
            Shape(PrimitiveType.Capsule, "Head", t, new Vector3(0, 1.33f, 0), new Vector3(0.32f, 0.38f, 0.3f), skin);
            Shape(PrimitiveType.Capsule, "Lips", t, new Vector3(0, 1.33f, 0.16f), new Vector3(0.09f, 0.12f, 0.09f), Colour("d9606a", 0.5f)).transform.localRotation = Quaternion.Euler(0, 0, 90);
            switch (i)
            {
                case 0:
                    Shape(PrimitiveType.Sphere, "Cap", t, new Vector3(0, 1.64f, 0), new Vector3(0.36f, 0.22f, 0.35f), hair);
                    Box("Peak", t, new Vector3(0, 1.62f, 0.2f), new Vector3(0.28f, 0.03f, 0.16f), Colour("f4f1e6"));
                    break;
                case 1:
                    Shape(PrimitiveType.Cylinder, "Hair", t, new Vector3(0, 1.72f, 0), new Vector3(0.33f, 0.09f, 0.31f), hair);
                    foreach (float s in new[] { -1f, 1f }) Shape(PrimitiveType.Sphere, "Headphone", t, new Vector3(s * 0.18f, 1.5f, 0), new Vector3(0.07f, 0.14f, 0.14f), Colour("f2c230"));
                    break;
                case 2:
                    Shape(PrimitiveType.Sphere, "Hair", t, new Vector3(0, 1.63f, -0.02f), new Vector3(0.36f, 0.24f, 0.35f), hair);
                    Shape(PrimitiveType.Sphere, "Bun", t, new Vector3(0, 1.8f, 0), Vector3.one * 0.15f, hair);
                    break;
                default:
                    for (int k = 0; k < 4; k++) Box("Mohawk", t, new Vector3(0, 1.76f - Mathf.Abs(k - 1) * 0.02f, 0.1f - k * 0.07f), new Vector3(0.04f, 0.18f, 0.08f), hair);
                    break;
            }
            Text("MEDIC\n" + (i + 1), t, new Vector3(0, 0.9f, -0.2f), 0, 0.09f, Color.white);
            return g;
        }

        static GameObject TeamPrefab()
        {
            var g = new GameObject("Team");
            g.AddComponent<NetworkObject>();
            g.AddComponent<Team>();
            return Save(g, "Team");
        }

        // ---- Scene ----

        static void Scene(GameObject ambulance, GameObject stretcher, GameObject player, GameObject team, GameObject[] tools)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Light();
            Transform world = new GameObject("World").transform;
            Street(world);
            Hospital(world);

            var cam = new GameObject("Camera") { tag = "MainCamera" };
            cam.transform.SetPositionAndRotation(new Vector3(-4.2f, 1.5f, 13), Quaternion.Euler(-7, 42, 0)); // behind the menu
            var c = cam.AddComponent<Camera>();
            c.fieldOfView = 72;
            c.nearClipPlane = 0.05f;
            c.farClipPlane = 900;
            c.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            cam.AddComponent<AudioListener>();

            Transform starts = new GameObject("Starts").transform;
            Transform At(string name, float x, float z, float yaw, float y = 0.05f) => Empty(name, starts, new Vector3(x, y, z), yaw).transform;
            Transform[] medics = { At("BIBI", 5.6f, 24, -90), At("ZIGGY", 5.6f, 25.2f, -90), At("PEACH", 5.6f, 30.6f, -90), At("NOODLE", 5.6f, 31.8f, -90) };
            var items = new (Object, Transform)[2 + tools.Length];
            items[0] = (ambulance.GetComponent<NetworkObject>(), At("Ambulance", 2.6f, 20, 0));
            items[1] = (stretcher.GetComponent<NetworkObject>(), At("Stretcher", 5.2f, 28, 180));
            for (int i = 0; i < tools.Length; i++) items[2 + i] = (tools[i].GetComponent<NetworkObject>(), At(tools[i].name, 7.1f, 22.6f + i * 0.55f, 0, 0.95f));

            var game = new GameObject("Game");
            Set(game.AddComponent<Level>(), ("playerStarts", medics), ("playerPrefab", player.GetComponent<Player>()), ("items", items));

            var net = new GameObject("Network");
            var manager = net.AddComponent<NetworkManager>();
            var transport = net.AddComponent<UnityTransport>();
            manager.NetworkConfig ??= new NetworkConfig();
            manager.NetworkConfig.NetworkTransport = transport;
            NetworkPrefabsList list = Asset(Folder + "/Settings/NetworkPrefabs.asset", ScriptableObject.CreateInstance<NetworkPrefabsList>);
            foreach (GameObject p in new[] { ambulance, stretcher, player, team }.Concat(tools)) if (!list.Contains(p)) list.Add(new NetworkPrefab { Prefab = p });
            EditorUtility.SetDirty(list);
            manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
            manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(list);

            var session = game.AddComponent<Session>();
            Set(session, ("network", manager), ("teamPrefab", team.GetComponent<NetworkObject>()));
            GameUi ui = Screens();
            Set(game.AddComponent<GameFlow>(), ("ui", ui), ("session", session));

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static void Light()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(32, -38, 0);
            sun.color = new Color(1, 0.89f, 0.72f);
            sun.intensity = 1.7f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.skybox = Asset(Folder + "/Materials/Sky.mat", () => new Material(Shader.Find("Skybox/Procedural")));
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.66f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.56f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.29f, 0.3f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.93f, 0.82f, 0.72f);
            RenderSettings.fogStartDistance = 90;
            RenderSettings.fogEndDistance = 420;

            VolumeProfile look = Asset(Folder + "/Settings/Look.asset", () => ScriptableObject.CreateInstance<VolumeProfile>());
            if (!look.Has<Tonemapping>())
            {
                look.Add<Tonemapping>(true).mode.value = TonemappingMode.Neutral;
                Bloom bloom = look.Add<Bloom>(true);
                bloom.intensity.value = 0.35f;
                bloom.threshold.value = 1.1f;
                look.Add<ColorAdjustments>(true).saturation.value = 14;
                foreach (VolumeComponent v in look.components) AssetDatabase.AddObjectToAsset(v, look);
                EditorUtility.SetDirty(look);
            }
            var volume = new GameObject("Look").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = look;
        }

        static void Street(Transform world)
        {
            Material asphalt = Colour("4a4654", 0.15f), walk = Colour("cfc6b8", 0.1f), white = Colour("f2ede0"), yellow = Colour("f2b92c"), trunk = Colour("6d4128"), leaves = Colour("6f8f35", 0.05f);
            // Two crossing roads. The top of the asphalt is at height 0.
            Block("Ground", world, new Vector3(-160, -1, -160), new Vector3(160, 0, 160), asphalt);
            const float road = 7, kerb = 0.14f, end = 150;
            void Pavement(float x0, float z0, float x1, float z1) => Block("Pavement", world, new Vector3(x0, -0.2f, z0), new Vector3(x1, kerb, z1), walk);
            Pavement(-end, road, -road, end);
            Pavement(-end, -end, -road, -road);
            Pavement(road, -end, end, -road);
            // The hospital corner is flat between z 18 and 34, so stretchers roll straight in.
            Pavement(road, road, end, 18);
            Pavement(road, 34, end, end);
            Block("Hospital yard", world, new Vector3(road, -0.2f, 18), new Vector3(end, 0.005f, 34), walk);

            for (int i = 2; i < 24; i++) foreach (float s in new[] { -1f, 1f })
            {
                float p = s * (road + i * 6);
                Box("Line", world, new Vector3(0, 0.006f, p), new Vector3(0.18f, 0.01f, 3), yellow);
                Box("Line", world, new Vector3(p, 0.006f, 0), new Vector3(3, 0.01f, 0.18f), yellow);
            }
            for (int i = 0; i < 6; i++) foreach (float s in new[] { -1f, 1f })
            {
                float p = -5 + i * 2;
                Box("Crossing", world, new Vector3(p, 0.007f, s * (road + 2)), new Vector3(1, 0.01f, 2.6f), white);
                Box("Crossing", world, new Vector3(s * (road + 2), 0.007f, p), new Vector3(2.6f, 0.01f, 1), white);
            }
            Block("Speed bump", world, new Vector3(-road, 0, 60), new Vector3(road, 0.07f, 60.8f), yellow);

            // City blocks
            string[] tones = { "6fa596", "d08a35", "cf4a2f", "7f9db0", "8dbd9f", "c97f3a", "5f8f8a" };
            (float x, float z, float w, float d, float h)[] towers =
            {
                (-24, 24, 22, 24, 46), (-24, 56, 22, 26, 34), (-24, 92, 22, 30, 60), (-56, 26, 26, 28, 38), (-24, -26, 22, 26, 52), (-26, -62, 24, 30, 30),
                (24, -26, 22, 26, 40), (24, -62, 24, 30, 56), (58, -26, 28, 26, 32), (62, 26, 24, 24, 58), (24, 62, 22, 26, 44), (24, 98, 24, 28, 36), (62, 66, 28, 30, 48),
            };
            for (int i = 0; i < towers.Length; i++) Tower(world, towers[i], Colour(tones[i % tones.Length], 0.1f), i);

            foreach ((float x, float z) in new[] { (-9.5f, 14f), (-9.5f, 30f), (-9.5f, 46f), (9.5f, 12f), (9.5f, 40f), (9.5f, 54f), (-9.5f, -18f), (9.5f, -18f), (-9.5f, -36f), (9.5f, -36f) })
            {
                Block("Trunk", world, new Vector3(x - 0.15f, 0, z - 0.15f), new Vector3(x + 0.15f, 2.4f, z + 0.15f), trunk);
                Shape(PrimitiveType.Sphere, "Leaves", world, new Vector3(x, 3.4f, z), new Vector3(2.8f, 2.5f, 2.8f), leaves);
            }
        }

        static void Tower(Transform world, (float x, float z, float w, float d, float h) b, Material wall, int seed)
        {
            Transform t = Empty("Building", world, new Vector3(b.x, 0, b.z)).transform;
            Block("Walls", t, new Vector3(-b.w / 2, 0, -b.d / 2), new Vector3(b.w / 2, b.h, b.d / 2), wall);
            Block("Roof edge", t, new Vector3(-b.w / 2 - 0.3f, b.h, -b.d / 2 - 0.3f), new Vector3(b.w / 2 + 0.3f, b.h + 0.8f, b.d / 2 + 0.3f), wall, false);
            Material day = Colour("4f8496", 0.8f), lit = Colour("ffe08a", 0.3f, 1.2f);
            // One strip of windows per floor and side: cheap, and enough for stand-ins.
            for (int f = 1; f * 3.6f < b.h - 2; f++)
            {
                float y = f * 3.6f + 1.6f;
                Material m = (f * 7 + seed * 3) % 5 == 0 ? lit : day;
                Box("Windows", t, new Vector3(0, y, 0), new Vector3(b.w + 0.06f, 1.5f, b.d * 0.86f), m);
                Box("Windows", t, new Vector3(0, y, 0), new Vector3(b.w * 0.86f, 1.5f, b.d + 0.06f), m);
            }
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>The ground floor: one corridor from the street, six rooms, a green line to the free one. Eight floors above it are only a shell.</summary>
        static void Hospital(Transform world)
        {
            Material cream = Colour("ead9b6"), teal = Colour("3f9c86"), tile = Colour("d9cdb2", 0.4f), trim = Colour("2f5661"), orange = Colour("d9622b"), dark = Colour("35323b");
            Material green = Colour("2fe08a", 0.3f, 1.6f), red = Colour("ff5148", 0.3f, 1.4f), lamp = Colour("fff6da", 0.3f, 2.2f), glass = Colour("4f8496", 0.8f), lit = Colour("ffe08a", 0.3f, 1.2f);
            const float x0 = 11, x1 = 41, zMid = 26, half = 2.2f, depth = 5, high = 3.2f, room = 10; // three rooms on each side
            Transform t = Empty("Hospital", world, Vector3.zero).transform;

            Block("Floor", t, new Vector3(x0, -0.1f, zMid - half - depth), new Vector3(x1, 0.01f, zMid + half + depth), tile);
            Block("Ceiling", t, new Vector3(x0, high, zMid - half - depth), new Vector3(x1, high + 0.3f, zMid + half + depth), dark);

            void Wall(float ax, float az, float bx, float bz, bool x)
            {
                float w = 0.08f;
                Vector3 from = x ? new Vector3(ax, 0, az - w) : new Vector3(ax - w, 0, az), to = x ? new Vector3(bx, high, bz + w) : new Vector3(bx + w, high, bz);
                Block("Wall", t, from, to, cream);
                var grow = new Vector3(0.012f, 0, 0.012f); // a little proud of the wall on every side, so the colours do not flicker
                Block("Teal", t, new Vector3(from.x, 0.02f, from.z) - grow, new Vector3(to.x, 1.15f, to.z) + grow, teal, false);
                Block("Rail", t, new Vector3(from.x, 1.15f, from.z) - grow * 2, new Vector3(to.x, 1.23f, to.z) + grow * 2, orange, false);
            }

            const float gap = 0.95f; // half a doorway: a stretcher and its crew fit through
            Vector3 free = Vector3.zero;
            for (int i = 0; i < 6; i++)
            {
                float side = i % 2 == 0 ? -1 : 1, left = x0 + i / 2 * room, mid = left + room / 2, face = zMid + side * half, far = zMid + side * (half + depth);
                bool isFree = i + 1 == 4;
                Wall(left, face, mid - gap, face, true);
                Wall(mid + gap, face, left + room, face, true);
                Block("Above door", t, new Vector3(mid - gap, 2.4f, face - 0.08f), new Vector3(mid + gap, high, face + 0.08f), cream);
                foreach (float s in new[] { -1f, 1f }) Block("Door frame", t, new Vector3(mid + s * gap, 0, face - 0.12f), new Vector3(mid + s * (gap + 0.1f), 2.4f, face + 0.12f), trim, false);
                Wall(left, far, left + room, far, true);
                if (i / 2 < 2) Wall(left + room, Mathf.Min(face, far), left + room, Mathf.Max(face, far), false);
                Box("Sign", t, new Vector3(mid, 2.72f, face - side * 0.12f), new Vector3(2.0f, 0.55f, 0.06f), dark);
                Shape(PrimitiveType.Sphere, "Sign light", t, new Vector3(mid - side * 0.72f, 2.72f, face - side * 0.16f), Vector3.one * 0.26f, isFree ? green : red);
                Text($"{i + 1}  {(isFree ? "FREE" : "BUSY")}", t, new Vector3(mid + side * 0.2f, 2.69f, face - side * 0.155f), side > 0 ? 0 : 180, 0.34f, isFree ? new Color(0.4f, 1, 0.65f) : new Color(1, 0.5f, 0.45f));
                Box("Bed", t, new Vector3(mid + 2.6f, 0.5f, zMid + side * (half + 3.2f)), new Vector3(1.0f, 0.5f, 2.1f), Colour("f4f1e6"), true);
                Box("Room lamp", t, new Vector3(mid, high - 0.03f, zMid + side * (half + depth / 2)), new Vector3(2.2f, 0.05f, 0.9f), lamp);
                RoomLight(t, new Vector3(mid, high - 0.6f, zMid + side * (half + depth / 2)));
                if (isFree) free = new Vector3(mid, 0, face + side * 1.2f);
            }
            Wall(x1, zMid - half - depth, x1, zMid + half + depth, false);
            foreach (float s in new[] { -1f, 1f }) Wall(x0, Mathf.Min(zMid + s * half, zMid + s * (half + depth)), x0, Mathf.Max(zMid + s * half, zMid + s * (half + depth)), false);
            for (int i = 0; i < 3; i++)
            {
                Box("Lamp", t, new Vector3(x0 + 5 + i * 10, high - 0.03f, zMid), new Vector3(3, 0.05f, 1), lamp);
                RoomLight(t, new Vector3(x0 + 5 + i * 10, high - 0.6f, zMid));
            }

            // The green line from the street to the free room
            Block("Green line", t, new Vector3(7.5f, 0.012f, zMid - 0.12f), new Vector3(free.x + 0.12f, 0.02f, zMid + 0.12f), green, false);
            Block("Green line", t, new Vector3(free.x - 0.12f, 0.012f, Mathf.Min(zMid, free.z)), new Vector3(free.x + 0.12f, 0.02f, Mathf.Max(zMid, free.z)), green, false);
            foreach (float x in new[] { 10f, 14f, 18f }) Box("Arrow", t, new Vector3(x, 0.018f, zMid), new Vector3(0.42f, 0.01f, 0.42f), green).transform.localRotation = Quaternion.Euler(0, 45, 0);

            // The building above, and the tower with the name
            float zA = zMid - half - depth - 0.1f, zB = zMid + half + depth + 0.1f;
            Block("Upper floors", t, new Vector3(x0 - 0.1f, high + 0.3f, zA), new Vector3(x1 + 0.1f, 29, zB), Colour("ddd5c8", 0.1f));
            Block("Roof edge", t, new Vector3(x0 - 0.5f, 29, zA - 0.4f), new Vector3(x1 + 0.5f, 30, zB + 0.4f), orange, false);
            for (int f = 1; f < 8; f++) for (int k = 0; k < 7; k++)
            {
                float y = f * 3.6f + 1.4f;
                Material m = (f * 5 + k * 3) % 7 < 2 ? lit : glass;
                if (k < 3) Box("Window", t, new Vector3(x0 - 0.1f, y, zA + 2.6f + k * 4.6f), new Vector3(0.12f, 1.5f, 2.6f), m);
                Box("Window", t, new Vector3(x0 + 3 + k * 4, y, zA), new Vector3(2.6f, 1.5f, 0.12f), m);
            }
            Block("Name tower", t, new Vector3(x0 - 1, 0, zB), new Vector3(x0 + 6, 34, zB + 6), Colour("c9402b", 0.1f));
            const string sign = "HOSPITAL";
            for (int i = 0; i < sign.Length; i++) Text(sign[i].ToString(), t, new Vector3(x0 - 1.03f, 29 - i * 3, zB + 3), 90, 2.4f, Color.white);
            Block("Porch", t, new Vector3(7.6f, 3.1f, zMid - 3.6f), new Vector3(x0, 3.4f, zMid + 3.6f), orange);
            foreach (float s in new[] { -1f, 1f }) Block("Post", t, new Vector3(7.8f, 0, zMid + s * 3.3f - 0.12f), new Vector3(8.04f, 3.1f, zMid + s * 3.3f + 0.12f), Colour("f4f1e6"));
            Text("EMERGENCY", t, new Vector3(7.56f, 3.25f, zMid), 90, 0.32f, Color.white);
            Block("Tool shelf", t, new Vector3(6.85f, 0, 22.2f), new Vector3(7.35f, 0.85f, 24.7f), trim);
        }

        static void RoomLight(Transform parent, Vector3 at, float range = 9, float strength = 9)
        {
            var l = Empty("Light", parent, at).AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.intensity = strength;
            l.color = new Color(1, 0.93f, 0.78f);
            l.shadows = LightShadows.None;
        }

        static GameUi Screens()
        {
            var g = new GameObject("Screens");
            var document = g.AddComponent<UIDocument>();
            document.panelSettings = PanelAsset();
            return g.AddComponent<GameUi>();
        }

        static PanelSettings PanelAsset()
        {
            PanelSettings p = Asset(Folder + "/Settings/Panel.asset", ScriptableObject.CreateInstance<PanelSettings>);
            p.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/BadAmbulance/UI/Theme.tss");
            p.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            p.referenceResolution = new Vector2Int(1920, 1080);
            p.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            p.match = 1; // by height, so an ultrawide monitor does not get giant panels
            EditorUtility.SetDirty(p);
            return p;
        }
    }
}
