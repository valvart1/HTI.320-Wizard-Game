using System.Collections.Generic;
using KinectWand;
using UnityEngine;
using UnityEngine.Rendering;

namespace WandDemo
{
    /// <summary>
    /// Builds the whole demo when the scene starts. The scene file only holds this object and the camera,
    /// so everything you see is created here, top to bottom, in plain code:
    ///
    ///   camera and atmosphere  ->  room (floor, pillars, torches)  ->  targets  ->  KinectWand (WandInput)
    ///   ->  PlayerAnchor + WandDebugView  ->  spells, HUD, diagnostics
    ///
    /// First-person view: the camera is the player's eyes, the screen and the Kinect are in front (+z).
    /// </summary>
    [DefaultExecutionOrder(-200)] // build everything before other scripts run
    public class DemoBootstrap : MonoBehaviour
    {
        [Header("Template materials (Wand Demo > Create Demo Scene fills these in)")]
        [Tooltip("Standard shader, opaque. Referencing it here makes builds include the shader.")]
        public Material litMaterial;
        [Tooltip("Standard shader with emission turned on.")]
        public Material glowMaterial;
        [Tooltip("Legacy Shaders/Particles/Additive: glows, sparks, lines.")]
        public Material additiveMaterial;
        [Tooltip("Sprites/Default: alpha-blended smoke.")]
        public Material alphaMaterial;

        [Header("Player")]
        [Tooltip("The player's eyes.")]
        public Vector3 cameraPosition = new Vector3(0f, 1.6f, 0f);
        [Tooltip("Degrees the camera looks down.")]
        public float cameraPitch = 4f;
        [Tooltip("The player's shoulder center: WandInput's game-space coordinates are relative to this point. " +
                 "Placed so that the whole box WandBridge maps onto the screen (x -0.55..0.55, y -0.35..0.45 m) " +
                 "stays in view: lower or closer to the camera, and the wand leaves the screen when the hand is low.")]
        public Vector3 playerAnchorPosition = new Vector3(0.15f, 1.5f, 0.4f);

        public static readonly Color BackgroundColor = new Color(0.03f, 0.035f, 0.07f);

        private void Awake()
        {
            DemoArt.Init(litMaterial, glowMaterial, additiveMaterial, alphaMaterial);

            Camera cam = SetUpCamera();
            SetUpAtmosphere();
            BuildRoom();
            List<DemoTarget> targets = BuildTargets();

            // The wand. WandInput adds a WandReceiver (UDP port 5065) and fakes the wand with the mouse and
            // keys 1-4 when WandBridge is not running.
            WandInput wand = new GameObject("KinectWand").AddComponent<WandInput>();

            // Where the player's shoulders are. The wand tip = anchor + WandInput.WandPosition, so it appears
            // in front of the camera, slightly to the right, like a wand held in the right hand.
            var anchor = new GameObject("PlayerAnchor").transform;
            anchor.SetPositionAndRotation(playerAnchorPosition, Quaternion.identity);
            anchor.gameObject.AddComponent<WandDebugView>(); // draws the wand + trail, and the status panel

            var hud = gameObject.AddComponent<DemoHud>();
            hud.Init(wand);
            new GameObject("Spells").AddComponent<DemoSpells>().Init(wand, anchor, cam, targets, hud);
            gameObject.AddComponent<DemoDiagnostics>().Init(wand);
        }

        // ------------------------------------------------------------------ camera and atmosphere

        private Camera SetUpCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            cam.transform.SetPositionAndRotation(cameraPosition, Quaternion.Euler(cameraPitch, 0f, 0f));
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = BackgroundColor;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 80f;
            return cam;
        }

        private static void SetUpAtmosphere()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.17f, 0.18f, 0.27f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = BackgroundColor;
            RenderSettings.fogDensity = 0.055f;
            QualitySettings.pixelLightCount = 8; // torches, crystals and spell flashes all light the scene
            QualitySettings.shadowDistance = 25f;

