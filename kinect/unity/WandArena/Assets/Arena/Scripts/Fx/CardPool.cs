using UnityEngine;

namespace WandArena
{
    /// <summary>How a card is oriented.</summary>
    public enum CardFacing
    {
        Camera,     // always faces the camera (flashes, stars, halos)
        Floor,      // lies flat, facing up (rings, rune circles)
        Fixed,      // keeps the rotation given in the spec
    }

    /// <summary>
    /// Everything needed to show one short-lived glow card: an additive textured quad that grows, fades and
    /// disappears. Start from <see cref="Default"/> and change what you need.
    /// </summary>
    public struct CardSpec
    {
        public Texture texture;
        public Vector4 uv;              // _MainTex_ST: scale xy, offset zw (ArenaAssets.RuneCell picks a glyph)
        public Vector3 position;
        public Quaternion rotation;     // CardFacing.Fixed only; for Floor cards, the start angle around y in rotation.eulerAngles.y
        public CardFacing facing;
        public float startSize, endSize; // metres
        public float aspect;            // width / height (1 = square)
        public Vector4 color;           // linear HDR (Tint.Hdr)
        public float life;              // seconds
        public float delay;             // seconds before it appears
        public float growPower;         // 1 = linear growth, 3 = fast first then slow
        public float fadeIn;            // fraction of life spent fading in
        public float fadePower;         // 1 = linear fade out, 2 = stays bright longer
        public float spin;              // degrees per second
        public float wipeIn;            // seconds of radial wipe-in (rune circles drawing themselves); 0 = none
        public Vector3 velocity;        // metres per second
        public Transform follow;        // if set, position is an offset from this transform
        public bool flat;               // no soft depth fade (cards lying on a surface)
        public bool reflect;            // mirrored in the floor (FX layer) or not (FXNoReflect)
        public bool unscaledTime;       // keeps animating during hit-stop

        public static CardSpec Default => new CardSpec
        {
            uv = new Vector4(1f, 1f, 0f, 0f), rotation = Quaternion.identity, aspect = 1f, growPower = 2f,
            fadeIn = 0.05f, fadePower = 1.5f, reflect = true, startSize = 0.5f, endSize = 0.5f, life = 0.3f,
            color = Vector4.one,
        };
    }

    /// <summary>
    /// A fixed pool of glow cards (see <see cref="CardSpec"/>). All cards are created at load; Spawn only
    /// rewrites one of them, so casting never allocates. If the pool is full the oldest card is reused.
    /// </summary>
    [DefaultExecutionOrder(60)]     // after CameraFeedback: camera-facing cards use this frame's camera rotation
    public class CardPool : MonoBehaviour
    {
        public ArenaAssets assets;
        public Camera viewCamera;
        public int capacity = 48;

        private class Card
        {
            public Transform transform;
            public MeshRenderer renderer;
            public CardSpec spec;
            public float age;
            public float angle;
            public Vector3 offset;
            public bool active;
            public int serial;
        }

        private Card[] cards;
        private MaterialPropertyBlock block;
        private int serial;

        private static readonly int MainTex = Shader.PropertyToID("_MainTex");
        private static readonly int MainTexSt = Shader.PropertyToID("_MainTex_ST");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int Wipe = Shader.PropertyToID("_Wipe");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            cards = new Card[capacity];
            for (int i = 0; i < capacity; i++)
            {
                var go = new GameObject("Card" + i) { layer = ArenaLayers.FX };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = assets.quad;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = assets.cardMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                cards[i] = new Card { transform = go.transform, renderer = renderer };
            }
        }

        /// <summary>Shows a card. Returns a handle for <see cref="Stop"/> (cards normally end by themselves).</summary>
        public int Spawn(in CardSpec spec)
        {
            Card card = null;
            foreach (Card candidate in cards)
            {
                if (!candidate.active) { card = candidate; break; }
                if (card == null || candidate.serial < card.serial) card = candidate;   // oldest
            }
            card.spec = spec;
            card.age = -spec.delay;
            card.angle = spec.facing == CardFacing.Floor ? spec.rotation.eulerAngles.y : 0f;
            card.offset = spec.position;
            card.active = true;
            card.serial = ++serial;
            card.renderer.sharedMaterial = spec.flat ? assets.cardFlatMaterial : assets.cardMaterial;
            card.renderer.gameObject.layer = spec.reflect ? ArenaLayers.FX : ArenaLayers.FXNoReflect;
            card.renderer.enabled = false;
            return card.serial;
        }

        /// <summary>Ends a card early with a short fade (handle from Spawn).</summary>
        public void Stop(int handle, float fadeSeconds = 0.15f)
        {
            foreach (Card card in cards)
            {
                if (!card.active || card.serial != handle) continue;
                float remaining = card.spec.life - card.age;
                if (remaining > fadeSeconds) card.age = card.spec.life - fadeSeconds;
            }
        }

        private void LateUpdate()
        {
            Quaternion cameraRotation = viewCamera.transform.rotation;
            foreach (Card card in cards)
            {
                if (!card.active) continue;
                float dt = card.spec.unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                card.age += dt;
                if (card.age < 0f) continue;
                if (card.age >= card.spec.life)
                {
                    card.active = false;
                    card.renderer.enabled = false;
                    continue;
                }

                float t = card.age / card.spec.life;
                float grow = 1f - Mathf.Pow(1f - t, card.spec.growPower);
                float size = Mathf.Lerp(card.spec.startSize, card.spec.endSize, grow);
                float alpha = Mathf.Pow(1f - t, card.spec.fadePower);
                if (card.spec.fadeIn > 0f) alpha *= Mathf.Clamp01(t / card.spec.fadeIn);

                card.offset += card.spec.velocity * dt;
                card.angle += card.spec.spin * dt;
                Vector3 position = card.spec.follow != null ? card.spec.follow.position + card.offset : card.offset;
                Quaternion rotation;
                switch (card.spec.facing)
                {
                    case CardFacing.Floor: rotation = Quaternion.Euler(90f, card.angle, 0f); break;
                    case CardFacing.Fixed: rotation = card.spec.rotation * Quaternion.Euler(0f, 0f, card.angle); break;
                    default: rotation = cameraRotation * Quaternion.Euler(0f, 0f, card.angle); break;
                }
                card.transform.SetPositionAndRotation(position, rotation);
                card.transform.localScale = new Vector3(size * card.spec.aspect, size, 1f);

                block.SetTexture(MainTex, card.spec.texture);
                block.SetVector(MainTexSt, card.spec.uv);
                block.SetVector(ColorId, card.spec.color * alpha);
                block.SetFloat(Wipe, card.spec.wipeIn > 0f ? Mathf.Clamp01(card.age / card.spec.wipeIn) : 1f);
                card.renderer.SetPropertyBlock(block);
                card.renderer.enabled = true;
            }
        }
    }
}
