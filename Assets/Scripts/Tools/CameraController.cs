using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
public class CameraController : MonoBehaviour
{
    public Transform rotateObject;
    public GameObject cameraPosGo;
    public List<Vector3> cameraPosList = new List<Vector3>();
    ChestTouch Chest => alternate ? alternate.GetComponent<ChestTouch>() : null;
    ActorLife Life => alternate ? alternate.GetComponent<ActorLife>() : null;
    SpringBones Springs => alternate ? alternate.GetComponent<SpringBones>() : null;

    enum Gesture
    {
        None,
        Touch,
        Pat,
        TurnActor,
        OrbitCamera,
        Pan,
        Pull,
        Grab
    }

    Gesture gesture;
    Mouse dragMouse;
    Camera view;
    Transform actor, defaultActor;
    StarRailWardrobeActor alternate, cachedWardrobe;
    readonly Dictionary<string, ShowcaseActor> exhibits = new Dictionary<string, ShowcaseActor>();
    internal IReadOnlyDictionary<string, ShowcaseActor> Exhibits => exhibits;
    ShowcaseActor exhibit;
    readonly Dictionary<string,(int style,float gloss,bool idle)> actorSettings =
        new Dictionary<string,(int,float,bool)>();
    internal string CurrentCharacter => currentCharacter;
    string currentCharacter = "Keqing";
    bool switching;
    WallpaperSession wallpaper;
    internal bool WallpaperSwitching => switching;
    int desktopButtons;
    bool desktopHover;
    Vector2 desktopPixel;
    // Host mode (this fork): the scene has no Keqing "keQing2" node. The
    // controller then starts on the first catalog character and the shared UI
    // lives on a host interaction without a body (StockingInteraction.Host).
    bool hostless;
    internal bool HasDefaultActor => !hostless;
    bool IsDefaultActor => !hostless && !alternate && !exhibit;
    StockingInteraction fabric;
    CharacterDrag character;
    Vector3 home, focus, framedHome;
    float framedAspect;
    Quaternion homeRotation, actorRotation;
    Vector2 previous, down, lastClick;
    float clickTime = -1;
    const float OrbitThreshold = 4f;
    const float TurnDegreesPerWidth = 540f;
    const float TurnVelocityResponse = 25f;
    const float TurnDamping = 11f;
    const float MaxTurnSpeed = 440f;
    const float StopTurnSpeed = 5f;
    float turnSpeed;
    bool empty, rotating;
#if UNITY_EDITOR
    void OnValidate()
    {
        if (!cameraPosGo)
            return;
        cameraPosList.Clear();
        foreach (Transform point in cameraPosGo.transform)
            cameraPosList.Add(point.position);
    }

#endif
    void Awake()
    {
        actor = defaultActor = rotateObject.Find("keQing2");
        if (!defaultActor)
        {
            hostless = true;
            currentCharacter = "";
            actor = defaultActor = new GameObject("DefaultAnchor").transform;
            defaultActor.SetParent(rotateObject, false);
            return;
        }
        character = new CharacterDrag(actor);
    }

