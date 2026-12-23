using UnityEngine;

// Touch the upper body of an authored actor (Manato and later male
// characters).
//
// The chest is soft: each pectoral has its own bone (胸.L / 胸.R) and is a
// point mass on a damped spring. Pressing pushes that bone in, kneading slides
// it, letting go makes it bounce, and turning, breathing and flinching make it
// sway. Only the vertices skinned to those bones move, so the coat, the back
// and the fingers stay firm (the old shader dent moved everything nearby).
//
// Shoulders, arms, abs and back are firm: a touch there nudges the whole bone
// a little, like a flinch. The head is left to ActorLife (pat, cheek poke),
// and nothing below the belt reacts.
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)] // after the pose and the look-at have been applied
public sealed class ChestTouch : MonoBehaviour
{
    static readonly int CenterId = Shader.PropertyToID("_ChestPressCenter");
    static readonly int OffsetId = Shader.PropertyToID("_ChestPressOffset");
    static readonly int[] JiggleOffsetId = { Shader.PropertyToID("_ChestJiggleOffsetL"), Shader.PropertyToID("_ChestJiggleOffsetR") };

    [Header("Chest press")]
    [Tooltip("How far a pectoral sinks while held, metres.")]
    public float depth = .022f;
    [Tooltip("Largest sideways squeeze following the cursor, metres.")]
    public float squeeze = .028f;

    [Header("Jelly (each pectoral lags behind the body's motion)")]
    public float jiggleStiffness = 34f;
    public float jiggleDamping = 1.5f;
    [Tooltip("How much of the lag is shown.")]
    public float jiggleGain = 2.6f;
    [Tooltip("Largest shown offset of a pectoral, metres.")]
    public float jiggleLimit = .032f;
    [Tooltip("Breathing lift of the pectorals, metres.")]
    public float breathLift = .0025f;

    [Header("Firm parts (shoulders, arms, abs, back)")]
    [Tooltip("How far the touched spot gives way, metres.")]
    public float nudge = .012f;

    SkinnedMeshRenderer body;
    Transform chest, leftThigh, rightThigh, neck, pelvis, spine;
    readonly Transform[] limb = new Transform[8]; // L/R clavicle, upper arm, forearm, hand
    MeshCollider probe;
    Mesh baked;
    float scale = 1;

    // Pectoral bones (0 = left, 1 = right) and their springs, in world space.
    readonly Transform[] pec = new Transform[2];
    readonly Vector3[] pecRest = new Vector3[2];
    readonly Vector3[] pecOffset = new Vector3[2];
    readonly Vector3[] pecVelocity = new Vector3[2];
    readonly Vector3[] pecLastPos = new Vector3[2];
    readonly Vector3[] pecPress = new Vector3[2];
    readonly Vector3[] pecPressVelocity = new Vector3[2];
    bool pecReady;

    // The current touch.
    bool held;
    int pressedSide = -1;
    Transform anchorBone;
    Vector3 anchorLocal, normalLocal;
    Vector2 downPixel;
    Vector3 target;
    float hold;

    // Firm-part nudge: a world-space spring offset of the touched spot, shown
    // by turning the touched bone. The applied turn is undone next frame.
    Vector3 nudgeOffset, nudgeVelocity;
    Transform nudgeBone;
    Vector3 nudgeLocal;
    Quaternion nudgeBase, nudgeSet;
    bool nudgeApplied;

    // Which part of the body the last touch landed on (chest, abs, back,
    // shoulder, arm).
    public string Zone { get; private set; } = "";
    internal bool Active => held;

