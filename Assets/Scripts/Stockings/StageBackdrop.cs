using System.Collections.Generic;
using UnityEngine;

// Backdrops behind the character: the studio gradient in a choice of colours,
// and a night sky in the colour of the element for Genshin characters.
// If you imported the Random Play scene yourself (RandomPlayImport), its two
// rooms are offered as well; they are not part of this repository.
//
// An ottoman (the bed in Wise's room) slides under him for the sitting pose.
public sealed class StageBackdrop : MonoBehaviour
{
    public enum Scene { Studio, Bedroom, VideoStore, Stars }

    public static readonly string[] SceneKeys = { "影棚", "卧室", "音像店", "星空" };

    // Genshin characters stand before the night sky of their menu, in the
    // colour of their element. Null for everyone else.
    static Color? ElementOf(string id)
    {
        switch (id)
        {
            case "Wriothesley": return new Color(.50f, .86f, 1f);                  // cryo
            case "Alhaitham": case "Kaveh": return new Color(.50f, .86f, .26f);    // dendro
            case "Itto": case "Zhongli": return new Color(1f, .70f, .20f);         // geo
            case "Neuvillette": case "Childe": return new Color(.16f, .55f, 1f);   // hydro
            case "Diluc": return new Color(1f, .34f, .16f);                        // pyro
            case "Flins": return new Color(.66f, .40f, 1f);                        // electro
            default: return null;
        }
    }
    Color? element;
    Scene before = Scene.Studio;

    // Studio and wall paint colours.
    public static readonly Color[] Palette =
    {
        new Color(.40f, .46f, .62f), // dusk periwinkle (the default)
        new Color(.53f, .46f, .66f), // lavender
        new Color(.36f, .55f, .53f), // mint
        new Color(.80f, .58f, .50f), // peach
        new Color(.80f, .57f, .65f), // sakura
        new Color(.22f, .23f, .28f), // graphite
    };

    public static StageBackdrop Instance { get; private set; }
    public Scene Current { get; private set; }
    public int Paint { get; private set; }
    public bool Sitting { get; private set; }
    public Quaternion Facing => facing;
    public Vector3 Origin => origin;
    public static float SeatTop = .47f;   // world height of the seat, relative to the floor
    public static float SeatHalfWidth => Instance && Instance.Current == Scene.Bedroom ? 1.1f : .36f;
    // How far the camera may back away: inside a real room it must stay in front of the wall.
    public static float MaxCameraDistance = 5f;

    // Rooms from the game: the Random Play video store (Wise and Belle's shop,
    // upstairs Wise's room), imported from a fan export into
    // Assets/AssetsRaw/RandomPlay/Resources (never committed). Without it only
    // the studio is offered. Spots are in the prefab's metres:
    // where his feet go standing and sitting, and which way the room turns so
    // the interesting wall is behind him.
    struct Spot { public Vector3 stand, sit; public float yaw, seatTop, maxCamera; }
    static readonly Spot WiseRoom = new Spot
    {
        // Floor top 4.48 (the 4.24 below it is the underside). His bed: a
        // low platform with the mattress on it, front edge x ~4.85, top
        // 4.954 (.475 over the floor); the poster wall behind. Standing a
        // step in front of it; sitting, the hips go .3 behind the edge.
        stand = new Vector3(3.95f, 4.48f, 5.45f), sit = new Vector3(5.15f, 4.48f, 5.45f), yaw = 90, seatTop = .475f, maxCamera = 3.2f
    };
    static readonly Spot StoreFloor = new Spot
    {
        // In the shop, facing the door side: the Random Play counter and sign behind him.
        stand = new Vector3(4.8f, .251f, 0f), sit = new Vector3(4.8f, .251f, 0f), yaw = -90, seatTop = .47f, maxCamera = 4.2f
    };
    public const int RoomLayer = 2;
    // Walls (tall and long) and floors/ceilings (flat and wide); the rest is furniture.
    public static bool IsWall(Collider c)
    {
        var e = c.bounds.size;
        float across = Mathf.Max(e.x, e.z);
        return (e.y > 2.5f && across > 3.2f) || (e.y < .6f && e.x > 3.2f && e.z > 3.2f);
    }
    public static bool HasRooms => Resources.Load<GameObject>("RandomPlay");
    public static bool RoomActive => Instance && Instance.game && Instance.game.gameObject.activeInHierarchy;
    Transform game;
    Spot spot;

