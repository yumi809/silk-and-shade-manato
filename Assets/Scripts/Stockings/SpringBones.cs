using System.Collections.Generic;
using UnityEngine;

// Secondary motion for an authored MMD/miHoYo rig, like the games do it:
// ears, hair strands, fringe, coat tails, straps, the pendant and sleeve
// flaps swing on springs as the character turns, breathes and reacts.
//
// Every helper bone whose name starts with one of the group prefixes is
// simulated top-down: the tip of each bone (its child) is a point mass pulled
// back toward where the pose puts it, with gravity and drag, then the bone is
// turned to aim at it. Bones are reset to their rest rotation every frame,
// so nothing accumulates.
[DisallowMultipleComponent]
[DefaultExecutionOrder(1100)] // after poses, look-at and chest touch
public sealed class SpringBones : MonoBehaviour
{
    sealed class Group
    {
        public string prefix;
        public float stiffness, damping, gravity, maxAngle, inertia;
        public Group(string prefix, float stiffness, float damping, float gravity, float maxAngle, float inertia = 1)
        {
            this.prefix = prefix; this.stiffness = stiffness; this.damping = damping;
            this.gravity = gravity; this.maxAngle = maxAngle; this.inertia = inertia;
        }
    }

    // Stiffness: pull back to the pose per second²; damping: per second;
    // gravity: m/s²; maxAngle: degrees away from the pose; inertia: how much
    // of the body's motion the tip resists.
    // No gravity anywhere: the authored pose already hangs the hair and the
    // coat, extra gravity only made them sag and drift on their own. Stiff,
    // well damped springs: things swing when he turns and settle quickly.
    static readonly Group[] Groups =
    {
        new Group("+EardropS", 300, 16, 0, 14),   // wolf ears: a quick flick
        // The fringe barely moves: when it lifted, the bare forehead showed.
        new Group("+Fringe", 900, 60, 0, 1.5f),
        new Group("+HairS", 320, 26, 0, 6),
        new Group("+HairB", 260, 22, 0, 9),
        new Group("+LetB C", 85, 8, 0, 22),      // the wolf tail (centre back, 1100 verts): looser
        new Group("+HemF", 150, 17, 0, 13),       // coat tails
        new Group("+SkirtS", 150, 17, 0, 12),
        new Group("+LetF", 170, 16, 0, 12),
        new Group("+PendantF", 160, 14, 0, 15),
        new Group("+SleeveB", 220, 20, 0, 10),
        new Group("装飾A", 220, 20, 0, 10),
    };

    // Is this helper bone moved by these springs?
    public static bool Drives(string bone)
    {
        foreach (var g in Groups) if (bone.StartsWith(g.prefix, System.StringComparison.Ordinal)) return true;
        return false;
    }

    // Body capsules the coat, straps and pendant must stay outside of.
    sealed class Capsule { public Transform a, b; public float radius; public Vector3 from, to, axis; public float inverse; }
    readonly List<Capsule> body = new List<Capsule>();
    static bool Collides(Group g) => g.prefix.StartsWith("+HemF") || g.prefix.StartsWith("+SkirtS") || g.prefix == "+LetB C" ||
                                     g.prefix == "+LetF" || g.prefix == "+PendantF";
    static bool Grabbable(Group g) => g.prefix.StartsWith("+HemF") || g.prefix.StartsWith("+SkirtS") || g.prefix == "+LetB C";
    static bool IsTail(Group g) => g.prefix == "+LetB C";