    void Start()
    {
        if (!GetComponent<CameraRoomFit>()) gameObject.AddComponent<CameraRoomFit>();
        foreach (Transform child in rotateObject)
        {
            if (child == defaultActor || !child.TryGetComponent<ShowcaseActor>(out var item)) continue;
            item.Prepare();
            if (child.name == "Keqing" || child.name.Contains("/") || exhibits.ContainsKey(child.name)
                || child.GetComponentInChildren<StarRailWardrobeActor>(true)
                || child.GetComponentInChildren<Renderer>(true) == null || !(item.height > 0))
            {
                Debug.LogError("Invalid showcase actor: " + child.name, item);
                continue;
            }
            exhibits.Add(child.name, item);
        }
        view = GetComponent<Camera>();
        home = cameraPosList.Count > 0 ? cameraPosList[0] : transform.position;
        homeRotation = transform.rotation;
        actorRotation = actor.localRotation;
        ResetView();
        fabric = hostless ? StockingInteraction.Host(view) : new StockingInteraction(view, actor, character);
        wallpaper = WallpaperSession.TryAttach(this);
        if (hostless)
        {
            string first = FirstCharacter();
            if (first != null) SelectCharacter(first);
            else Debug.LogError("No character model yet: prepare it as README.md says (steps 2 to 4), then press Play again");
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        int fragment = Application.absoluteURL.IndexOf('#');
        if (fragment >= 0)
        {
            string requested = Application.absoluteURL.Substring(fragment + 1);
            if (exhibits.ContainsKey(requested))
                SelectCharacter(requested);
        }
        StartCoroutine(NotifyFirstFrame());
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void SilkSceneReady();

    System.Collections.IEnumerator NotifyFirstFrame()
    {
        yield return new WaitForEndOfFrame();
        // WebGLInput is not available here (no legacy input module); keyboard capture is harmless on a phone.
        SilkSceneReady();
#if VIEWER_ACTOR_BUNDLES
        int limit = SilkMipLimit();
        if (limit > 0) yield return StreamViewerDetail(limit);
#endif
    }
#endif

    static readonly HashSet<string> Gallery = new HashSet<string> { "Wriothesley", "Zhongli", "Childe", "Diluc", "Alhaitham", "Kaveh", "Neuvillette", "Itto", "Flins", "Kaeya", "Ayato", "Baizhu", "Thoma", "NeuvilletteSP", "Ororon", "Ifa", "DilucNight", "Valeriy", "KaeyaSail", "Phainon", "Mydei", "DanHeng", "Aventurine", "Blade", "Ratio", "JingYuan", "Anaxa", "AventurineWave", "Khaslana", "Argenti", "Boothill", "BladeSP", "DanHengTerra", "Jiaoqiu", "Moze", "Sunday", "Gallagher", "Luocha", "Ashveil", "Caelus", "Sampo", "Gepard", "Welt", "Manato", "Lighter", "Wise", "Lycaon", "Harumasa", "Hugo", "Billy", "Seth", "WiseBeach", "Anton", "Banyue", "BillyStar", "WiseSky" };
    internal static bool InGallery(string id) => Gallery.Contains(id);

    internal static string FirstCharacter()
    {
        var data = Resources.Load<TextAsset>("StarRail/Catalog");
        var ids = data ? JsonUtility.FromJson<CatalogIds>(data.text)?.ids : null;
        if (ids == null) return null;
        if (System.Array.IndexOf(ids, "Wriothesley") >= 0) return "Wriothesley";
        return System.Array.Find(ids, InGallery);
    }

    [System.Serializable] sealed class CatalogIds { public string[] ids; }

    internal void SelectCharacter(string id)
    {
        if (!InGallery(id) || switching || id == currentCharacter) return;
        CancelPointer();
        StartCoroutine(SwitchCharacter(id));
    }

#if UNITY_WEBGL && VIEWER_ACTOR_BUNDLES && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int SilkMipLimit();
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void SilkRequestMip(string textureName, int width);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int SilkMipSize();
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void SilkCopyMip(byte[] destination);

    // The packed page starts with Unity's small mips. Keep the texture instance
    // so every shared material and runtime material copy sees the same upgrade.
    System.Collections.IEnumerator StreamViewerDetail(int limit)
    {
        var textures = new List<Texture2D>();
        foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
            if (texture.name.StartsWith("ViewerMip-", System.StringComparison.Ordinal))
                textures.Add(texture);
        for (int width = 1024; width <= limit; width *= 2)
            foreach (var texture in textures)
            {
                if (!texture || texture.width * 2 != width) continue;
                while (switching || !IsDefaultActor) yield return null;
                SilkRequestMip(texture.name, width);
                int size;
                while ((size = SilkMipSize()) == 0) yield return null;
                if (size > 0) ApplyViewerDetail(texture, width, size, width == limit);
                yield return null;
            }
    }

    static void ApplyViewerDetail(Texture2D texture, int width, int size, bool last)
    {
        var tail = texture.GetRawTextureData();
        var pixels = new byte[size + tail.Length];
        SilkCopyMip(pixels);
        System.Buffer.BlockCopy(tail, 0, pixels, size, tail.Length);
        if (!texture.Reinitialize(width, width, texture.graphicsFormat, true))
        {
            Debug.LogWarning("Could not resize viewer texture: " + texture.name);
            return;
        }
        texture.LoadRawTextureData(pixels);
        texture.Apply(false, last);
    }

    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void SilkRequestActor(string id);
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern int SilkActorSize();
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void SilkCopyActor(byte[] destination);

    readonly Dictionary<string, GameObject> actorPrefabs = new Dictionary<string, GameObject>();

    // SelectCharacter serializes requests. Retain the loaded prefab, not the download buffer.
    System.Collections.IEnumerator FetchActor(string id)
    {
        SilkRequestActor(id);
        int size;
        while ((size = SilkActorSize()) == 0) yield return null;
        if (size < 0) yield break;
        byte[] bytes = new byte[size];
        SilkCopyActor(bytes);
        var load = AssetBundle.LoadFromMemoryAsync(bytes);
        bytes = null;
        yield return load;
        var bundle = load.assetBundle;
        if (!bundle) yield break;
        try
        {
            var request = bundle.LoadAssetAsync<GameObject>(id);
            yield return request;
            if (!(request.asset is GameObject prefab)) yield break;
            if (!prefab.TryGetComponent<StarRailWardrobeActor>(out var actor) || actor.characterId != id) yield break;
            // The shaders stay in the page: hand them to his materials.
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material) continue;
                    string part = material.name.Substring(material.name.LastIndexOf('_') + 1);
                    bool face = part.StartsWith("Face", System.StringComparison.Ordinal) || part.StartsWith("Eye", System.StringComparison.Ordinal);
                    var keywords = material.shaderKeywords;
                    int queue = material.renderQueue;
                    material.shader = Shader.Find(face ? "Silk/ToonFace" : "Silk/ToonBody");
                    material.shaderKeywords = keywords;
                    material.renderQueue = queue;
                }
            // A phone keeps one fetched character in memory; the browser keeps the files.
            if (MobileQuality.On) actorPrefabs.Clear();
            actorPrefabs.Add(id, prefab);
        }
        finally { bundle.Unload(false); }
    }
#endif