    Material sky, floor;
    Renderer floorDisc;
    Color skyZenith, skyMiddle, skyHorizon, skyGround, floorCenter, floorEdge, floorShadow;
    Transform rooms, seatOttoman;
    readonly Dictionary<Color, Material> lit = new Dictionary<Color, Material>();
    readonly Dictionary<Color, Material> glow = new Dictionary<Color, Material>();
    Vector3 origin;
    Quaternion facing;
    float bedSlide, bedSlideTarget;

    public static StageBackdrop Ensure()
    {
        if (Instance) return Instance;
        Instance = new GameObject("Backdrop").AddComponent<StageBackdrop>();
        return Instance;
    }

    void Awake()
    {
        Instance = this;
        if (RenderSettings.skybox)
        {
            // Work on a copy: the scene's material asset must stay as it is.
            sky = new Material(RenderSettings.skybox);
            RenderSettings.skybox = sky;
            skyZenith = sky.GetColor("_Zenith"); skyMiddle = sky.GetColor("_Middle");
            skyHorizon = sky.GetColor("_Horizon"); skyGround = sky.GetColor("_Ground");
        }
        var disc = GameObject.Find("Floor");
        if (disc && disc.TryGetComponent(out floorDisc))
        {
            floor = floorDisc.material;
            floorCenter = floor.GetColor("_Center"); floorEdge = floor.GetColor("_Edge"); floorShadow = floor.GetColor("_ShadowTint");
        }
        rooms = new GameObject("Rooms").transform;
        rooms.SetParent(transform, false);
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    // The room faces the camera's home view, centred on the character's feet.
    public void Anchor(Vector3 feet, Vector3 cameraHome)
    {
        Vector3 toCamera = Vector3.ProjectOnPlane(cameraHome - feet, Vector3.up);
        if (toCamera.sqrMagnitude < 1e-4f) toCamera = Vector3.forward;
        var nextFacing = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
        if ((feet - origin).sqrMagnitude < 1e-6f && Quaternion.Angle(nextFacing, facing) < .1f) return;
        origin = feet;
        facing = nextFacing;
        rooms.SetPositionAndRotation(origin, facing);
        if (Current == Scene.Stars) ApplyPaint();
    }

    public void SetScene(Scene scene)
    {
        bool room = scene == Scene.Bedroom || scene == Scene.VideoStore, fromGame = room && LoadGame();
        if (room && !fromGame) scene = Scene.Studio;
        Current = scene;
        if (game) game.gameObject.SetActive(fromGame);
        if (fromGame) spot = scene == Scene.Bedroom ? WiseRoom : StoreFloor;
        SeatTop = fromGame ? spot.seatTop : .47f;
        MaxCameraDistance = fromGame ? spot.maxCamera : 5f;
        if (floorDisc) floorDisc.enabled = !fromGame;
        ApplyPaint();
        PlaceSeat(true);
    }

    // Called when another character comes on: the sky follows him, and the
    // scene chosen before it comes back with a character from elsewhere.
    public void SetCharacter(string id)
    {
        element = ElementOf(id);
        if (element != null)
        {
            if (Current != Scene.Stars) before = Current;
            SetScene(Scene.Stars);
        }
        else if (Current == Scene.Stars) SetScene(before);
    }

    public void SetPaint(int index)
    {
        if (Current == Scene.Stars) SetScene(Scene.Studio);
        Paint = Mathf.Clamp(index, 0, Palette.Length - 1);
        ApplyPaint();
    }

    public void SetSitting(bool sitting)
    {
        Sitting = sitting;
        PlaceSeat(false);
    }

    void ApplyPaint()
    {
        Color c = Palette[Paint];
        if (sky) sky.SetFloat("_Stars", Current == Scene.Stars ? 1 : 0);
        PaintOttoman();
        if (Current == Scene.Stars)
        {
            Color e = element ?? Color.Lerp(c, Color.white, .2f);
            if (sky)
            {
                sky.SetColor("_Element", e);
                sky.SetVector("_Behind", facing * Vector3.back);
            }
            if (floor)
            {
                floor.SetColor("_Center", e * .40f);
                floor.SetColor("_Edge", e * .24f);
                floor.SetColor("_ShadowTint", e * .10f);
            }
            return;
        }
        // Index 0 keeps the authored studio colours exactly.
        if (sky)
        {
            if (Paint == 0)
            {
                sky.SetColor("_Zenith", skyZenith); sky.SetColor("_Middle", skyMiddle);
                sky.SetColor("_Horizon", skyHorizon); sky.SetColor("_Ground", skyGround);
            }
            else
            {
                sky.SetColor("_Zenith", c * .55f); sky.SetColor("_Middle", c * .95f);
                sky.SetColor("_Horizon", c * 1.06f); sky.SetColor("_Ground", c * .64f);
            }
        }
        if (floor)
        {
            floor.SetColor("_Center", Paint == 0 ? floorCenter : c * 1.06f);
            floor.SetColor("_Edge", Paint == 0 ? floorEdge : c * .64f);
            floor.SetColor("_ShadowTint", Paint == 0 ? floorShadow : c * .42f);
        }
    }

    bool LoadGame()
    {
        if (game) return true;
        var prefab = Resources.Load<GameObject>("RandomPlay");
        if (!prefab) return false;
        game = Instantiate(prefab, rooms, false).transform;
        game.name = "Random Play";
        // Its mesh colliders stay, on the Ignore Raycast layer: clicks and
        // touches pass through them, only CameraRoomFit asks them for walls.
        foreach (var t in game.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = RoomLayer;
        // Warm lamps for the room (his toon shaders ignore extra lights, so
        // only the room picks them up): pools of light instead of flat walls.
        void Lamp(Vector3 at, Color color, float intensity, float range)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(game, false);
            l.transform.localPosition = at;
            l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None;
        }
        // On a phone the room skips the shadow pass (only he casts one).
        if (MobileQuality.On)
            foreach (var r in game.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Color warm = new Color(1f, .78f, .55f), soft = new Color(1f, .88f, .74f), cool = new Color(.62f, .72f, 1f);
        // Wise's room: the red pendant lamp over the sofa, the floor lamp, the bed corner, a cool window fill.
        Lamp(new Vector3(2.2f, 6.9f, 3.4f), warm, 2.2f, 5.5f);
        Lamp(new Vector3(6.3f, 5.9f, 6.6f), soft, 1.4f, 3.2f);
        Lamp(new Vector3(1.0f, 6.2f, 6.6f), warm, 1.2f, 3.5f);
        Lamp(new Vector3(4.0f, 6.0f, -1.5f), cool, .8f, 5f);
        // The shop floor: the ceiling lamps and the counter's glow.
        Lamp(new Vector3(4.8f, 3.1f, -2.6f), warm, 2.4f, 6f);
        Lamp(new Vector3(4.8f, 3.1f, 2.6f), warm, 2.4f, 6f);
        Lamp(new Vector3(1.2f, 3.1f, 0f), soft, 1.8f, 5f);
        Lamp(new Vector3(8.2f, 2.0f, 0f), new Color(1f, .6f, .5f), 1.6f, 4f);
        return true;
    }

    void Update()
    {
        if (!seatOttoman && !game) return;
        bedSlide = Mathf.MoveTowards(bedSlide, bedSlideTarget, Time.deltaTime * 2.2f);
        float e = bedSlide * bedSlide * (3 - 2 * bedSlide);
        if (seatOttoman) seatOttoman.localScale = Vector3.one * Mathf.Max(.001f, e);
        if (game && game.gameObject.activeSelf)
        {
            // He stays where he is; the room slides so the bed comes under him.
            var turn = Quaternion.Euler(0, spot.yaw, 0);
            game.localRotation = turn;
            game.localPosition = -(turn * Vector3.Lerp(spot.stand, spot.sit, e));
        }
    }

    void PlaceSeat(bool snap)
    {
        bool bedroom = Current == Scene.Bedroom;   // the bed is the seat there
        if (!seatOttoman) seatOttoman = BuildOttoman();
        seatOttoman.gameObject.SetActive(!bedroom);
        bedSlideTarget = Sitting ? 1 : 0;
        if (snap) bedSlide = bedSlideTarget;
        Update();
    }

    // ---- building -------------------------------------------------------

    Material Lit(Color c)
    {
        if (lit.TryGetValue(c, out var m)) return m;
        var shader = Shader.Find("Universal Render Pipeline/Simple Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(shader) { name = "Room " + ColorUtility.ToHtmlStringRGB(c) };
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", .15f);
        lit[c] = m;
        return m;
    }

    Material Glow(Color c)
    {
        if (glow.TryGetValue(c, out var m)) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Glow " + ColorUtility.ToHtmlStringRGB(c) };
        m.SetColor("_BaseColor", c);
        glow[c] = m;
        return m;
    }

    static Transform Group(Transform parent, string name, Vector3 at, float yaw = 0)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = at;
        t.localRotation = Quaternion.Euler(0, yaw, 0);
        return t;
    }

    Renderer Block(Transform parent, string name, Vector3 center, Vector3 size, Color color, bool emissive = false,
        PrimitiveType shape = PrimitiveType.Cube, Vector3? euler = null)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
        go.transform.localScale = size;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = emissive ? Glow(color) : Lit(color);
        // The key light shines from the camera side, over the top: walls and
        // the ceiling must not shade him, so the set never casts shadows.
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return r;
    }

    // A round padded seat for sitting outside the bedroom.
    Renderer cushion, cushionBase;
    void PaintOttoman()
    {
        if (!cushion) return;
        bool stars = Current == Scene.Stars;
        Color e = Color.Lerp(element ?? Color.white, new Color(.5f, .5f, .6f), .5f);
        cushion.sharedMaterial = Lit(stars ? e * .55f : new Color(.62f, .48f, .62f));
        cushionBase.sharedMaterial = Lit(stars ? e * .26f : new Color(.30f, .26f, .34f));
    }

    Transform BuildOttoman()
    {
        var t = Group(transform, "Ottoman", Vector3.zero);
        cushion = Block(t, "Cushion", new Vector3(0, SeatTop - .1f, -.18f), new Vector3(.75f, .1f, .75f), new Color(.62f, .48f, .62f), false, PrimitiveType.Cylinder);
        cushionBase = Block(t, "Base", new Vector3(0, (SeatTop - .2f) / 2, -.18f), new Vector3(.7f, (SeatTop - .2f) / 2, .7f), new Color(.30f, .26f, .34f), false, PrimitiveType.Cylinder);
        t.localScale = Vector3.one * .001f;
        PaintOttoman();
        return t;
    }

    // The ottoman's cushion, for cloth to hang over its edge. A bed has none within reach.
    public static bool RoundSeat(out Vector3 centre, out float radius)
    {
        centre = Vector3.zero; radius = 0;
        if (!Instance || Instance.Current == Scene.Bedroom) return false;
        centre = Instance.origin + Instance.facing * new Vector3(0, 0, -.18f);
        radius = .375f;
        return true;
    }

    // The ottoman follows the character (who may have been turned) and the room.
    void LateUpdate()
    {
        if (seatOttoman) seatOttoman.SetPositionAndRotation(origin, facing);
    }
}
