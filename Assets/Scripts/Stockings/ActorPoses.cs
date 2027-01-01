using System;
using System.Collections.Generic;
using UnityEngine;

// Static poses for MMD-derived Bip001 rigs without animation clips.
// Hands are placed with two-bone IK against landmarks of the body itself
// (shoulders, hips, neck), then fitted to the real outer surface of the
// body and clothes (baked once in the bind pose): palms that should touch
// are pressed onto it, and forearms are pushed out so they never sink in.
[DefaultExecutionOrder(-20)]
public sealed class ActorPoses : MonoBehaviour
{
    // Localisation keys, in menu order. Index 0 is the bind (T) pose.
    // Only poses that hold up from every angle are in the menu; the one-hand
    // and hand-on-heart solvers (cases 4, 5) stay for later tuning.
    // Menu entries and the solver each one runs. Hands on hips (one or both)
    // and hands behind the head were dropped: the user found them odd.
    public static readonly string[] Keys = { "T字", "放松", "抱臂", "捂心", "坐床" };
    static readonly int[] Solvers = { 0, 1, 2, 5, SitSolver };
    const int SitSolver = 7;
    public const int SitIndex = 4;
    public bool Sitting => Current == SitIndex;

    public float blendTime = .55f;
    public int Current { get; private set; }
    public event Action Changed;

    struct Arm
    {
        public Transform upper, fore, hand, tip, index, pinky;
        public float a, b;
        public Transform[] fingers; // all finger joints, root first per finger
        public bool[] thumb;        // per joint of `fingers`
        public Vector3 palmLocal;   // palm normal in hand space, measured from the finger layout
    }

    // Body frame at the moment a pose is solved.
    struct Frame
    {
        public Vector3 right, up, forward;
        public Vector3 shoulderL, shoulderR, hipL, hipR, neck, chest;
        public float shoulderWidth, hipWidth;
        public Vector3 Shoulder(float s) => s > 0 ? shoulderR : shoulderL;
        public Vector3 Hip(float s) => s > 0 ? hipR : hipL;
        public Vector3 Dir(float x, float y, float z) => (right * x + up * y + forward * z).normalized;
    }

    Arm left, right;
    Transform spine, neck, thighL, thighR, pecL, pecR, calfL, calfR, footL, footR, hip;
    Vector3 hipRest, hipFrom, hipTo;
    readonly List<Transform> bones = new List<Transform>();
    readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
    Quaternion[] from, to;
    float blend = 1;
    bool ready;
    GameObject probe;                 // inactive: baked bind-pose body, only enabled while solving
    readonly List<MeshCollider> surface = new List<MeshCollider>();
    readonly List<Vector3> surfacePos = new List<Vector3>();       // relative to this actor
    readonly List<Quaternion> surfaceRot = new List<Quaternion>();