    System.Collections.IEnumerator SwitchCharacter(string id)
    {
        switching = true;
        fabric.SetCharacterLoading(true);
        StarRailWardrobeActor next = null;
        exhibits.TryGetValue(id, out var nextExhibit);
        if (cachedWardrobe && cachedWardrobe.characterId==id)
            next=cachedWardrobe;
        else if (!nextExhibit && id != "Keqing")
        {
            var request = Resources.LoadAsync<GameObject>("StarRail/Adapted/" + id);
            yield return request;
            var prefab = request.asset as GameObject;
#if UNITY_WEBGL && VIEWER_ACTOR_BUNDLES && !UNITY_EDITOR
            if (!prefab)
            {
                // Not part of the page: a file of his own.
                if (!actorPrefabs.ContainsKey(id)) yield return FetchActor(id);
                actorPrefabs.TryGetValue(id, out prefab);
            }
#endif
            if (prefab)
            {
                var instance = Instantiate(prefab, rotateObject, false);
                instance.SetActive(false);
                next = instance.GetComponent<StarRailWardrobeActor>();
                if (!next) Destroy(instance);
            }
            if (!next)
            {
                switching = false;
                fabric.SetCharacter(currentCharacter, alternate, exhibit);
                Debug.LogWarning("Character resource is not available: " + id);
                yield break;
            }
            next.transform.localPosition = defaultActor.localPosition;
            next.transform.localRotation = actorRotation;
            next.transform.localScale = defaultActor.localScale;
            next.BindSharedStage();
            if (next.authoredRig && !next.GetComponent<ChestTouch>()) next.gameObject.AddComponent<ChestTouch>();
            if (next.authoredRig && !next.GetComponent<ActorPoses>()) next.gameObject.AddComponent<ActorPoses>();
            if (next.authoredRig && !next.GetComponent<ActorLife>()) next.gameObject.AddComponent<ActorLife>();
            if (next.authoredRig && !next.GetComponent<SpringBones>()) next.gameObject.AddComponent<SpringBones>();
            if (next.stockingData)
            {
                next.AttachStockings(view, fabric.audio);
                // Keep the one expensive cloth solver alive across roster changes.
                cachedWardrobe=next;
            }
            else if (actorSettings.TryGetValue(id,out var saved))
            {
                next.SelectStyle(saved.style);
                next.SetGloss(saved.gloss);
                if(saved.idle!=next.Idle)next.ToggleIdle();
            }
        }

        if (alternate)
        {
            alternate.gameObject.SetActive(false);
            if (alternate!=cachedWardrobe)
            {
                actorSettings[currentCharacter]=(alternate.StyleIndex,alternate.Gloss,alternate.Idle);
                Destroy(alternate.gameObject);
            }
        }

        if (exhibit) exhibit.gameObject.SetActive(false);
        exhibit = nextExhibit;
        alternate = next;
        currentCharacter = id;
        defaultActor.gameObject.SetActive(IsDefaultActor);
        actor = exhibit ? exhibit.transform : alternate ? alternate.transform : defaultActor;
        actor.gameObject.SetActive(true);
        ResetView();
        switching = false;
        fabric.SetCharacter(id, alternate, exhibit);
#if UNITY_WEBGL && !UNITY_EDITOR
        // The one who left is destroyed at the end of the frame; then his
        // textures can go, which a phone needs.
        yield return null;
        if (MobileQuality.On) Resources.UnloadUnusedAssets();
#endif
    }

    public void ResetView()
    {
        turnSpeed = 0;
        transform.SetPositionAndRotation(home, homeRotation);
        actor.localRotation = exhibit ? exhibit.InitialRotation : actorRotation;
        if (alternate && alternate.Stockings != null) alternate.CancelGrip();
        closeUp = WantsCloseUp;
        focus = HomeFocus;
        FrameHome();
    }

    // A phone held upright starts closer: ears to knees instead of the whole
    // figure, so touches land on something. Sitting lowers the frame.
    const float CloseStand = 1.27f, CloseSit = .95f, CloseDistance = .74f;
    bool closeUp;
    float closeY = CloseStand;
    bool WantsCloseUp => MobileQuality.On && !exhibit && view.aspect < 1;

    void FollowCloseUp(float dt)
    {
        float y = Seated ? CloseSit : CloseStand;
        if (closeUp == WantsCloseUp && (!closeUp || closeY == y)) return;
        bool atHome = AtHomeView;
        closeUp = WantsCloseUp;
        closeY = Mathf.Abs(closeY - y) < .002f ? y : Mathf.Lerp(closeY, y, 1 - Mathf.Exp(-6 * dt));
        if (!atHome) return;
        focus = HomeFocus;
        FrameHome();
    }

    Vector3 HomeFocus => actor.position + Vector3.up * (exhibit ? exhibit.height * .5f : closeUp ? closeY : .8f);
    bool AtHomeView => (transform.position - framedHome).sqrMagnitude < 1e-8f &&
        Quaternion.Angle(transform.rotation, homeRotation) < .01f &&
        (focus - HomeFocus).sqrMagnitude < 1e-8f;