    // Grabbing: the picked link's tip follows the cursor; the share of the
    // offset is spread over every link above it in the chain.
    Node grabbed;
    Plane grabPlane;
    Vector3 grabStart, grabRoot, lastGrab;
    Quaternion grabTurn = Quaternion.identity;
    float stroke, strokeTotal;
    readonly HashSet<Node> grabChain = new HashSet<Node>();
    public static float PendantStick = .3f;
    Transform pelvis, spineBone, thighL, thighR, pecL, pecR;
    // Sitting: the coat drapes (gravity, wide angles) and lies on the seat.
    public bool Seated;
    public float MaxSpeed { get; private set; }   // fastest coat/tail tip last frame, m/s (for tests)
    public string MaxSpeedBone { get; private set; }
    // Shake: the largest change of a tip's speed between two frames, m/s.
    // Smooth swaying keeps it small; flicker makes it large.
    public float Shake { get; private set; }
    public static string Probe = "+SkirtS R A11";
    public string ProbeLine { get; private set; }
    public string ShakeBone { get; private set; }
    public bool HasTail => nodes.Exists(n => n.tail);
    public bool Holding => grabbed != null;
    public bool HoldingTail => grabbed != null && IsTail(grabbed.group);

    sealed class Node
    {
        public Transform bone;
        public Transform[] children;
        public Vector3[] childLocal;   // children's rest positions in bone space
        public Quaternion restLocal;
        public Group group;
        public Vector3 tip, lastTip, impulse, frame1, frame2, lastRest;
        public bool ready;
        public bool isEar, pendant, tail, collides;
        public string name;            // Transform.name allocates on every read
        public float[] clearance;
        public int depth;              // links above it in the same chain
        public float pull;             // 0..1: how much it follows the grabbed cloth
        public Node parent;      // per capsule: how far the rest tip is from it (if inside)
    }

    readonly List<Node> nodes = new List<Node>();
    readonly List<Node> ears = new List<Node>();
    void Awake()
    {
        Collect(transform);
        var all = new Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (!all.ContainsKey(t.name)) all[t.name] = t;
        Transform Get(string n) => all.TryGetValue(n, out var t) ? t : null;
        void Add(string a, string b, float r)
        {
            var ta = Get(a); var tb = Get(b);
            if (ta && tb) body.Add(new Capsule { a = ta, b = tb, radius = r });
        }
        pelvis = Get("Bip001 Pelvis");
        spineBone = Get("Bip001 Spine1");
        thighL = Get("Bip001 L Thigh");
        thighR = Get("Bip001 R Thigh");
        pecL = Get("胸.L");
        pecR = Get("胸.R");
        Add("Bip001 Pelvis", "Bip001 Spine1", .15f);
        Add("Bip001 Spine1", "Bip001 Neck", .14f);
        foreach (var side in new[] { "L", "R" })
        {
            Add($"Bip001 {side} Thigh", $"Bip001 {side} Calf", .095f);
            Add($"Bip001 {side} Calf", $"Bip001 {side} Foot", .07f);
        }
    }

    void Collect(Transform t)
    {
        Group group = null;
        foreach (var g in Groups)
            if (t.name.StartsWith(g.prefix)) { group = g; break; }
        if (group != null && t.childCount > 0)
        {
            var node = new Node
            {
                bone = t,
                restLocal = t.localRotation,
                group = group,
                children = new Transform[t.childCount],
                childLocal = new Vector3[t.childCount],
                isEar = group.prefix == "+EardropS",
                pendant = group.prefix == "+PendantF",
                tail = IsTail(group),
                collides = Collides(group),
                name = t.name,
            };
            for (var up = t.parent; up && up.name.StartsWith(group.prefix); up = up.parent) node.depth++;
            if (node.depth > 0) node.parent = nodes.Find(x => x.bone == t.parent);
            for (int i = 0; i < t.childCount; i++)
            {
                node.children[i] = t.GetChild(i);
                node.childLocal[i] = t.GetChild(i).localPosition;
            }
            nodes.Add(node); // parents before children: top-down order
            if (node.isEar && t.parent && !t.parent.name.StartsWith("+EardropS")) ears.Add(node);
        }
        foreach (Transform c in t) Collect(c);
    }