    void Awake()
    {
        var map = new Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true)) map[t.name] = t;
        Transform Get(string name) => map.TryGetValue(name, out var t) ? t : null;
        Arm Side(string s)
        {
            var arm = new Arm { upper = Get($"Bip001 {s} UpperArm"), fore = Get($"Bip001 {s} Forearm"), hand = Get($"Bip001 {s} Hand") };
            arm.tip = Get($"Bip001 {s} Finger2") ?? (arm.hand && arm.hand.childCount > 0 ? arm.hand.GetChild(0) : null);
            arm.index = Get($"Bip001 {s} Finger1");
            arm.pinky = Get($"Bip001 {s} Finger4");
            var fingers = new List<Transform>();
            if (arm.hand)
                foreach (var t in arm.hand.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith($"Bip001 {s} Finger")) fingers.Add(t);
            arm.fingers = fingers.ToArray();
            arm.thumb = System.Array.ConvertAll(arm.fingers, t => t.name.Contains("Finger0"));
            if (arm.hand) arm.palmLocal = arm.hand.InverseTransformDirection(PalmNormal(arm, Get($"Bip001 {s} Finger1"), Get($"Bip001 {s} Finger4"), Get($"Bip001 {s} Finger0")));
            return arm;
        }
        left = Side("L");
        right = Side("R");
        spine = Get("Bip001 Spine1") ?? Get("Bip001 Spine");
        neck = Get("Bip001 Neck");
        thighL = Get("Bip001 L Thigh");
        thighR = Get("Bip001 R Thigh");
        pecL = Get("胸.L");
        pecR = Get("胸.R");
        calfL = Get("Bip001 L Calf"); calfR = Get("Bip001 R Calf");
        footL = Get("Bip001 L Foot"); footR = Get("Bip001 R Foot");
        hip = thighL ? Get("Bip001") ?? Get("Bip001 Pelvis") : null;
        ready = left.upper && left.fore && left.hand && right.upper && right.fore && right.hand && thighL && thighR && neck;
        if (!ready) { Debug.LogWarning("ActorPoses: rig is missing arm/hip bones, poses disabled"); return; }
        foreach (var t in new[] { spine, neck, left.upper, left.fore, left.hand, right.upper, right.fore, right.hand, thighL, thighR, calfL, calfR, footL, footR })
            if (t && !bones.Contains(t)) bones.Add(t);
        foreach (var t in left.fingers) if (!bones.Contains(t)) bones.Add(t);
        foreach (var t in right.fingers) if (!bones.Contains(t)) bones.Add(t);
        foreach (var t in bones) rest[t] = t.localRotation;
        if (hip) hipRest = hipFrom = hipTo = hip.localPosition;
        left.a = Vector3.Distance(left.upper.position, left.fore.position);
        left.b = Vector3.Distance(left.fore.position, left.hand.position);
        right.a = Vector3.Distance(right.upper.position, right.fore.position);
        right.b = Vector3.Distance(right.fore.position, right.hand.position);
        from = new Quaternion[bones.Count];
        to = new Quaternion[bones.Count];
        for (int i = 0; i < bones.Count; i++) from[i] = to[i] = rest[bones[i]];
    }

    public bool Available => ready;

    // Start relaxed instead of in the bind pose.
    void Start()
    {
        if (!ready) return;
        SetPose(1);
        blend = 1;
        // Other trousers, other surface under the palms.
        var outfit = GetComponent<ActorOutfit>();
        if (outfit) outfit.Changed += () => { if (this && isActiveAndEnabled && Sitting) Enter(SitIndex, false); };
    }

    public void SetPose(int index) => Enter(index, true);

    void Enter(int index, bool turn)
    {
        if (!ready || index < 0 || index >= Keys.Length) return;
        for (int i = 0; i < bones.Count; i++) from[i] = bones[i].localRotation;
        if (hip) hipFrom = hip.localPosition;
        if (index == SitIndex && turn) FaceCamera();
        Solve(index);
        if (index == SitIndex) { pinL = PinOf(left); pinR = PinOf(right); }
        for (int i = 0; i < bones.Count; i++) { to[i] = bones[i].localRotation; bones[i].localRotation = from[i]; }
        if (hip) { hipTo = hip.localPosition; hip.localPosition = hipFrom; }
        var backdrop = StageBackdrop.Instance;
        if (backdrop) backdrop.SetSitting(index == SitIndex);
        var springs = GetComponent<SpringBones>();
        if (springs) springs.Seated = index == SitIndex;
        Current = index;
        blend = 0;
        Changed?.Invoke();
    }

    void Update()
    {
        // Written every frame: ActorLife layers small offsets on top.
        if (!ready) return;
        blend = Mathf.Min(1, blend + Time.deltaTime / Mathf.Max(.01f, blendTime));
        float e = blend * blend * (3 - 2 * blend);
        for (int i = 0; i < bones.Count; i++) bones[i].localRotation = Quaternion.Slerp(from[i], to[i], e);
        if (hip) hip.localPosition = Vector3.Lerp(hipFrom, hipTo, e);
    }

    // Where the hands rest while he sits, in the actor's space.
    struct Pin { public Vector3 wrist; public Quaternion hand; }
    Pin pinL, pinR;
    Pin PinOf(Arm arm) => new Pin
    {
        wrist = transform.InverseTransformPoint(arm.hand.position),
        hand = Quaternion.Inverse(transform.rotation) * arm.hand.rotation
    };

    // Breathing and swaying move the shoulders; without this the palms slide
    // through the knees they rest on. Call after the offsets are applied.
    // The whole hand a little aside, turned as it is (HeadGuard).
    public void Shift(bool rightArm, Vector3 by)
    {
        if (!ready) return;
        var arm = rightArm ? right : left;
        Quaternion was = arm.hand.rotation;
        Vector3 shoulder = arm.upper.position, wrist = arm.hand.position;
        Reach(arm, wrist + by, arm.fore.position - (shoulder + wrist) * .5f);
        arm.hand.rotation = was;
    }

    public void HoldKnees(float leftWeight, float rightWeight)
    {
        if (!ready || !Sitting) return;
        float e = blend * blend * (3 - 2 * blend);
        Hold(left, pinL, e * leftWeight);
        Hold(right, pinR, e * rightWeight);
    }

    void Hold(Arm arm, Pin pin, float weight)
    {
        if (weight <= 0) return;
        Quaternion was = arm.hand.rotation;
        Vector3 shoulder = arm.upper.position, wrist = arm.hand.position;
        Vector3 hint = arm.fore.position - (shoulder + wrist) * .5f;
        Reach(arm, Vector3.Lerp(wrist, transform.TransformPoint(pin.wrist), weight), hint);
        arm.hand.rotation = Quaternion.Slerp(was, transform.rotation * pin.hand, weight);
    }

    // A gesture on top of the current pose: the whole arm goes to the target by
    // IK (palm and hand direction included) and is mixed in by weight.
    Quaternion[] armFrom;
    public void Gesture(bool rightArm, Vector3 wrist, Vector3 elbowHint, Vector3 handDirection, Vector3 palm, float curl, float weight)
    {
        if (!ready || weight <= 0) return;
        var arm = rightArm ? right : left;
        int n = arm.fingers.Length;
        if (armFrom == null || armFrom.Length < n + 3) armFrom = new Quaternion[n + 3];
        armFrom[0] = arm.upper.localRotation; armFrom[1] = arm.fore.localRotation; armFrom[2] = arm.hand.localRotation;
        for (int i = 0; i < n; i++) { armFrom[i + 3] = arm.fingers[i].localRotation; arm.fingers[i].localRotation = rest[arm.fingers[i]]; }
        arm.upper.localRotation = rest[arm.upper]; arm.fore.localRotation = rest[arm.fore]; arm.hand.localRotation = rest[arm.hand];
        Reach(arm, wrist, elbowHint, handDirection, 0, palm);
        Curl(arm, curl);
        arm.upper.localRotation = Quaternion.Slerp(armFrom[0], arm.upper.localRotation, weight);
        arm.fore.localRotation = Quaternion.Slerp(armFrom[1], arm.fore.localRotation, weight);
        arm.hand.localRotation = Quaternion.Slerp(armFrom[2], arm.hand.localRotation, weight);
        for (int i = 0; i < n; i++) arm.fingers[i].localRotation = Quaternion.Slerp(armFrom[i + 3], arm.fingers[i].localRotation, weight);
    }

    // ---- the legs as they are right now, for hands that rest on them -----
    MeshCollider lap;
    readonly Dictionary<Mesh, bool[]> legVertices = new Dictionary<Mesh, bool[]>();

    // Trouser (or bare) legs in the current pose, without coat, sleeves or straps.
    void BakeLap()
    {
        var points = new List<Vector3>();
        var faces = new List<int>();
        var baked = new Mesh();
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var mesh = r.sharedMesh;
            if (!r.enabled || !mesh || !mesh.isReadable) continue;
            if (!legVertices.TryGetValue(mesh, out var leg))
            {
                var joints = System.Array.ConvertAll(r.bones, b => b && (b.IsChildOf(thighL) || b.IsChildOf(thighR)));
                leg = System.Array.ConvertAll(mesh.boneWeights, w => joints[w.boneIndex0]);
                legVertices[mesh] = leg;
            }
            if (System.Array.IndexOf(leg, true) < 0) continue;
            r.BakeMesh(baked, true);
            var local = baked.vertices;
            var map = new int[local.Length];
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (mesh.GetIndexCount(s) == 0) continue;
                var tris = mesh.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    if (!leg[tris[i]] || !leg[tris[i + 1]] || !leg[tris[i + 2]]) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = tris[i + k];
                        if (map[v] == 0) { points.Add(r.transform.position + r.transform.rotation * local[v]); map[v] = points.Count; }
                        faces.Add(map[v] - 1);
                    }
                }
            }
        }
        Destroy(baked);
        if (!lap)
        {
            var go = new GameObject("Lap") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(probe.transform, false);
            lap = go.AddComponent<MeshCollider>();
        }
        lap.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        if (lap.sharedMesh) Destroy(lap.sharedMesh);
        lap.sharedMesh = null;
        if (faces.Count == 0) return;
        var surface = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        surface.SetVertices(points);
        surface.SetTriangles(faces, 0);
        lap.sharedMesh = surface;
        Physics.SyncTransforms();
    }

    // Height of the leg under a point (minus infinity beside it).
    float LapTop(Vector3 p, float scale) =>
        lap && lap.sharedMesh && lap.Raycast(new Ray(p + Vector3.up * .5f * scale, Vector3.down), out var hit, scale) ? hit.point.y : float.NegativeInfinity;

    // Lay a hand on the leg: the wrist drops until palm or knuckles touch, then
    // every finger bends joint by joint until it meets the cloth.
    void RestOnLeg(Arm arm, Vector3 wrist, Vector3 along, Vector3 hint, float scale)
    {
        const float Palm = .034f, Knuckle = .02f, Finger = .0135f;   // half thickness of a gloved hand
        float here = LapTop(wrist, scale), ahead = LapTop(wrist + along * .1f * scale, scale);
        if (float.IsInfinity(here)) here = wrist.y;
        if (float.IsInfinity(ahead)) ahead = here;
        Vector3 hand = (along * .1f * scale + Vector3.up * Mathf.Clamp(ahead - here, -.05f * scale, .03f * scale)).normalized;
        Vector3 palm = Vector3.ProjectOnPlane(Vector3.down, hand).normalized;
        wrist.y = here + .05f * scale;
        for (int pass = 0; pass < 10; pass++)
        {
            foreach (var t in arm.fingers) t.localRotation = rest[t];
            Reach(arm, wrist, hint, hand, 0, palm);
            float lift = LapTop(arm.hand.position, scale) + Palm * scale - arm.hand.position.y;
            for (int i = 0; i < arm.fingers.Length; i++)
                if (!arm.thumb[i] && arm.fingers[i].parent == arm.hand)
                    lift = Mathf.Max(lift, LapTop(arm.fingers[i].position, scale) + Knuckle * scale - arm.fingers[i].position.y);
            if (float.IsInfinity(lift) || Mathf.Abs(lift) < .001f * scale) break;
            wrist.y += lift;
        }
        for (int i = 0; i < arm.fingers.Length; i++)
        {
            var joint = arm.fingers[i];
            if (joint.childCount == 0) continue;
            var next = joint.GetChild(0);
            float limit = arm.thumb[i] ? 12 : joint.parent == arm.hand ? 42 : 38;
            // Start a little open, so a finger over a fold can lie on top of it.
            Bend(arm, joint, -14);
            for (float a = -14; a < limit; a += 3)
            {
                var keep = joint.rotation;
                Bend(arm, joint, 3);
                if (next.position.y >= LapTop(next.position, scale) + Finger * scale) continue;
                joint.rotation = keep;
                break;
            }
        }
    }

    void OnDestroy()
    {
        if (lap && lap.sharedMesh) Destroy(lap.sharedMesh);
        if (probe) Destroy(probe);
        foreach (var c in surface) if (c && c.sharedMesh) Destroy(c.sharedMesh);
    }

    void OnDisable()
    {
        if (!ready) return;
        foreach (var t in bones) t.localRotation = rest[t];
        for (int i = 0; i < bones.Count; i++) from[i] = to[i] = rest[bones[i]];
        if (hip) hip.localPosition = hipFrom = hipTo = hipRest;
        Current = 0;
        blend = 1;
    }

    Frame Measure()
    {
        var f = new Frame();
        f.right = Vector3.ProjectOnPlane(thighR.position - thighL.position, Vector3.up).normalized;
        f.up = Vector3.up;
        f.forward = Vector3.Cross(f.right, f.up);
        f.shoulderL = left.upper.position;
        f.shoulderR = right.upper.position;
        f.hipL = thighL.position;
        f.hipR = thighR.position;
        f.neck = neck.position;
        f.chest = (f.shoulderL + f.shoulderR) * .5f;
        f.shoulderWidth = Vector3.Distance(f.shoulderL, f.shoulderR);
        f.hipWidth = Vector3.Distance(f.hipL, f.hipR);
        return f;
    }

    // Rotate a bone so that the direction to its child points along target.
    static void Aim(Transform bone, Vector3 childPosition, Vector3 target, float twist = 0)
    {
        var current = childPosition - bone.position;
        if (current.sqrMagnitude < 1e-8f || target.sqrMagnitude < 1e-8f) return;
        bone.rotation = Quaternion.AngleAxis(twist, target.normalized) * Quaternion.FromToRotation(current, target) * bone.rotation;
    }

    static void Turn(Transform bone, Vector3 axis, float degrees)
    {
        if (bone && degrees != 0) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
    }

    // Palm normal from the knuckle line and the hand direction; the thumb
    // sits on the palm side, which fixes the sign.
    static Vector3 PalmNormal(Arm arm, Transform index, Transform pinky, Transform thumb)
    {
        if (!arm.hand || !arm.tip || !index || !pinky) return Vector3.down;
        Vector3 along = arm.tip.position - arm.hand.position;
        Vector3 across = index.position - pinky.position;
        Vector3 n = Vector3.Cross(along, across).normalized;
        if (thumb)
        {
            var tip = thumb;
            while (tip.childCount > 0) tip = tip.GetChild(0);
            Vector3 offset = tip.position - arm.hand.position;
            if (Vector3.Dot(offset, n) < 0) n = -n;
        }
        return n;
    }

    static void Bend(Arm arm, Transform joint, float degrees)
    {
        if (joint.childCount == 0) return;
        Vector3 dir = joint.GetChild(0).position - joint.position;
        Vector3 axis = Vector3.Cross(dir, arm.hand.TransformDirection(arm.palmLocal));
        if (axis.sqrMagnitude > 1e-8f) joint.rotation = Quaternion.AngleAxis(degrees, axis.normalized) * joint.rotation;
    }

    // Bend every finger joint toward the palm; the thumb bends less.
    static void Curl(Arm arm, float degrees)
    {
        if (arm.fingers == null || degrees == 0) return;
        for (int i = 0; i < arm.fingers.Length; i++) Bend(arm, arm.fingers[i], arm.thumb[i] ? degrees * .35f : degrees);
    }

    // Two-bone IK: put the wrist at target, bend the elbow toward hint.
    static Vector3 Reach(Arm arm, Vector3 target, Vector3 hint, Vector3? handDirection = null, float handTwist = 0, Vector3? palm = null)
    {
        Vector3 s = arm.upper.position;
        Vector3 toTarget = target - s;
        float d = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(arm.a - arm.b) + 1e-3f, arm.a + arm.b - 1e-3f);
        Vector3 axis = toTarget.normalized;
        float x = (arm.a * arm.a - arm.b * arm.b + d * d) / (2 * d);
        float h = Mathf.Sqrt(Mathf.Max(0, arm.a * arm.a - x * x));
        Vector3 bend = Vector3.ProjectOnPlane(hint, axis);
        if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.down, axis);
        Vector3 elbow = s + axis * x + bend.normalized * h;
        Vector3 wrist = s + axis * d;
        Aim(arm.upper, arm.fore.position, elbow - s);
        Aim(arm.fore, arm.hand.position, wrist - elbow);
        if (palm.HasValue)
        {
            // Pronate the forearm so the palm faces where the pose wants it.
            Vector3 axisFore = (wrist - elbow).normalized;
            Vector3 now = Vector3.ProjectOnPlane(arm.hand.TransformDirection(arm.palmLocal), axisFore);
            Vector3 want = Vector3.ProjectOnPlane(palm.Value, axisFore);
            if (now.sqrMagnitude > 1e-6f && want.sqrMagnitude > 1e-6f)
                arm.fore.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, want, axisFore), axisFore) * arm.fore.rotation;
        }
        if (arm.tip) Aim(arm.hand, arm.tip.position, handDirection ?? (wrist - elbow), handTwist);
        return elbow;
    }

    // Bake every mesh of the actor once, in the bind pose (arms out of the way).
    void BakeSurface()
    {
        if (probe) return;
        probe = new GameObject("PoseSurface") { hideFlags = HideFlags.HideAndDontSave };
        probe.SetActive(false);
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!r.enabled || !r.sharedMesh) continue;
            var mesh = new Mesh { indexFormat = r.sharedMesh.indexFormat };
            r.BakeMesh(mesh, true);
            var part = new GameObject(r.name);
            part.transform.SetParent(probe.transform, false);
            part.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
            var c = part.AddComponent<MeshCollider>();
            c.sharedMesh = mesh;
            surface.Add(c);
            surfacePos.Add(transform.InverseTransformPoint(r.transform.position));
            surfaceRot.Add(Quaternion.Inverse(transform.rotation) * r.transform.rotation);
        }
    }

    // The surface is baked once; keep it on the actor wherever he has been
    // turned or moved since (otherwise the hands reach for empty air).
    void FollowSurface()
    {
        for (int i = 0; i < surface.Count; i++)
            if (surface[i]) surface[i].transform.SetPositionAndRotation(transform.TransformPoint(surfacePos[i]), transform.rotation * surfaceRot[i]);
    }

    // Nearest outer surface along a ray.
    float Cast(Vector3 origin, Vector3 direction, float range)
    {
        float best = float.MaxValue;
        var ray = new Ray(origin, direction);
        foreach (var c in surface)
            if (c.Raycast(ray, out var hit, range) && hit.distance < best) best = hit.distance;
        return best;
    }

    // Outer surface of the body itself: a bundle of nine parallel rays and
    // their median, so thin cords, straps and hair strands are ignored.
    bool Probe(Vector3 origin, Vector3 direction, float range, out Vector3 point)
    {
        point = default;
        direction = direction.normalized;
        float sw = Vector3.Distance(left.upper.position, right.upper.position);
        Vector3 u = Vector3.Cross(direction, Mathf.Abs(direction.y) < .9f ? Vector3.up : Vector3.right).normalized;
        Vector3 v = Vector3.Cross(direction, u);
        var d = new float[9];
        d[0] = Cast(origin, direction, range);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4;
            d[i + 1] = Cast(origin + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * sw * .06f, direction, range);
        }
        System.Array.Sort(d);
        if (d[4] == float.MaxValue) return false;
        point = origin + direction * d[4];
        return true;
    }

    Vector3 PalmCenter(Arm arm) => arm.index && arm.pinky
        ? (arm.hand.position + arm.index.position + arm.pinky.position) / 3
        : (arm.hand.position + (arm.tip ? arm.tip.position : arm.hand.position)) * .5f;

    struct Goal { public Vector3 target, hint, palm; public Vector3? hand; }

    // Reach, then fit to the body: press the palm to the surface (contact >= 0
    // is the gap left under the palm) and keep the forearm at least clear
    // in front of the surface along `outward`.
    void Place(Arm arm, Goal g, float contact, Vector3 outward, float clear, float curl)
    {
        float sw = Vector3.Distance(left.upper.position, right.upper.position);
        for (int pass = 0; pass < 6; pass++)
        {
            Vector3 elbow = Reach(arm, g.target, g.hint, g.hand, 0, g.palm);
            Vector3 shift = Vector3.zero;
            if (contact >= 0)
            {
                Vector3 c = PalmCenter(arm);
                Vector3 n = arm.hand.TransformDirection(arm.palmLocal).normalized;
                if (Probe(c - n * sw, n, sw * 2, out var p))
                    shift += (p - n * contact) - c;
            }
            if (clear > 0)
            {
                // The elbow itself is skipped: it legitimately sits by the
                // side of the jacket. When the palm touches the body the wrist
                // is skipped too, so the two rules never fight.
                float push = 0;
                Vector3 wrist = arm.hand.position;
                foreach (float t in contact >= 0 ? new[] { .4f, .7f } : new[] { .45f, .75f, 1f })
                {
                    Vector3 q = Vector3.Lerp(elbow, wrist, t);
                    if (Probe(q + outward * sw * 1.5f, -outward, sw * 3, out var p))
                        push = Mathf.Max(push, Vector3.Dot(p - q, outward) + clear);
                }
                if (push > 0) shift += outward * push;
            }
            if (shift.sqrMagnitude < 1e-8f) break;
            g.target += Vector3.ClampMagnitude(shift, sw * .25f);
        }
        Reach(arm, g.target, g.hint, g.hand, 0, g.palm);
        Curl(arm, curl);
    }

    // How far in front of the shoulder midpoint the skin of the chest is.
    float ChestFront(Frame f)
    {
        float scale = Mathf.Abs(transform.lossyScale.y);
        if (!pecL || !pecR) return f.shoulderWidth * .32f;
        Vector3 mid = (pecL.position + pecR.position) * .5f;
        return Vector3.Dot(mid - f.chest, f.forward) + .055f * scale;
    }

    // Turn him to face the camera's home view, so he sits square on the bed.
    void FaceCamera()
    {
        var backdrop = StageBackdrop.Instance;
        if (!backdrop || !thighL || !thighR) return;
        Vector3 right = Vector3.ProjectOnPlane(thighR.position - thighL.position, Vector3.up);
        Vector3 forward = Vector3.Cross(right, Vector3.up);
        float angle = Vector3.SignedAngle(forward, backdrop.Facing * Vector3.forward, Vector3.up);
        transform.Rotate(Vector3.up, angle, Space.World);
    }

    void Solve(int index)
    {
        foreach (var t in bones) t.localRotation = rest[t];
        if (hip) hip.localPosition = hipRest;
        if (index == 0) return;
        BakeSurface();
        FollowSurface();
        probe.SetActive(true);
        Physics.SyncTransforms();
        try { SolvePose(Solvers[index]); }
        finally { probe.SetActive(false); }
    }

    void SolvePose(int index)
    {
        var f = Measure();
        float sw = f.shoulderWidth, hw = f.hipWidth, armL = right.a + right.b;
        float sleeve = sw * .13f; // radius of a jacket sleeve around the forearm

        // Arms hang beside the body. No surface test here: the sword and
        // belt straps at the hips would push the hands out like wings.
        void Relaxed(Arm arm, float s) => Place(arm, new Goal
        {
            target = f.Shoulder(s) + f.Dir(0, -1, 0) * armL * .93f + f.right * s * armL * .14f + f.forward * armL * .05f,
            hint = f.Dir(s * .3f, 0, -1), hand = f.Dir(s * .08f, -1, .12f), palm = f.Dir(-s, 0, -.25f)
        }, -1, f.right * s, 0, 22);

        // Palm pressed on the side of the waist, elbow out.
        void OnHip(Arm arm, float s) => Place(arm, new Goal
        {
            // Above the jacket's flared hem, on the side of the waist.
            target = f.Hip(s) + f.right * s * hw * .9f + f.up * hw * 1.25f + f.forward * hw * .3f,
            hint = f.Dir(s, -.1f, -.45f), hand = f.Dir(-s * .45f, -.55f, .7f), palm = f.Dir(-s, 0, 0)
        }, sw * .035f, f.right * s, 0, 15);

        switch (index)
        {
            case 1: // relaxed
                Relaxed(right, 1);
                Relaxed(left, -1);
                break;
            case 2: // arms crossed: left forearm under, right forearm on top
            {
                Turn(neck, f.right, -4);
                f = Measure();
                float scale = Mathf.Abs(transform.lossyScale.y);
                // Laid out in the body frame, in metres from the shoulder
                // midpoint (x right, y up, z forward), for this rig: shoulders
                // at x = ±.23, the skin of the chest ~.165 in front. Both
                // forearms run level across the stomach a sleeve's thickness
                // in front of the jacket, the right one above and in front;
                // the elbows sit by the sides. Measured against the real chest
                // so a different build moves them with it.
                float shift = ChestFront(f) - .165f * scale;
                Vector3 P(float x, float y, float z) => f.chest + (f.right * x + f.up * y + f.forward * z) * scale + f.forward * shift;
                // Left (under): the hand tucks under the right arm.
                Place(left, new Goal
                {
                    target = P(.02f, -.22f, .235f),
                    hint = f.Dir(-.78f, -.6f, -.1f),
                    hand = f.Dir(.8f, .08f, -.6f),
                    palm = f.Dir(.1f, .2f, -1)
                }, -1, f.forward, 0, 50);
                // Right (over): resting on the left forearm, the hand on the left biceps.
                Place(right, new Goal
                {
                    target = P(-.06f, -.165f, .27f),
                    hint = f.Dir(.76f, -.64f, .05f),
                    hand = f.Dir(-.8f, .25f, -.5f),
                    palm = f.Dir(.15f, -.25f, -1)
                }, -1, f.forward, 0, 22);
                break;
            }
            case 3: // both hands on hips
                Turn(spine, f.right, -2);
                OnHip(right, 1);
                OnHip(left, -1);
                break;
            case 4: // one hand on hip, weight to that side
                Turn(spine, f.forward, 3);
                OnHip(right, 1);
                Relaxed(left, -1);
                break;
            case 6: // hands behind the head, elbows out, a relaxed lean back
            {
                Turn(spine, f.right, -3);
                Turn(neck, f.right, -6);
                f = Measure();
                Vector3 head = f.neck + f.up * sw * .42f;
                float hr = sw * .3f;
                void Behind(Arm arm, float s) => Place(arm, new Goal
                {
                    target = head - f.forward * hr * .85f + f.up * hr * .15f + f.right * s * hr * .55f,
                    hint = f.Dir(s, .55f, .35f),
                    hand = f.Dir(-s, .35f, -.2f),
                    palm = f.Dir(-s * .2f, 0, 1)
                }, -1, f.forward, 0, 28);
                Behind(right, 1);
                Behind(left, -1);
                break;
            }
            case SitSolver: // sitting on the edge of the bed, hands on the knees
            {
                if (!hip || !calfL || !calfR || !footL || !footR) break;
                float scale = Mathf.Abs(transform.lossyScale.y);
                float floorY = transform.position.y;
                Quaternion footLWorld = footL.rotation, footRWorld = footR.rotation;
                float ankleL = footL.position.y - floorY, ankleR = footR.position.y - floorY;
                // Lower the hips so the seat bones land on the seat.
                float seat = floorY + StageBackdrop.SeatTop * scale;
                float hipY = (thighL.position.y + thighR.position.y) * .5f;
                hip.position -= Vector3.up * (hipY - (seat + .1f * scale));
                Turn(spine, f.right, 5);
                f = Measure();
                void Leg(Transform thigh, Transform calf, Transform foot, Quaternion footWorld, float ankle, float s)
                {
                    // Thigh level and a little apart, the shin down to the floor.
                    Aim(thigh, calf.position, f.Dir(s * .16f, -.05f, 1));
                    Vector3 knee = calf.position;
                    float shin = Vector3.Distance(calf.position, foot.position);
                    float h = knee.y - (floorY + ankle);
                    Vector3 shinDir = h >= shin ? f.Dir(s * .03f, -1, .1f)
                        : f.forward * Mathf.Sqrt(shin * shin - h * h) + Vector3.down * h + f.right * s * shin * .03f;
                    Aim(calf, foot.position, shinDir);
                    foot.rotation = footWorld;   // the sole stays flat
                }
                Leg(thighL, calfL, footL, footLWorld, ankleL, -1);
                Leg(thighR, calfR, footR, footRWorld, ankleR, 1);
                f = Measure();
                BakeLap();
                // The wrist on top of the thigh behind the knee, fingers toward the kneecap.
                void OnKnee(Arm arm, Transform thigh, Transform calf, float s) => RestOnLeg(arm,
                    Vector3.Lerp(thigh.position, calf.position, .62f) + f.right * s * .012f * scale + Vector3.up * .15f * scale,
                    Vector3.ProjectOnPlane(calf.position - thigh.position, Vector3.up).normalized,
                    f.Dir(s * .75f, -.2f, -.6f), scale);
                OnKnee(left, thighL, calfL, -1);
                OnKnee(right, thighR, calfR, 1);
                break;
            }
            case 5: // hand on heart, head slightly lowered
            {
                Turn(neck, f.right, 5);
                Turn(neck, f.forward, -3);
                f = Measure();
                // Palm flat over the left pectoral, a palm's thickness off the skin.
                float scale = Mathf.Abs(transform.lossyScale.y);
                Vector3 heart = pecL ? pecL.position : f.chest - f.right * sw * .25f;
                heart += f.forward * (ChestFront(f) - Vector3.Dot(heart - f.chest, f.forward) + .03f * scale) - f.up * .01f * scale;
                Place(right, new Goal { target = heart + f.right * sw * .2f + f.forward * .01f * scale, hint = f.Dir(.6f, -1, -.1f), hand = f.Dir(-1, .15f, -.1f), palm = f.Dir(0, 0, -1) },
                    -1, f.forward, 0, 8);
                Relaxed(left, -1);
                break;
            }
        }
    }
}