    internal void ToggleTPose()
    {
        if (exhibit) { exhibit.SetPlaying(!exhibit.Playing); return; }
        bool adjustView = AtHomeView;
        if (IsDefaultActor) fabric.ToggleTPose(); else alternate.ToggleIdle();
        if (adjustView)
            FrameHome();
        else
            framedHome = home;
    }

    void FrameHome()
    {
        framedAspect = view.aspect;
        if (exhibit)
        {
            framedHome = HomeFocus + (home - defaultActor.position - Vector3.up * .8f) * (exhibit.height / 1.6f);
            transform.position = framedHome;
            return;
        }
        framedHome = home;
        if (closeUp)
            framedHome = HomeFocus - homeRotation * Vector3.forward * (Vector3.Distance(home, defaultActor.position + Vector3.up * .8f) * CloseDistance);
        transform.position = framedHome;
        if (!IsDefaultActor || !character.ShowingTPose) return;

        // In a perspective view the distance from viewport center scales as
        // z / (z + retreat). Reserve room beyond the last finger joint for the skin.
        const float safeHalfWidth = .42f;
        float retreat = 0;
        foreach (var joint in character.handBones)
        {
            var p = view.WorldToViewportPoint(joint.position);
            retreat = Mathf.Max(retreat, p.z * (Mathf.Abs(p.x - .5f) / safeHalfWidth - 1f));
        }
        framedHome -= transform.forward * retreat;
        transform.position = framedHome;
    }

    Vector3 OnPlane(Vector2 pixel, Vector3 anchor)
    {
        var ray = view.ScreenPointToRay(pixel);
        var plane = new Plane(transform.forward, anchor);
        return plane.Raycast(ray, out float d) ? ray.GetPoint(d) : anchor;
    }

    Vector3 ZoomAnchor(Vector2 pixel)
    {
        if (alternate)
            return alternate.TryPick(view, pixel, out var point) ? point : OnPlane(pixel, focus);

        var hit = IsDefaultActor ? fabric.Pick(pixel) : exhibit.Pick(view.ScreenPointToRay(pixel));
        return hit.hit ? hit.world : OnPlane(pixel, focus);
    }

    // The camera always looks at the character's own vertical axis, so a
    // turn never swings him out of frame: zooming picks the height under the
    // cursor (face, chest, legs) but stays centred on him.
    float AxisMin => actor.position.y + .15f;
    float AxisMax => actor.position.y + (exhibit ? exhibit.height : 1.85f);

    Vector3 OnAxis(float y) => new Vector3(actor.position.x, Mathf.Clamp(y, AxisMin, AxisMax), actor.position.z);

    public void Zoom(Vector2 pixel, float amount)
    {
        Vector3 anchor = ZoomAnchor(pixel);
        // Per wheel notch: 60 % of the way in, 25 % out. A pinch comes in many
        // small parts, so the share follows the amount.
        float follow = 1 - Mathf.Pow(amount > 0 ? .4f : .75f, Mathf.Abs(amount));
        Vector3 target = OnAxis(Mathf.Lerp(focus.y, anchor.y, follow));
        Vector3 toTarget = target - transform.position;
        float depth = toTarget.magnitude;
        if (depth <= 1e-4f)
            return;
        float next = Mathf.Clamp(depth * Mathf.Pow(.82f, amount), .55f, StageBackdrop.MaxCameraDistance);
        Vector3 dir = toTarget / depth;
        transform.SetPositionAndRotation(target - dir * next, Quaternion.LookRotation(dir));
        focus = target;
    }

    void Update()
    {
        if (wallpaper && wallpaper.Paused) return;
        if (IsDefaultActor) fabric?.body.BeforeAnimation();
    }
    bool Seated => alternate && alternate.GetComponent<ActorPoses>() is ActorPoses p && p.Sitting;