    void Awake()
    {
        scale = Mathf.Abs(transform.lossyScale.y);
        string[] limbNames = { "Bip001 L Clavicle", "Bip001 L UpperArm", "Bip001 L Forearm", "Bip001 L Hand",
                               "Bip001 R Clavicle", "Bip001 R UpperArm", "Bip001 R Forearm", "Bip001 R Hand" };
        Transform spine1 = null;
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name == "Body") body = r;
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            switch (t.name)
            {
                case "Bip001 Spine2": chest = t; break;
                case "Bip001 Spine1": spine1 = t; break;
                case "Bip001 Spine": spine = t; break;
                case "Bip001 Neck": neck = t; break;
                case "Bip001 Pelvis": pelvis = t; break;
                case "Bip001 L Thigh": leftThigh = t; break;
                case "Bip001 R Thigh": rightThigh = t; break;
                case "胸.L": pec[0] = t; break;
                case "胸.R": pec[1] = t; break;
            }
            int i = System.Array.IndexOf(limbNames, t.name);
            if (i >= 0) limb[i] = t;
        }
        if (!chest) chest = spine1;
        outfit = GetComponent<ActorOutfit>();
        for (int s = 0; s < 2; s++)
            if (pec[s]) pecRest[s] = pec[s].localPosition;
        ClearShader();
    }

    Vector3 Right => leftThigh && rightThigh ? Vector3.ProjectOnPlane(rightThigh.position - leftThigh.position, Vector3.up).normalized : transform.right;
    Vector3 Forward => Vector3.Cross(Right, Vector3.up);

    void Start()
    {
        // Every pose change gives the chest a little jelly bounce.
        var poses = GetComponent<ActorPoses>();
        if (poses) poses.Changed += () => Bounce(Vector3.up * .25f * scale);
    }

    // A short bounce of both pectorals (pose change, release, a pat, praise).
    internal void Bounce(Vector3 impulse)
    {
        for (int s = 0; s < 2; s++) pecVelocity[s] += impulse * (s == 0 ? 1 : .85f);
    }

    static void ClearShader()
    {
        // The vertex-stage dent is no longer used: keep it switched off.
        Shader.SetGlobalVector(OffsetId, Vector4.zero);
        Shader.SetGlobalVector(CenterId, new Vector4(0, -1000, 0, 0));
        for (int s = 0; s < 2; s++) Shader.SetGlobalVector(JiggleOffsetId[s], Vector4.zero);
    }

    void OnDisable()
    {
        held = false;
        pressedSide = -1;
        UndoNudge();
        for (int s = 0; s < 2; s++)
        {
            if (pec[s]) pec[s].localPosition = pecRest[s];
            pecOffset[s] = pecVelocity[s] = pecPress[s] = pecPressVelocity[s] = Vector3.zero;
        }
        nudgeOffset = nudgeVelocity = Vector3.zero;
        pecReady = false;
        ClearShader();
    }

    void OnDestroy()
    {
        if (baked) Destroy(baked);
        if (probe) Destroy(probe.gameObject);
    }

    bool Probe(SkinnedMeshRenderer surface, Ray ray, ref RaycastHit hit, ref float nearest)
    {
        surface.BakeMesh(baked, true);
        probe.transform.SetPositionAndRotation(surface.transform.position, surface.transform.rotation);
        probe.transform.localScale = Vector3.one;
        probe.sharedMesh = null;
        probe.sharedMesh = baked;
        if (!probe.Raycast(ray, out var found, nearest)) return false;
        hit = found;
        nearest = found.distance;
        return true;
    }

    // Quick strokes back and forth over the ribs and the stomach tickle him.
    ActorOutfit outfit;
    Vector2 lastStroke;
    float strokeWay;
    int strokes;

    void CountStrokes(Vector2 pixel)
    {
        Vector2 move = pixel - lastStroke;
        float step = Screen.height * .012f;
        if (move.magnitude < step) return;
        float way = Mathf.Sign(Mathf.Abs(move.x) > Mathf.Abs(move.y) ? move.x : move.y);
        if (strokeWay != 0 && way != strokeWay) strokes++;
        strokeWay = way;
        lastStroke = pixel;
        if (strokes < 3) return;
        strokes = 0;
        GetComponent<ActorLife>()?.Play(ActorLife.Game.Tickle);
    }

    // Starts a touch when the cursor is over the upper body.
    internal bool TryBegin(Camera camera, Vector2 pixel)
    {
        if (!body || !chest || !body.isVisible) return false;
        if (!probe)
        {
            var go = new GameObject("Chest probe") { hideFlags = HideFlags.HideAndDontSave };
            probe = go.AddComponent<MeshCollider>();
            // Only ever raycast: skip mesh cleaning and welding, a press must not stall a phone.
            probe.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            baked = new Mesh { name = "Chest probe mesh" };
        }
        // Bake the skinned pose once per press; the probe sits at the renderer.
        // With the coat off, the bare torso is a surface of its own.
        var ray = camera.ScreenPointToRay(pixel);
        RaycastHit hit = default;
        float nearest = 50f;
        bool touched = Probe(body, ray, ref hit, ref nearest);
        if (outfit && outfit.torso && outfit.torso.enabled) touched |= Probe(outfit.torso, ray, ref hit, ref nearest);
        if (!touched) return false;
        strokes = 0;
        lastStroke = pixel;
        strokeWay = 0;

        // Chest: in front of the upper spine, collarbones to the bottom of the ribcage.
        Vector3 fromSpine = hit.point - chest.position;
        Vector3 forward = Forward;
        float up = Vector3.Dot(fromSpine, Vector3.up);
        float side = Vector3.Dot(fromSpine, Right);
        bool chestZone = pec[0] && pec[1] &&
                         !(Vector3.Dot(fromSpine, forward) < .02f || up < -.10f || up > .20f || Mathf.Abs(side) > .17f);
        if (chestZone)
        {
            Zone = "chest";
            anchorBone = chest;
            pressedSide = (hit.point - pec[0].position).sqrMagnitude < (hit.point - pec[1].position).sqrMagnitude ? 0 : 1;
        }
        else
        {
            if (!PickZone(hit.point, forward)) return false;
            pressedSide = -1;
        }

        held = true;
        hold = 0;
        downPixel = pixel;
        target = Vector3.zero;
        anchorLocal = anchorBone.InverseTransformPoint(hit.point);
        normalLocal = anchorBone.InverseTransformDirection(hit.normal);
        if (!chestZone)
        {
            UndoNudge();
            nudgeBone = anchorBone;
            nudgeLocal = anchorLocal;
        }
        var life = GetComponent<ActorLife>();
        if (Zone == "chest" || Zone == "abs") life?.React(ActorLife.Reaction.Press);
        else life?.React(ActorLife.Reaction.Poke);
        if (chestZone) pecPressVelocity[pressedSide] += -hit.normal * .35f * scale;
        return true;
    }

    // Shoulders, arms, abs and back. Head (above the neck) is left to the
    // head pat, and nothing below the belt reacts.
    bool PickZone(Vector3 p, Vector3 forward)
    {
        if (neck && p.y > neck.position.y + .02f * scale) return false;
        float floor = pelvis ? pelvis.position.y + .08f * scale : chest.position.y - .25f * scale;
        if (p.y < floor) return false;
        float best = float.MaxValue;
        Transform bone = null;
        string zone = null;
        for (int s = 0; s < 2; s++)
            for (int i = 0; i < 3; i++)
            {
                Transform a = limb[s * 4 + i], b = limb[s * 4 + i + 1];
                if (!a || !b) continue;
                float d = SegmentDistance(p, a.position, b.position);
                if (d < best) { best = d; bone = a; zone = i == 0 ? "shoulder" : "arm"; }
            }
        Transform trunk = spine ? spine : chest;
        float torso = SegmentDistance(p, trunk.position, chest.position);
        if (torso < best)
        {
            bone = trunk;
            zone = Vector3.Dot(p - trunk.position, forward) < 0 ? "back" : "abs";
        }
        if (!bone) return false;
        Zone = zone;
        anchorBone = bone;
        return true;
    }

    static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return (p - (a + ab * t)).magnitude;
    }

    internal void Drag(Camera camera, Vector2 pixel, bool pressed)
    {
        if (!held) return;
        Vector3 normal = anchorBone.TransformDirection(normalLocal).normalized;
        if (!pressed)
        {
            held = false;
            target = Vector3.zero;
            if (pressedSide >= 0)
            {
                // Let go: the pressed side springs out, both sides wobble.
                pecPressVelocity[pressedSide] += normal * .85f * scale;
                Bounce(normal * .35f * scale + Vector3.up * .42f * scale);
            }
            else nudgeVelocity += normal * .15f * scale;
            pressedSide = pressedSide >= 0 ? -2 - pressedSide : -1; // remember the side until it settles
            return;
        }
        CountStrokes(pixel);
        Vector3 anchor = anchorBone.TransformPoint(anchorLocal);
        // Cursor travel on the plane through the contact, facing the camera.
        var plane = new Plane(-camera.transform.forward, anchor);
        Vector3 slide = Vector3.zero;
        var from = camera.ScreenPointToRay(downPixel);
        var to = camera.ScreenPointToRay(pixel);
        if (plane.Raycast(from, out float a) && plane.Raycast(to, out float b))
            slide = Vector3.ProjectOnPlane(to.GetPoint(b) - from.GetPoint(a), normal);
        if (pressedSide >= 0)
        {
            slide = Vector3.ClampMagnitude(slide * .5f, squeeze * scale);
            float sink = depth * scale * (1 - .35f * Mathf.Clamp01(slide.magnitude / (squeeze * scale)));
            target = -normal * sink + slide;
        }
        else target = -normal * nudge * scale + Vector3.ClampMagnitude(slide * .15f, nudge * scale);
    }

    void LateUpdate()
    {
        if (!body || !chest) return;
        float dt = Mathf.Min(Time.deltaTime, 1f / 20f);
        if (dt <= 0) return;
        if (held) hold = Mathf.Min(1, hold + dt * 7);
        Pecs(dt);
        Nudge(dt);
    }

    // Each pectoral: a sway spring that lags behind the chest bone, plus a
    // press spring that follows the cursor while held and bounces on release.
    void Pecs(float dt)
    {
        if (!pec[0] || !pec[1]) return;
        int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 240));
        float h = dt / steps;
        float limit = jiggleLimit * scale;
        float breath = Mathf.Sin(Time.time * 2 * Mathf.PI / 4.2f) * breathLift * scale;
        Transform parent = pec[0].parent;
        for (int s = 0; s < 2; s++)
        {
            Vector3 p = parent.TransformPoint(pecRest[s]);
            if (!pecReady) { pecLastPos[s] = p; pecOffset[s] = Vector3.zero; }
            Vector3 from = pecLastPos[s];
            Vector3 anchorVelocity = (p - from) / dt;
            Vector3 sim = from + pecOffset[s];
            Vector3 vel = anchorVelocity + pecVelocity[s];
            Vector3 press = pecPress[s], pressVel = pecPressVelocity[s];
            bool pressed = held && pressedSide == s;
            Vector3 goal = pressed ? target * hold : held && pressedSide == 1 - s ? target * hold * .2f : Vector3.zero;
            float k = pressed ? 240 : 85, c = pressed ? 20 : 2.6f;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 anchor = Vector3.Lerp(from, p, i / (float)steps);
                vel += ((anchor - sim) * jiggleStiffness - (vel - anchorVelocity) * jiggleDamping) * h;
                sim += vel * h;
                pressVel += ((goal - press) * k - pressVel * c) * h;
                press += pressVel * h;
            }
            Vector3 off = Vector3.ClampMagnitude(sim - p, limit);
            pecOffset[s] = off;
            pecVelocity[s] = Vector3.ClampMagnitude(vel - anchorVelocity, limit * 40);
            pecLastPos[s] = p;
            pecPress[s] = Vector3.ClampMagnitude(press, (depth + squeeze) * scale * 1.3f);
            pecPressVelocity[s] = pressVel;

            Vector3 shown = Vector3.ClampMagnitude(off * jiggleGain, limit) + pecPress[s] + Vector3.up * breath;
            pec[s].localPosition = pecRest[s] + parent.InverseTransformVector(shown);
        }
        pecReady = true;
    }

    // Firm parts give way a little: the touched bone turns so the touched spot
    // moves by the spring offset, and springs back.
    void Nudge(float dt)
    {
        UndoNudge();
        bool pressed = held && pressedSide == -1;
        Vector3 goal = pressed ? target * hold : Vector3.zero;
        nudgeVelocity += ((goal - nudgeOffset) * 170 - nudgeVelocity * 14) * dt;
        nudgeOffset += nudgeVelocity * dt;
        if (!nudgeBone || (!pressed && nudgeOffset.sqrMagnitude < 1e-10f && nudgeVelocity.sqrMagnitude < 1e-8f)) return;
        Vector3 pivot = nudgeBone.position;
        Vector3 spot = nudgeBone.TransformPoint(nudgeLocal);
        Vector3 arm = spot - pivot;
        if (arm.sqrMagnitude < 1e-6f) return;
        nudgeBase = nudgeBone.localRotation;
        nudgeBone.rotation = Quaternion.FromToRotation(arm, arm + nudgeOffset) * nudgeBone.rotation;
        nudgeSet = nudgeBone.localRotation;
        nudgeApplied = true;
    }

    // Take last frame's nudge back off, unless the pose already overwrote it.
    void UndoNudge()
    {
        if (nudgeApplied && nudgeBone && nudgeBone.localRotation == nudgeSet)
            nudgeBone.localRotation = nudgeBase;
        nudgeApplied = false;
    }
}