    // A flick of every ear (praise, pat, poke) or one random ear (idle twitch).
    public void FlickEars(float strength = 1, int only = -1)
    {
        for (int i = 0; i < ears.Count; i++)
        {
            if (only >= 0 && i != only) continue;
            var e = ears[i];
            Vector3 side = (e.bone.position - transform.position);
            side = Vector3.ProjectOnPlane(side, Vector3.up).normalized;
            e.impulse += (side * .5f + Vector3.down * .25f) * strength;
        }
    }

    public bool TryGrab(Camera cam, Vector2 pixel)
    {
        if (!pelvis || !cam) return false;
        float scale = Mathf.Abs(transform.lossyScale.y);
        float reach = (MobileQuality.On ? 38f : 24f) * cam.pixelHeight / 1080f;
        float best = reach * reach;
        Node pick = null;
        Vector3 toCam = Vector3.ProjectOnPlane(cam.transform.position - pelvis.position, Vector3.up).normalized;
        float waist = pelvis.position.y + .05f * scale;
        var outfit = GetComponent<ActorOutfit>();
        bool coatOff = outfit && !outfit.Coat;
        bool covered = BodyUnder(cam.ScreenPointToRay(pixel), scale);
        foreach (var n in nodes)
        {
            if (!Grabbable(n.group) || n.children.Length == 0) continue;
            if (coatOff && !IsTail(n.group)) continue;
            Vector3 tip = n.children[0].position;
            if (tip.y > waist) continue;   // only the hem below the belt, never the lapels over the chest
            // From the front the coat tails and the tail hang behind him but
            // show around and between the legs: there they can be caught too.
            Vector3 flat = Vector3.ProjectOnPlane(tip - pelvis.position, Vector3.up);
            if (Vector3.Dot(flat, toCam) < -.03f * scale && covered) continue;
            Vector3 a = cam.WorldToScreenPoint(n.bone.position), b = cam.WorldToScreenPoint(tip);
            if (a.z <= 0 || b.z <= 0) continue;
            Vector2 ab = (Vector2)(b - a);
            float t = Mathf.Clamp01(Vector2.Dot(pixel - (Vector2)a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            float d = (pixel - ((Vector2)a + ab * t)).sqrMagnitude;
            if (IsTail(n.group)) d *= .45f;   // the tail is thick and fluffy: easier to catch
            // Prefer lower links (the free end) when several are close.
            d *= 1f - Mathf.Min(n.depth, 10) * .03f;
            if (d < best) { best = d; pick = n; }
        }
        if (pick == null) return false;
        grabbed = pick;
        grabChain.Clear();
        Node root = pick;
        for (var n = pick; n != null; n = n.parent) { grabChain.Add(n); root = n; }
        grabStart = pick.ready ? pick.tip : pick.children[0].position;
        grabRoot = root.bone.position;
        grabTurn = Quaternion.identity;
        // The cloth beside the finger comes along, less and less further away.
        foreach (var n in nodes)
        {
            n.pull = grabChain.Contains(n) ? 1 : 0;
            if (n.pull > 0 || IsTail(pick.group) || IsTail(n.group) || !Grabbable(n.group)) continue;
            float near = float.MaxValue;
            foreach (var g in grabChain) near = Mathf.Min(near, (g.bone.position - n.bone.position).sqrMagnitude);
            n.pull = Mathf.SmoothStep(0, 1, 1.15f - Mathf.Sqrt(near) / (.3f * scale));
        }
        grabPlane = new Plane(-cam.transform.forward, grabStart);
        lastGrab = grabStart;
        stroke = strokeTotal = 0;
        return true;
    }

    // Is the body (trunk or a leg, trousers included) under this ray?
    bool BodyUnder(Ray ray, float scale)
    {
        foreach (var c in body)
        {
            Vector3 a = c.a.position, b = c.b.position;
            float radius = c.radius * scale;
            for (int i = 0; i <= 8; i++)
            {
                Vector3 to = Vector3.Lerp(a, b, i / 8f) - ray.origin;
                if (Vector3.Cross(ray.direction, to).sqrMagnitude < radius * radius) return true;
            }
        }
        return false;
    }

    public void DragGrab(Camera cam, Vector2 pixel, bool held)
    {
        if (grabbed == null) return;
        if (!held)
        {
            // Let go: the chain swings back on its own springs.
            grabbed = null;
            grabChain.Clear();
            foreach (var n in nodes) n.pull = 0;
            return;
        }
        float scale = Mathf.Abs(transform.lossyScale.y);
        var ray = cam.ScreenPointToRay(pixel);
        if (!grabPlane.Raycast(ray, out float d)) return;
        Vector3 world = ray.GetPoint(d);
        // Cloth keeps its length: a tip pulled up has to swing out in an arc
        // around the waist. The finger gives the height and the side; what
        // is left of the length goes away from the body.
        Vector3 hang = grabStart - grabRoot;
        float length = hang.magnitude;
        Vector3 want = world - grabRoot;
        float height = Mathf.Clamp(want.y, -length, length * .1f);
        float across = Mathf.Sqrt(Mathf.Max(0, length * length - height * height));
        Vector3 side = Vector3.ProjectOnPlane(want, Vector3.up);
        Vector3 outward = Vector3.ProjectOnPlane(grabStart - pelvis.position, Vector3.up).normalized;
        if (side.sqrMagnitude < across * across)
        {
            float along = Vector3.Dot(side, outward);
            side += outward * (Mathf.Sqrt(along * along + across * across - side.sqrMagnitude) - along);
        }
        else side = side.normalized * across;
        grabTurn = Quaternion.FromToRotation(hang, side + Vector3.up * height);
        // Stroking the tail: he likes it.
        float moved = (world - lastGrab).magnitude;
        lastGrab = world;
        if (IsTail(grabbed.group))
        {
            stroke += moved;
            strokeTotal += moved;
            if (stroke > .14f * scale)
            {
                stroke = 0;
                var life = GetComponent<ActorLife>();
                if (life) life.React(strokeTotal > .6f * scale ? ActorLife.Reaction.Pat : ActorLife.Reaction.Poke);
                FlickEars(.6f);
                Wag(1.6f);
                if (strokeTotal > .3f * scale) Affection.Hearts(world, 1);
            }
        }
    }

    // Happy tail wag: a side-to-side sway of the tail for a while.
    float wagLeft, wagTime, wagFade;
    public float Wagging => wagLeft > 0 ? wagFade : 0;
    public void Wag(float seconds) => wagLeft = Mathf.Max(wagLeft, seconds);

    // A push for everything (a flinch or a hop).
    public void Kick(Vector3 velocity)
    {
        foreach (var n in nodes) n.impulse += velocity;
    }

    void OnDisable()
    {
        foreach (var n in nodes) { n.bone.localRotation = n.restLocal; n.ready = false; n.lastRest = n.impulse = Vector3.zero; }
    }

    float lastStep;

    void LateUpdate()
    {
        // Discard stored Verlet velocity after a suspended browser tab.
        if (Time.unscaledDeltaTime > .2f)
        {
            lastStep = 0;
            foreach (var node in nodes)
            {
                node.ready = false;
                node.lastRest = node.impulse = Vector3.zero;
            }
        }
        float dt = Mathf.Min(Time.deltaTime, 1f / 20f);
        if (dt <= 0) return;

        float scale = Mathf.Abs(transform.lossyScale.y);
        bool seated = Seated && thighL && thighR;
        Vector3 seatForward = Vector3.forward, hips = Vector3.zero;
        float seatY = 0, seatRadius = 0;
        bool round = false;
        Vector3 seatCentre = Vector3.zero;
        if (seated)
        {
            seatForward = Vector3.Cross(Vector3.ProjectOnPlane(thighR.position - thighL.position, Vector3.up), Vector3.up).normalized;
            hips = (thighL.position + thighR.position) * .5f;
            seatY = transform.position.y + StageBackdrop.SeatTop * scale + .012f * scale;
            round = StageBackdrop.RoundSeat(out seatCentre, out seatRadius);
            seatRadius += .012f * scale;
        }
        Vector3 wag = Vector3.zero;
        if (wagLeft > 0 && thighL && thighR)
        {
            wagLeft -= dt;
            wagTime += dt;
            wagFade = Mathf.SmoothStep(0, 1, wagLeft / .9f) * Mathf.SmoothStep(0, 1, wagTime * 1.8f);
            wag = Vector3.ProjectOnPlane(thighR.position - thighL.position, Vector3.up).normalized * scale * wagFade;
        }
        else wagTime = 0;
#if UNITY_EDITOR
        float maxSpeed = 0;
#endif
        // The pendant rides on the chest: never behind its skin, which sits
        // ~5 cm in front of the (jiggling) pectoral bones; a little less in
        // the middle, over the breastbone.
        bool chest = pecL && pecR && thighL && thighR;
        Vector3 chestMid = chest ? (pecL.position + pecR.position) * .5f : Vector3.zero;
        Vector3 bodyForward = chest ? Vector3.Cross(Vector3.ProjectOnPlane(thighR.position - thighL.position, Vector3.up), Vector3.up).normalized : Vector3.forward;
        // The speed of a point is read from its last two positions, so it is
        // divided by the length of the step that made them (lastStep), not
        // by this frame's: frame lengths vary, and mixing them made the coat
        // pop.
        int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120), 1, MobileQuality.On ? 3 : 6);
        // The body does not move while the chains are solved: read it once.
        foreach (var c in body)
        {
            c.from = c.a.position;
            c.to = c.b.position;
            c.axis = c.to - c.from;
            c.inverse = 1 / Mathf.Max(1e-8f, c.axis.sqrMagnitude);
        }
        float h = dt / steps;
        float firstStep = lastStep > 0 ? lastStep : h;
        lastStep = h;
        foreach (var n in nodes)
        {
            n.bone.localRotation = n.restLocal;
            Vector3 pivot = n.bone.position;
            // Where the pose puts the tip: the mean of the children.
            Vector3 rest = Vector3.zero;
            for (int i = 0; i < n.childLocal.Length; i++) rest += n.bone.TransformPoint(n.childLocal[i]);
            rest /= n.childLocal.Length;
            Vector3 restDir = rest - pivot;
            float length = restDir.magnitude;
            if (length < 1e-5f) continue;
            bool collide = n.collides && body.Count > 0;
            if (!n.ready)
            {
                n.tip = n.lastTip = rest;
                n.ready = true;
                if (collide)
                {
                    // Where the pose already dips into a capsule, allow that
                    // much and no deeper, so the rest shape is never pushed out.
                    n.clearance = new float[body.Count];
                    for (int c = 0; c < body.Count; c++)
                        n.clearance[c] = Mathf.Min(body[c].radius * scale, Distance(body[c], rest));
                }
            }

            // The tip stays on a sphere around the pivot: capsules out of its
            // reach cannot be touched this frame.
            int near = 0;
            if (collide && n.clearance != null)
                for (int c = 0; c < body.Count; c++)
                {
                    float reach = length + n.clearance[c];
                    if ((pivot - Closest(body[c], pivot)).sqrMagnitude < reach * reach) near |= 1 << c;
                }

            var g = n.group;
            bool pulled = grabbed != null && n.pull > .01f && n.depth <= grabbed.depth;
            // The links below inherit the turn of the ones above: the shares
            // add up to the whole turn. Cloth bends mostly at the waist.
            if (pulled)
            {
                float share = grabbed.depth == 0 ? 1 : n.depth == 0 ? .4f : .6f / grabbed.depth;
                rest = pivot + Quaternion.Slerp(Quaternion.identity, grabTurn, share * n.pull) * restDir;
            }
            // A wave that runs from the root to the tip, which swings widest.
            else if (n.tail && wagLeft > 0)
                rest += wag * (Mathf.Sin(wagTime * 10.4f - n.depth * .75f) * Mathf.Min(.052f, .026f + n.depth * .007f));
            float k = pulled ? Mathf.Max(g.stiffness, 260) : g.stiffness;
            bool drape = seated && collide && !n.pendant;   // the pendant hangs from the neck, not on the seat
            float gravity = drape ? 4f : g.gravity;
            if (drape && n.lastRest != Vector3.zero)
            {
                // Resting cloth goes where he goes. Left behind in the air when
                // he sat down, it came down from above over several seconds.
                Vector3 carry = rest - n.lastRest;
                n.tip += carry;
                n.lastTip += carry;
            }
            // 1: this link starts well inside the ottoman's top, 0: at its edge or below it.
            float edge = 0;
            if (drape && round)
                edge = Mathf.Clamp01((seatRadius - Vector3.ProjectOnPlane(pivot - seatCentre, Vector3.up).magnitude) / (.5f * length))
                     * Mathf.Clamp01(1 + (pivot.y - seatY) / (.06f * scale));
            // Past the edge nothing holds it: there it falls, not floats down.
            if (drape && round) gravity = Mathf.Lerp(9.8f, gravity, edge);
            float damping = drape ? g.damping * 3f : g.damping;   // cloth on a seat settles, it does not bounce
            if (drape && !pulled) k *= .35f;
            // Lower links bend less, so a chain never fans out sideways.
            float maxAngle = pulled ? (n.tail ? 70 : 95) : drape ? 115 : g.maxAngle / (1 + n.depth * .7f);
            float straight = Mathf.Cos(maxAngle * Mathf.Deg2Rad) * length * length;
            for (int s = 0; s < steps; s++)
            {
                Vector3 velocity = (n.tip - n.lastTip) / (s == 0 ? firstStep : h);
                n.lastTip = n.tip;
                Vector3 acc = (rest - n.tip) * k - velocity * damping + Vector3.down * gravity;
                velocity += acc * h + n.impulse;
                n.impulse = Vector3.zero;
                Vector3 next = n.tip + velocity * h;
                // Keep the bone length.
                next = pivot + (next - pivot).normalized * length;
                // Never swing further than the group allows. Checked before
                // the contacts, so a contact always has the last word: two
                // rules undoing each other every frame is what shook the
                // pendant and the coat.
                Vector3 free = next;
#if UNITY_EDITOR
                if (n.name == Probe && s == 0) ProbeLine = $"swing={Vector3.Angle(restDir, next - pivot):F1}/{maxAngle:F1} rest={(rest - n.lastRest).magnitude * 1000:F0}mm";
#endif
                if (Vector3.Dot(restDir, next - pivot) < straight)   // both are "length" long
                    next = pivot + Vector3.Slerp(restDir.normalized, (next - pivot).normalized, maxAngle / Vector3.Angle(restDir, next - pivot)) * length;
                if (near != 0)
                    for (int c = 0; c < body.Count; c++)
                    {
                        if ((near & 1 << c) == 0) continue;
                        Vector3 axis = Closest(body[c], next);
                        Vector3 away = next - axis;
                        float d = away.magnitude, min = n.clearance[c];
                        if (d < min && d > 1e-5f)
                            next = pivot + ((axis + away / d * min) - pivot).normalized * length;
                    }
                if (drape)
                    for (int pass = 0; pass < 2; pass++)
                    {
                        // Lie on the seat behind the knees, never sink into it.
                        Vector3 seatRight = Vector3.Cross(Vector3.up, seatForward);
                        bool onSeat = round || Mathf.Abs(Vector3.Dot(next - hips, seatRight)) < StageBackdrop.SeatHalfWidth * scale;
                        if (!onSeat || Vector3.Dot(next - hips, seatForward) >= .06f * scale || next.y >= seatY) continue;
                        if (!round) next.y = seatY;
                        else
                        {
                            // The ottoman ends behind him: what reaches past the edge hangs
                            // down beside it. A link bends over the edge the more, the
                            // closer to the edge it starts, without any switching.
                            // Each link hangs from the one above it, down to the floor.
                            float lowest = Mathf.Max(Mathf.Min(seatY, pivot.y) - length * (1 - edge), transform.position.y + .02f * scale);
                            if (next.y < lowest) next.y = lowest;
                            Vector3 from = Vector3.ProjectOnPlane(next - seatCentre, Vector3.up);
                            float r = from.magnitude;
                            if (r < seatRadius && r > 1e-4f) next += from / r * ((seatRadius - r) * (1 - edge));
                        }
                        next = pivot + (next - pivot).normalized * length;
                    }
                if (chest && n.pendant)
                {
                    float below = chestMid.y - next.y;
                    if (below > -.12f * scale && below < .16f * scale)
                    {
                        // The chest curves back toward the stomach below the pecs.
                        float skin = (.052f - Mathf.Max(0, below - .05f) * .3f) * scale;
                        float depth = Vector3.Dot(next - chestMid, bodyForward);
                        // It lies on the shirt: never inside, and drawn back onto
                        // it when it swings out (it is heavy metal on a cord).
                        if (depth < skin || depth > skin + .004f * scale)
                        {
                            // Only the pendant itself (lower links, below the pecs' centre)
                            // is drawn back: pulling the cord flipped it up.
                            float pull = depth < skin ? 1 : n.depth >= 2 ? PendantStick : 0;
                            next += bodyForward * (skin - depth) * pull;
                            next = pivot + (next - pivot).normalized * length;
                        }
                    }
                }
#if UNITY_EDITOR
                if (collide && (next - n.tip).magnitude / h > maxSpeed) { maxSpeed = (next - n.tip).magnitude / h; MaxSpeedBone = n.name; }
#endif
                n.tip = next;
                // The swing limit and a push out of the body, the seat or the
                // chest are contacts, not kicks: it moves the point but gives it no speed, so the
                // cloth rests against what it touches instead of bouncing off
                // it every frame (the visible jitter).
                n.lastTip += next - free;
#if UNITY_EDITOR
                if (n.name == Probe && s == 0) ProbeLine += $" push={(next - free).magnitude * 1000:F1}mm";
#endif
                // On a seat the cloth rests: drop most of the speed every step,
                // including the push-backs from the seat and the legs.
                if (drape)
                {
                    float loss = round ? Mathf.Lerp(.12f, .7f, edge) : .7f;
                    n.lastTip = Vector3.Lerp(n.lastTip, n.tip, 1f - Mathf.Pow(1f - loss, h * 120f));
                }
            }
            Vector3 dir = n.tip - pivot;
            n.lastRest = rest;
            n.bone.rotation = Quaternion.FromToRotation(restDir, dir) * n.bone.rotation;
        }
#if UNITY_EDITOR
        MaxSpeed = maxSpeed;
        float shake = 0;
        foreach (var n in nodes)
        {
            if (!n.collides && !n.pendant) continue;
            Vector3 local = transform.InverseTransformPoint(n.tip) * scale;
            Vector3 v = (local - n.frame1) / dt;          // m/s in the actor's frame
            float jerk = (v - n.frame2).magnitude;          // change of speed between frames
            if (n.frame1 != Vector3.zero && n.frame2 != Vector3.zero && jerk > shake) { shake = jerk; ShakeBone = n.name; }
            n.frame2 = n.frame1 == Vector3.zero ? Vector3.zero : v; n.frame1 = local;
        }
        Shake = shake;
#endif
    }

    static Vector3 Closest(Capsule c, Vector3 p)
    {
        float t = Mathf.Clamp01(Vector3.Dot(p - c.from, c.axis) * c.inverse);
        return c.from + c.axis * t;
    }

    static float Distance(Capsule c, Vector3 p) => Vector3.Distance(p, Closest(c, p));
}
