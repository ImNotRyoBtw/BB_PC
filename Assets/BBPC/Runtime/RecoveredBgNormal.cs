using System.IO;
using UnityEngine;
namespace BBPC.UnityRuntime
{
    // Fondo por defecto de la escena de juego (level24 "bg_normal", GameRoleAnimationPresenter.defaultBg): InstantiateBgByIndex 0x2D107C8 lo enciende cuando la cancion no trae fondo ni video.
    // Jerarquia, colores, ordenes y sprites (resources.assets) del typetree original; clip halloweem_bg: 5 imagenes a 20 fps, la ultima hasta 0,65 s, en bucle.
    public sealed class RecoveredBgNormal : MonoBehaviour
    {
        private readonly Sprite[] frames = new Sprite[5]; private readonly System.Collections.Generic.List<Object> owned = new System.Collections.Generic.List<Object>();
        private SpriteRenderer animated; private float time;
        public static GameObject Create(Transform parent)
        {
            var root = new GameObject("bg_normal"); root.transform.SetParent(parent, false); root.transform.localScale = Vector3.one * .5f; var self = root.AddComponent<RecoveredBgNormal>();
            var white = Texture2D.whiteTexture; var square = self.Own(Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(.5f, .5f), white.width));
            Node(root.transform, "Square", square, Vector3.zero, new Vector3(30, 30, 1), -30, Color.black);
            Node(root.transform, "Square1", square, new Vector3(0, 11.432f, 0), new Vector3(30, 7.2216f, 1), -26, new Color(.27450982f, .10980392f, .5647059f));
            Node(root.transform, "Square2", square, new Vector3(0, -11, 0), new Vector3(30, 10, 1), -28, new Color(.16078432f, .1254902f, .19215688f));
            var one = Node(root.transform, "1", self.Load("1", 2719, 1664, .49852887f, .48377404f, 2.0129125f, 5.0761719f), new Vector3(0, 2.4f, 0), Vector3.one, -27, Color.white);
            self.frames[0] = self.Load("halloweem_bg_0", 2034, 1088, .49041298f, .51378679f, 1.0761204f, 1.0761108f);
            self.frames[1] = self.Load("halloweem_bg_2", 1973, 1010, .48428789f, .51287127f, 1.0429688f, 5.0761108f);
            self.frames[2] = self.Load("halloweem_bg_4", 1934, 952, .4811272f, .50840336f, 8.0267506f, 7.0761719f);
            self.frames[3] = self.Load("halloweem_bg_6", 1900, 904, .47815791f, .50553095f, 9.0761204f, 6.0761719f);
            self.frames[4] = self.Load("halloweem_bg_8", 1880, 887, .47526595f, .5016911f, 7.0761204f, 9.0267334f);
            self.animated = Node(one.transform, "halloweem_bg", self.frames[0], new Vector3(-.19f, -1.19f, 0), Vector3.one, -26, Color.white);
            Node(root.transform, "0", self.Load("0", 3093, 890, .50016165f, .5f, 0, 0), new Vector3(0, -7, 0), new Vector3(1, 1.7f, 1), -25, Color.white);
            return root;
        }
        private T Own<T>(T o) where T : Object { owned.Add(o); return o; }
        // PNG = textureRect del atlas; el pivote original va sobre m_Rect, asi que se resta textureRectOffset.
        private Sprite Load(string name, float w, float h, float px, float py, float ox, float oy)
        {
            var t = Own(new Texture2D(2, 2, TextureFormat.RGBA32, false)); t.LoadImage(File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "Recovered606/BgNormal/" + name + ".png")), true); t.wrapMode = TextureWrapMode.Clamp;
            return Own(Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2((px * w - ox) / t.width, (py * h - oy) / t.height), 100, 0, SpriteMeshType.FullRect));
        }
        private static SpriteRenderer Node(Transform parent, string name, Sprite sprite, Vector3 position, Vector3 scale, int order, Color color)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localScale = scale;
            var r = go.AddComponent<SpriteRenderer>(); r.sprite = sprite; r.sortingOrder = order; r.color = color; return r;
        }
        private void Update() { time = (time + Time.deltaTime) % .65f; animated.sprite = frames[Mathf.Min(4, (int)(time / .05f))]; }
        private void OnDestroy() { foreach (var o in owned) if (o != null) Destroy(o); }
    }
}