            // Moonlight from above left.
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.transform.rotation = Quaternion.Euler(50f, 30f, 0f);
            moon.color = new Color(0.55f, 0.62f, 0.95f);
            moon.intensity = 0.55f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.75f;
        }

        // ------------------------------------------------------------------ room

        private static void BuildRoom()
        {
            var room = new GameObject("Room").transform;

            // Floor: 30 x 30 m of stone slabs. It has a collider so a bolt that misses hits the ground.
            Material floorMaterial = DemoArt.NewLit(new Color(0.8f, 0.8f, 0.85f), 0.25f, DemoArt.FloorTexture);
            floorMaterial.mainTextureScale = new Vector2(10f, 10f);
            GameObject floor = DemoArt.CreateMeshObject("Floor", DemoArt.PrimitiveMesh(PrimitiveType.Plane), floorMaterial, room);
            floor.transform.localScale = new Vector3(3f, 1f, 3f); // the plane mesh is 10 x 10 m
            floor.transform.position = new Vector3(0f, 0f, 8f);
            var floorCollider = floor.AddComponent<BoxCollider>();
            floorCollider.size = new Vector3(10f, 0.02f, 10f);

            // Two rows of pillars fading into the fog.
            Material stone = DemoArt.NewLit(new Color(0.32f, 0.33f, 0.4f), 0.1f);
            Mesh cylinder = DemoArt.PrimitiveMesh(PrimitiveType.Cylinder);
            Mesh cube = DemoArt.PrimitiveMesh(PrimitiveType.Cube);
            for (int i = 0; i < 5; i++)
            {
                float z = 2.5f + i * 3.5f;
                foreach (float x in new[] { -4.2f, 4.2f })
                {
                    GameObject pillar = DemoArt.CreateMeshObject("Pillar", cylinder, stone, room);
                    pillar.transform.position = new Vector3(x, 2.5f, z);
                    pillar.transform.localScale = new Vector3(0.6f, 2.5f, 0.6f); // the cylinder mesh is 2 m tall
                    GameObject capital = DemoArt.CreateMeshObject("Capital", cube, stone, room);
                    capital.transform.position = new Vector3(x, 5.05f, z);
                    capital.transform.localScale = new Vector3(0.9f, 0.2f, 0.9f);
                }
            }

            // Torches on the first pillar pair behind the targets: a glow and a flickering warm light.
            foreach (float x in new[] { -3.85f, 3.85f })
            {
                var torch = new GameObject("Torch").transform;
                torch.SetParent(room, false);
                torch.position = new Vector3(x, 2.4f, 6f);
                DemoFx.CreateGlow("Flame", torch, new Color(1f, 0.55f, 0.2f), 0.5f, 1.4f);
                DemoFx.Emitter("Embers", torch, Vector3.zero, new Color(1f, 0.5f, 0.15f), rate: 12f, lifetime: 1.2f,
                    speed: 0.3f, size: 0.05f, shapeType: ParticleSystemShapeType.Sphere, shapeScale: Vector3.one * 0.15f,
                    gravity: -0.15f, destroyWhenStopped: false);
                var flame = torch.gameObject.AddComponent<Light>();
                flame.type = LightType.Point;
                flame.color = new Color(1f, 0.6f, 0.3f);
                flame.range = 7f;
                flame.intensity = 1.6f;
                flame.shadows = LightShadows.None;
                torch.gameObject.AddComponent<Flicker>();
            }

            // A glowing magic circle on the floor where the targets stand.
            var circle = new GameObject("Magic circle").transform;
            circle.SetParent(room, false);
            var circleCenter = new Vector3(0f, 0.07f, 4.8f);
            var circleColor = new Color(0.5f, 0.4f, 1f, 0.9f);
            DemoFx.SetFlatCircle(DemoFx.CreateLine("Outer ring", circle, 0.12f, circleColor), circleCenter, 3.2f, 96);
            DemoFx.SetFlatCircle(DemoFx.CreateLine("Inner ring", circle, 0.07f, circleColor), circleCenter, 2.7f, 96);

            // Dust drifting in the air.
            DemoFx.Emitter("Dust motes", room, new Vector3(0f, 2f, 6f), new Color(0.6f, 0.7f, 1f, 0.5f), rate: 30f,
                lifetime: 8f, speed: 0.08f, size: 0.035f, shapeType: ParticleSystemShapeType.Box,
                shapeScale: new Vector3(10f, 3.5f, 12f), gravity: -0.002f, destroyWhenStopped: false);
        }

        // ------------------------------------------------------------------ targets

        private static List<DemoTarget> BuildTargets()
        {
            return new List<DemoTarget>
            {
                CreateCrystal("Crystal (cyan)", new Vector3(-2.3f, 1.45f, 4.6f), new Color(0.2f, 0.85f, 1f)),
                CreateDummy("Training dummy (left)", new Vector3(-0.95f, 0f, 3.6f)),
                CreateCrystal("Crystal (magenta)", new Vector3(0.35f, 2.0f, 6f), new Color(1f, 0.3f, 0.85f)),
                CreateDummy("Training dummy (right)", new Vector3(1.45f, 0f, 4.3f)),
                CreateCrystal("Crystal (amber)", new Vector3(2.7f, 1.3f, 5.4f), new Color(1f, 0.7f, 0.2f)),
            };
        }

        /// <summary>A glowing gem floating over a stone pedestal, with a light in its color.</summary>
        private static DemoTarget CreateCrystal(string name, Vector3 position, Color color)
        {
            var root = new GameObject(name);
            root.transform.position = position;
            var collider = root.AddComponent<SphereCollider>();
            collider.radius = 0.45f;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Material gem = DemoArt.NewGlow(color * 0.6f, color * 0.9f, 0.8f);
            GameObject mesh = DemoArt.CreateMeshObject("Gem", DemoArt.CrystalMesh, gem, visual);

            var lamp = new GameObject("Glow light").AddComponent<Light>();
            lamp.transform.SetParent(root.transform, false);
            lamp.type = LightType.Point;
            lamp.color = color;
            lamp.range = 3f;
            lamp.intensity = 0.8f;
            lamp.shadows = LightShadows.None;

            // The pedestal stays on the ground (not part of the target, so it does not levitate).
            float pedestalHeight = Mathf.Max(0.3f, position.y - 0.75f);
            GameObject pedestal = DemoArt.CreateMeshObject(name + " pedestal", DemoArt.PrimitiveMesh(PrimitiveType.Cylinder),
                DemoArt.NewLit(new Color(0.3f, 0.3f, 0.36f), 0.2f));
            pedestal.transform.position = new Vector3(position.x, pedestalHeight * 0.5f, position.z);
            pedestal.transform.localScale = new Vector3(0.45f, pedestalHeight * 0.5f, 0.45f);

            var target = root.AddComponent<DemoTarget>();
            target.Init(visual, new Renderer[] { mesh.GetComponent<MeshRenderer>() }, lamp, Vector3.zero, idleSpin: true);
            return target;
        }

        /// <summary>A straw training dummy on a post: capsule body, sphere head, a crossbar for arms.</summary>
        private static DemoTarget CreateDummy(string name, Vector3 position)
        {
            var root = new GameObject(name);
            root.transform.position = position;
            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 1.1f, 0f);
            collider.height = 2.1f;
            collider.radius = 0.35f;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Material straw = DemoArt.NewGlow(new Color(0.75f, 0.6f, 0.35f), Color.black, 0.1f);
            Material wood = DemoArt.NewGlow(new Color(0.35f, 0.24f, 0.15f), Color.black, 0.1f);

            var parts = new List<Renderer>();
            parts.Add(Part("Post", PrimitiveType.Cylinder, wood, visual, new Vector3(0f, 0.5f, 0f), new Vector3(0.12f, 0.5f, 0.12f)));
            parts.Add(Part("Body", PrimitiveType.Capsule, straw, visual, new Vector3(0f, 1.15f, 0f), new Vector3(0.55f, 0.45f, 0.45f)));
            parts.Add(Part("Arms", PrimitiveType.Cube, wood, visual, new Vector3(0f, 1.35f, 0f), new Vector3(1.2f, 0.09f, 0.09f)));
            parts.Add(Part("Head", PrimitiveType.Sphere, straw, visual, new Vector3(0f, 1.8f, 0f), new Vector3(0.38f, 0.4f, 0.38f)));

            var target = root.AddComponent<DemoTarget>();
            // The dummy's materials are shared by its parts; DemoTarget flashes each material once per renderer,
            // which is harmless.
            target.Init(visual, parts.ToArray(), null, new Vector3(0f, 1.2f, 0f), idleSpin: false);
            return target;
        }

        private static Renderer Part(string name, PrimitiveType type, Material material, Transform parent,
                                     Vector3 localPosition, Vector3 localScale)
        {
            GameObject part = DemoArt.CreateMeshObject(name, DemoArt.PrimitiveMesh(type), material, parent);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            return part.GetComponent<MeshRenderer>();
        }
    }
}