    void TurnActor(float pixels, float dt)
    {
        if (Seated)
        {
            // He sits on the furniture: move the camera around him instead,
            // within the side of the room that is built.
            turnSpeed = 0;
            OrbitYaw(pixels * .8f);
            return;
        }
        // Rotate just the character. The stage also contains the floor and sky.
        // A close-up needs finer control, independent of the last zoom anchor.
        float homeDepth = Mathf.Max(.01f, Vector3.Dot(actor.position - home, homeRotation * Vector3.forward));
        float depth = Vector3.Dot(actor.position - transform.position, transform.forward);
        float scale = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0, depth / homeDepth)), .7f, 1f);
        float width = Mathf.Max(1, Mathf.Min(view.pixelWidth, view.pixelHeight * 1.5f));
        float angle = -pixels * TurnDegreesPerWidth * scale / width;
        if (angle != 0)
            actor.Rotate(Vector3.up, angle, Space.World);
        if (dt <= 0)
            return;

        // Follow the drag directly. Filter only the velocity used on release.
        float speed = Mathf.Clamp(angle / dt, -MaxTurnSpeed, MaxTurnSpeed);
        if (speed * turnSpeed < 0)
            turnSpeed = 0;
        turnSpeed = Mathf.Lerp(turnSpeed, speed, 1f - Mathf.Exp(-TurnVelocityResponse * dt));
    }

    void CoastActor(float dt)
    {
        if (Mathf.Abs(turnSpeed) <= StopTurnSpeed)
        {
            turnSpeed = 0;
            return;
        }

        // Integrate the decay across this frame so the glide is consistent
        // on different refresh rates and after a slow frame.
        float nextSpeed = turnSpeed * Mathf.Exp(-TurnDamping * dt);
        actor.Rotate(Vector3.up, (turnSpeed - nextSpeed) / TurnDamping, Space.World);
        turnSpeed = nextSpeed;
    }

    void OrbitYaw(float pixels)
    {
        float step = pixels * 240f / Mathf.Max(1, view.pixelWidth);
        var backdrop = StageBackdrop.Instance;
        if (backdrop)
        {
            Vector3 home = backdrop.Facing * Vector3.forward;
            Vector3 now = Vector3.ProjectOnPlane(transform.position - focus, Vector3.up);
            float yaw = Vector3.SignedAngle(home, now, Vector3.up);
            step = Mathf.Clamp(yaw + step, -60, 60) - yaw;
        }
        transform.RotateAround(focus, Vector3.up, step);
    }

    void Orbit(Vector2 delta)
    {
        float pitch = Mathf.DeltaAngle(0, transform.eulerAngles.x);
        float next = Mathf.Clamp(pitch - delta.y * 120f / Mathf.Max(1, view.pixelHeight), -20, 45);
        transform.RotateAround(focus, Vector3.up, delta.x * 240f / Mathf.Max(1, view.pixelWidth));
        transform.RotateAround(focus, transform.right, next - pitch);
    }

    void UpdateFabric(Vector2 pixel, bool hover)
    {
        if (exhibit)
        {
            fabric.audio.Tick(Time.unscaledDeltaTime, false);
            fabric.TickPanel();
            return;
        }
        if (IsDefaultActor) { fabric.Update(pixel,hover); return; }
        if (!alternate)
        {
            fabric.audio.Tick(Time.unscaledDeltaTime, false);
            fabric.TickPanel();
            return;
        }
        // Pick the pose seen on the previous frame, then remove the procedural
        // layer and evaluate this frame's animation before simulating the outfit.
        alternate.Tick(Time.unscaledDeltaTime);
        if (alternate.Stockings != null)
        {
            alternate.Stockings.body.OutfitWind = fabric.Wind;
            alternate.Stockings.Update(pixel,hover);
            fabric.TickPanel();
        }
        else
        {
            fabric.audio.Tick(Time.unscaledDeltaTime,false);
            fabric.UpdatePointer(pixel, hover, Mathf.Min(.05f, Time.unscaledDeltaTime), alternate);
        }
        alternate.UpdateFace();
    }

    Light keyLight;

    // The key light turns with the camera: whatever side the viewer orbits to
    // stays front-lit (never a black back-lit silhouette), and the floor shadow
    // still falls away from the light. The Light panel angle is an offset from
    // the view direction, kept in the front half so it can't back-light him.
    void FollowKeyLight()
    {
        if (UIEvents.KeyLightLocked) return;
        if (!keyLight)
        {
            foreach (var l in FindObjectsOfType<Light>())
                if (l.type == LightType.Directional) { keyLight = l; break; }
            if (!keyLight) return;
        }
        float offset = Mathf.Clamp(Mathf.DeltaAngle(0, UIEvents.KeyLightAngle), -70f, 70f);
        keyLight.transform.rotation = Quaternion.Euler(38, transform.eulerAngles.y + offset, 0);
    }

    public Vector3 Focus => focus;

    void LateUpdate()
    {
        FollowKeyLight();
        if (wallpaper && !wallpaper.Interactive)
        {
            if (wallpaper.Paused || fabric == null || switching)
            {
                // Pause/transition invalidation is handled once by WallpaperSession.
                return;
            }
            wallpaper.Pointer?.Publish(actor,view);
            wallpaper.Pointer?.Dispatch(this);
            ProcessPointer(desktopPixel,false,0,false,false,false,
                (desktopButtons&1)!=0,(desktopButtons&2)!=0,(desktopButtons&4)!=0,
                null,Time.unscaledDeltaTime,true);
            UpdateFabric(desktopPixel,desktopHover&&gesture==Gesture.None);
            return;
        }
        if (IsDefaultActor && character.ShowingTPose && !Mathf.Approximately(framedAspect, view.aspect) && AtHomeView)
            FrameHome();
        // Keep one coordinate source until release, even if another pointing
        // device becomes current while the button is held.
        if (dragMouse != null && !dragMouse.added)
            CancelPointer();
        FollowCloseUp(Time.unscaledDeltaTime);
        if (dragMouse == null && fabric != null && !switching && HandleTouch())
            return;
        var mouse = dragMouse ?? Mouse.current;
        var keyboard = Keyboard.current;
        var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        if (selected && selected.TryGetComponent<UnityEngine.UI.InputField>(out var textField) && textField.isFocused)
            keyboard = null;
        if (mouse == null || fabric == null || switching)
            return;
        Vector2 pixel = mouse.position.ReadValue();
        if (!Application.isFocused)
        {
            UpdateFabric(pixel, false);
            return;
        }

        bool pointerPressed = mouse.leftButton.wasPressedThisFrame ||
                              mouse.rightButton.wasPressedThisFrame ||
                              mouse.middleButton.wasPressedThisFrame;
        if (pointerPressed)
            turnSpeed = 0;
        if (pointerPressed || (keyboard != null && keyboard.anyKey.wasPressedThisFrame))
            fabric.UnlockAudio();

        if (IsDefaultActor && keyboard != null && keyboard.fKey.wasPressedThisFrame)
            fabric.Pin();
        if (keyboard != null && keyboard.hKey.wasPressedThisFrame)
            fabric.ToggleInterface();
        if (keyboard != null && keyboard.pKey.wasPressedThisFrame)
            fabric.CaptureScreenshot();
        bool ui = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
        if (keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed) && keyboard.zKey.wasPressedThisFrame)
            UndoTear();
        ProcessPointer(pixel,ui,mouse.scroll.y.ReadValue(),
            mouse.leftButton.wasPressedThisFrame,mouse.rightButton.wasPressedThisFrame,mouse.middleButton.wasPressedThisFrame,
            mouse.leftButton.isPressed,mouse.rightButton.isPressed,mouse.middleButton.isPressed,
            mouse,Time.unscaledDeltaTime,true);
        UpdateFabric(pixel, gesture == Gesture.None && !ui && pixel.x >= 0 && pixel.y >= 0 && pixel.x < Screen.width && pixel.y < Screen.height);
    }

    // Phones (WebGL in a mobile browser): one finger is the left button
    // (turn him, lift the coat, stroke the tail, touch, pat), two fingers
    // pinch to zoom and drag to orbit the camera. The browser also sends
    // mouse events made up from the touches: those are ignored for a moment
    // after a touch so nothing happens twice.
    static float Finger => MobileQuality.On ? 2 : 1;   // a finger wobbles more than a mouse, on a denser screen
    int touchMode;
    float touchPinch, touchQuietUntil;
    Vector2 touchLast;

    bool HandleTouch()
    {
        var screen = Touchscreen.current;
        if (screen == null) return false;
        int count = 0;
        Vector2 a = default, b = default;
        foreach (var t in screen.touches)
        {
            if (!t.press.isPressed) continue;
            if (count == 0) a = t.position.ReadValue(); else if (count == 1) b = t.position.ReadValue();
            count++;
        }
        float dt = Time.unscaledDeltaTime;
        if (count == 0)
        {
            if (touchMode == 0) return Time.unscaledTime < touchQuietUntil;
            if (touchMode == 3) { touchMode = 0; return false; }   // it was a UI tap
            // Release whatever the fingers were doing.
            ProcessPointer(touchLast, false, 0, false, false, false, false, false, false, null, dt, true);
            touchMode = 0;
            touchQuietUntil = Time.unscaledTime + .6f;
            UpdateFabric(touchLast, false);
            return true;
        }
        touchQuietUntil = Time.unscaledTime + .6f;
        turnSpeed = 0;
        fabric.UnlockAudio();
        if (count >= 2)
        {
            Vector2 mid = (a + b) * .5f;
            float pinch = (a - b).magnitude;
            if (touchMode != 2)
            {
                // From one finger to two: let go of the first gesture.
                if (touchMode == 1) ProcessPointer(touchLast, false, 0, false, false, false, false, false, false, null, dt, true);
                touchMode = 2;
                touchPinch = pinch;
                ProcessPointer(mid, false, 0, false, true, false, false, true, false, null, dt, true);
            }
            else
            {
                float step = (pinch - touchPinch) / Mathf.Max(40f, Screen.height * .06f);
                if (Mathf.Abs(step) > .01f) { Zoom(mid, step); touchPinch = pinch; }
                ProcessPointer(mid, false, 0, false, false, false, false, true, false, null, dt, true);
            }
            touchLast = mid;
        }
        else if (touchMode != 2)   // after a pinch, wait until both fingers are up
        {
            bool began = touchMode == 0;
            bool ui = began && EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            if (began && ui) { touchMode = 3; return false; }   // a button: the UI module handles it
            if (touchMode == 3) return false;
            touchMode = 1;
            ProcessPointer(a, false, 0, began, false, false, true, false, false, null, dt, true);
            touchLast = a;
            UpdateFabric(a, false);
        }
        return true;
    }

    // Keep the input state machine shared with WebGL and normal edit mode.
    void ProcessPointer(Vector2 pixel,bool ui,float scroll,bool leftDown,bool rightDown,bool middleDown,
        bool leftHeld,bool rightHeld,bool middleHeld,Mouse mouse,float dt,bool advanceIdle)
    {
        if (gesture == Gesture.None && !ui)
        {
            if (scroll != 0)
            {
                turnSpeed = 0;
                Zoom(pixel, Mathf.Sign(scroll));
            }
            if (middleDown)
                gesture = Gesture.Pan;
            else if (rightDown)
            {
                gesture = Gesture.OrbitCamera;
                empty = false;
            }
            else if (leftDown)
            {
                var hit = IsDefaultActor ? fabric.Pick(pixel) : default(StockingSurface.Hit);
                empty = !hit.hit;
                if (IsDefaultActor && fabric.CanGrab(hit))
                {
                    fabric.Begin(hit, pixel);
                    gesture = Gesture.Pull;
                }
                else if (Life && Life.TryClap(view, pixel))
                {
                    empty = false;
                    gesture = Gesture.Pat;
                }
                else if (Springs && Springs.TryGrab(view, pixel))
                {
                    // The coat hem or the tail: lift it, stroke the tail.
                    empty = false;
                    gesture = Gesture.Grab;
                }
                // The upstream cloth pull dents the mesh: only for characters without touch zones.
                else if (!Chest && alternate && alternate.TryBegin(view, pixel))
                {
                    if (alternate.HoldingBodice) fabric.BeginPointer(pixel);
                    empty = false;
                    gesture = Gesture.Pull;
                }
                else if (Chest && Chest.TryBegin(view, pixel))
                {
                    empty = false;
                    gesture = Gesture.Touch;
                }
                else if (Life && Life.TryPat(view, pixel))
                {
                    empty = false;
                    gesture = Gesture.Pat;
                }
                else gesture = Gesture.TurnActor;
            }

            if (gesture != Gesture.None)
            {
                dragMouse = mouse;
                down = previous = pixel;
                rotating = false;
                if (gesture != Gesture.TurnActor || !empty)
                    clickTime = -1;
            }
        }

        Vector2 delta = pixel - previous;
        switch (gesture)
        {
            case Gesture.None:
                if (advanceIdle && turnSpeed != 0)
                    CoastActor(dt);
                break;
            case Gesture.Pull:
                if (IsDefaultActor) fabric.Drag(pixel, leftHeld);
                else alternate.Drag(pixel, leftHeld);
                if (!leftHeld)
                    EndGesture();
                break;
            case Gesture.Grab:
                if (Springs) Springs.DragGrab(view, pixel, leftHeld);
                if (!leftHeld || !Springs)
                    EndGesture();
                break;
            case Gesture.Pat:
                if (Life) Life.Pat(delta);
                if (!leftHeld || !Life)
                {
                    if (Life) Life.EndPat();
                    EndGesture();
                }
                break;
            case Gesture.Touch:
                // A drag that starts on a shoulder, arm or the back turns him.
                // (over the stomach only a longer one: short strokes tickle).
                if (Chest && leftHeld && Chest.Zone != "chest" && (Chest.Zone != "abs" || Mathf.Abs(pixel.x - down.x) > Screen.width * .22f) && (pixel - down).sqrMagnitude > 28 * 28 * Finger * Finger)
                {
                    Chest.Drag(view, pixel, false);
                    gesture = Gesture.TurnActor;
                    rotating = true;
                    empty = false;
                    break;
                }
                if (Chest) Chest.Drag(view, pixel, leftHeld);
                if (!leftHeld || !Chest)
                    EndGesture();
                break;
            case Gesture.Pan:
                Vector3 shift = OnPlane(previous, focus) - OnPlane(pixel, focus);
                float lift = Mathf.Clamp(focus.y + shift.y, AxisMin, AxisMax) - focus.y;
                transform.position += Vector3.up * lift;
                focus += Vector3.up * lift;
                if (!middleHeld)
                    EndGesture();
                break;
            case Gesture.TurnActor:
            case Gesture.OrbitCamera:
                // Consume the click tolerance once, then follow even small reversals.
                if (!rotating)
                {
                    Vector2 travel = pixel - down;
                    if (travel.sqrMagnitude > OrbitThreshold * OrbitThreshold * Finger * Finger)
                    {
                        rotating = true;
                        clickTime = -1;
                        delta = travel - travel.normalized * (OrbitThreshold * Finger);
                    }
                }
                bool orbit = gesture == Gesture.OrbitCamera;
                bool pressed = (orbit ? rightHeld : leftHeld);
                if (rotating)
                {
                    if (orbit && delta.sqrMagnitude > 0)
                    {
                        TurnActor(delta.x, dt);
                        Orbit(new Vector2(0, delta.y));
                    }
                    else if (!orbit && (pressed || delta.x != 0))
                        TurnActor(delta.x, dt);
                }
                if (!pressed)
                {
                    if (empty && !rotating)
                    {
                        if (Time.unscaledTime - clickTime < .33f && (pixel - lastClick).sqrMagnitude < (MobileQuality.On ? 80 * 80 : 100))
                        {
                            ResetView();
                            clickTime = -1;
                        }
                        else
                        {
                            clickTime = Time.unscaledTime;
                            lastClick = pixel;
                        }
                    }

                    EndGesture(coast: rotating);
                }

                break;
        }

        previous = pixel;
    }

    internal void ReceiveWallpaperPointer(int type,Vector2 pixel,int value)
    {
        if (!wallpaper || wallpaper.Interactive || wallpaper.Paused || fabric == null || switching)
            return;
        if (type == WallpaperPointerInput.Cancel)
        {
            ResetWallpaperPointer();
            return;
        }
        if (type == WallpaperPointerInput.Leave)
        {
            desktopHover=false;
            return;
        }
        desktopPixel=pixel;
        desktopHover=true;
        if(type==WallpaperPointerInput.Move) return;
        bool leftDown=false,rightDown=false,middleDown=false;
        float scroll=0;
        if(type==WallpaperPointerInput.Down)
        {
            desktopButtons|=value;
            leftDown=(value&1)!=0;
            rightDown=(value&2)!=0;
            middleDown=(value&4)!=0;
            turnSpeed=0;
            fabric.UnlockAudio();
        }
        else if(type==WallpaperPointerInput.Up) desktopButtons&=~value;
        else if(type==WallpaperPointerInput.Wheel) scroll=value;
        ProcessPointer(pixel,false,scroll,leftDown,rightDown,middleDown,
            (desktopButtons&1)!=0,(desktopButtons&2)!=0,(desktopButtons&4)!=0,
            null,Time.unscaledDeltaTime,false);
    }

    internal void ResetWallpaperPointer()
    {
        if(desktopButtons!=0||desktopHover||gesture!=Gesture.None||turnSpeed!=0)
            CancelPointer();
        desktopButtons=0;
        desktopHover=false;
    }

    public void UndoTear()
    {
        EndGesture();
        clickTime = -1;
        if (exhibit) return;
        if (IsDefaultActor) fabric?.Undo(); else alternate.UndoHem();
    }

    public void Repair()
    {
        EndGesture();
        clickTime = -1;
        if (exhibit) return;
        if (IsDefaultActor) fabric?.Repair(); else alternate.ResetFabric();
    }

    void EndGesture(bool coast = false)
    {
        if (!coast)
            turnSpeed = 0;
        gesture = Gesture.None;
        dragMouse = null;
    }

    public void CancelPointer()
    {
        EndGesture();
        clickTime = -1;
        if (IsDefaultActor) fabric?.Cancel();
        else if (alternate)
        {
            alternate.CancelGrip();
            if (alternate.Stockings == null) fabric?.HidePointer();
        }
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && (!wallpaper || wallpaper.Interactive))
            CancelPointer();
    }

    internal void SetWallpaperPresentation(bool interactive) => fabric?.SetWallpaperPresentation(interactive);

    internal WallpaperSnapshot CaptureWallpaperSnapshot()
    {
        var state = new WallpaperSnapshot
        {
            character = currentCharacter,
            style = exhibit ? -1 : IsDefaultActor ? fabric.wardrobe.Index : alternate.StyleIndex,
            gloss = exhibit ? 0 : IsDefaultActor ? fabric.wardrobe.Gloss : alternate.Gloss,
            cameraPosition = transform.position,
            cameraRotation = transform.rotation,
            actorRotation = actor.localRotation,
            focus = focus,
            idle = exhibit ? exhibit.Playing : IsDefaultActor ? !character.ShowingTPose : alternate.Idle
        };
        fabric.CaptureWallpaperControls(state);
        return state;
    }

    internal void RestoreWallpaperSnapshot(WallpaperSnapshot state)
    {
        if (state == null) return;
        if (exhibit) exhibit.SetPlaying(state.idle);
        else if (IsDefaultActor)
        {
            fabric.SelectStyle(Mathf.Clamp(state.style,0,fabric.wardrobe.styles.Length-1));
            fabric.wardrobe.SetGloss(Mathf.Clamp01(state.gloss));
            if (character.ShowingTPose == state.idle) fabric.ToggleTPose();
        }
        else
        {
            alternate.SelectStyle(Mathf.Clamp(state.style,-1,alternate.Styles.Length-1));
            alternate.SetGloss(Mathf.Clamp01(state.gloss));
            if (alternate.Idle != state.idle) alternate.ToggleIdle();
        }
        if (Finite(state.cameraPosition) && Finite(state.focus) &&
            ValidRotation(state.cameraRotation) && ValidRotation(state.actorRotation) &&
            state.cameraPosition.sqrMagnitude < 1000 && state.focus.sqrMagnitude < 1000 &&
            Vector3.Distance(state.cameraPosition,state.focus) > .1f)
        {
            transform.SetPositionAndRotation(state.cameraPosition,state.cameraRotation);
            focus = state.focus;
            actor.localRotation = state.actorRotation;
        }
        fabric.RestoreWallpaperControls(state);
    }

    static bool Finite(Vector3 v) => !float.IsNaN(v.sqrMagnitude) && !float.IsInfinity(v.sqrMagnitude);
    static bool ValidRotation(Quaternion q)
    {
        float length = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
        return length > .95f && length < 1.05f;
    }

    void OnDisable() => CancelPointer();
    void OnDestroy()
    {
        fabric?.Dispose();
        if (cachedWardrobe) Destroy(cachedWardrobe.gameObject);
        if (alternate && alternate!=cachedWardrobe) Destroy(alternate.gameObject);
    }
}
