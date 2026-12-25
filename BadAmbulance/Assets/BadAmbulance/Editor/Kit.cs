using System;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;

namespace BadAmbulance.EditorTools
{
    /// <summary>Small building blocks for <see cref="ProjectSetup"/>: plain shapes, colours, prefabs.</summary>
    static class Kit
    {
        public const string Folder = "Assets/BadAmbulance/Generated";
        static readonly Dictionary<string, Material> colours = new();

        public static void Prepare()
        {
            colours.Clear();
            foreach (string f in new[] { "Materials", "Prefabs", "Settings", "Scenes" }) Directory.CreateDirectory($"{Folder}/{f}");
            AssetDatabase.Refresh();
        }

        /// <summary>A plain material of one colour. <paramref name="glow"/> above 0 makes it shine by itself.</summary>
        public static Material Colour(string hex, float smooth = 0.25f, float glow = 0)
        {
            string name = $"{hex}_{smooth:0.00}_{glow:0.0}".Replace('.', '-');
            if (colours.TryGetValue(name, out Material done)) return done;
            string path = $"{Folder}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            ColorUtility.TryParseHtmlString("#" + hex, out Color c);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            if (glow > 0)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                m.SetColor("_EmissionColor", c * glow);
            }
            EditorUtility.SetDirty(m);
            return colours[name] = m;
        }

        public static GameObject Empty(string name, Transform parent, Vector3 at, float yaw = 0)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return g;
        }

        public static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 centre, Vector3 size, Material colour, bool solid = false)
        {
            GameObject g = GameObject.CreatePrimitive(type);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = centre;
            g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = colour;
            if (!solid) UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }

        public static GameObject Box(string name, Transform parent, Vector3 centre, Vector3 size, Material colour, bool solid = false)
            => Shape(PrimitiveType.Cube, name, parent, centre, size, colour, solid);

        /// <summary>A box given by two opposite corners, which is easier when walls have to meet.</summary>
        public static GameObject Block(string name, Transform parent, Vector3 from, Vector3 to, Material colour, bool solid = true)
            => Box(name, parent, (from + to) / 2, new Vector3(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y), Mathf.Abs(to.z - from.z)), colour, solid);

        public static TextMesh Text(string text, Transform parent, Vector3 at, float yaw, float height, Color colour)
        {
            GameObject g = Empty("Text " + text, parent, at, yaw);
            var paint = g.AddComponent<MeshRenderer>();
            var t = g.AddComponent<TextMesh>();
            Font font = AssetDatabase.LoadAssetAtPath<Font>("Assets/BadAmbulance/UI/Resources/BadAmbulanceUI/Fonts/LuckiestGuy-Regular.ttf");
            if (font == null) throw new FileNotFoundException("The sign font is missing.");
            t.font = font;
            paint.sharedMaterial = SignInk(font);
            t.text = text;
            t.fontSize = 90;
            t.characterSize = height * 0.11f;
            t.anchor = TextAnchor.MiddleCenter;
            t.alignment = TextAlignment.Center;
            t.color = colour;
            return t;
        }

        /// <summary>Unity's own text material shows through walls, so signs get one that does not.</summary>
        static Material SignInk(Font font)
        {
            Material m = Asset(Folder + "/Materials/Sign.mat", () => new Material(Shader.Find("Bad Ambulance/Sign")));
            m.SetTexture("_MainTex", font.material.mainTexture);
            EditorUtility.SetDirty(m);
            return m;
        }

        public static BoxCollider Trigger(GameObject on, Vector3 centre, Vector3 size)
        {
            var c = on.AddComponent<BoxCollider>();
            c.isTrigger = true;
            c.center = centre;
            c.size = size;
            return c;
        }

        /// <summary>Fills private [SerializeField] fields, so the game code does not need public setters just for this.</summary>
        public static void Set(UnityEngine.Object target, params (string field, object value)[] values)
        {
            var s = new SerializedObject(target);
            foreach ((string field, object value) in values)
            {
                SerializedProperty p = s.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name} has no field {field}");
                if (value is Array list)
                {
                    p.arraySize = list.Length;
                    for (int i = 0; i < list.Length; i++) Put(p.GetArrayElementAtIndex(i), list.GetValue(i));
                }
                else Put(p, value);
            }
            s.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Put(SerializedProperty p, object v)
        {
            switch (v)
            {
                case null: p.objectReferenceValue = null; break;
                case UnityEngine.Object o: p.objectReferenceValue = o; break;
                case bool b: p.boolValue = b; break;
                case float f: p.floatValue = f; break;
                case int i: p.intValue = i; break;
                case string t: p.stringValue = t; break;
                case Vector3 w: p.vector3Value = w; break;
                case (UnityEngine.Object prefab, Transform at): // Level.Item
                    p.FindPropertyRelative("prefab").objectReferenceValue = prefab;
                    p.FindPropertyRelative("at").objectReferenceValue = at;
                    break;
                default: throw new ArgumentException("Cannot store " + v.GetType());
            }
        }

        /// <summary>Everything a networked object needs so that all players see it move the same way.</summary>
        public static NetworkObject Networked(GameObject g, bool ownerMoves, bool rigid)
        {
            var o = g.AddComponent<NetworkObject>();
            o.DontDestroyWithOwner = rigid; // the ambulance stays when its driver leaves the game
            var t = g.AddComponent<NetworkTransform>();
            t.AuthorityMode = ownerMoves ? NetworkTransform.AuthorityModes.Owner : NetworkTransform.AuthorityModes.Server;
            t.SyncScaleX = t.SyncScaleY = t.SyncScaleZ = false;
            t.PositionThreshold = 0.005f;
            t.RotAngleThreshold = 0.1f;
            if (rigid) g.AddComponent<NetworkRigidbody>().UseRigidBodyForMotion = false;
            return o;
        }

        public static GameObject Save(GameObject g, string name)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(g, $"{Folder}/Prefabs/{name}.prefab");
            UnityEngine.Object.DestroyImmediate(g);
            return prefab;
        }

        public static T Asset<T>(string path, Func<T> make) where T : UnityEngine.Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = make();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }
    }
}
