using System.Collections.Generic;
using UnityEngine;

// A head is solid: fingers that touch his face, glasses or hair stay on them and
// never sink in. The outside of the head (skin, hair, glasses) is measured once
// from his own mesh as a distance for every direction, and every point of the
// hand is held against it each frame. Written for this viewer.
public sealed class HeadGuard
{
    const int Rows = 90, Columns = 180;           // two degrees a cell
    const float Sink = .001f;                     // skin gives a little, metres

    sealed class Side
    {
        public bool right;
        public Transform wrist;
        public readonly List<Transform> bones = new List<Transform>();
        public readonly List<Vector3> points = new List<Vector3>();
        public readonly List<int> bone = new List<int>();
        public Vector3 offset, speed, last;             // in the space of the head
        public Vector3[] now;
        public readonly List<Transform>[] joints = { new List<Transform>(), new List<Transform>(), new List<Transform>(), new List<Transform>(), new List<Transform>() };   // the thumb first
        public readonly float[,] turn = new float[5, 3];          // how far each joint is opened, degrees
        public Vector3 way;                                       // where the hand leaves the head, smoothed
        public readonly List<int> finger = new List<int>();       // of each bone, -1 = the palm
        public readonly float[] deep = new float[6];              // the way out of each finger and of the palm
        public readonly Vector3[] where = new Vector3[5];
    }

    readonly Transform head;
    readonly ActorPoses poses;
    Side[] sides;
    readonly float[] radius = new float[Rows * Columns];
    readonly float metre;
    Vector3 centre;                               // in the space of the head, not scaled
    Quaternion axes = Quaternion.identity;        // the space of the head to that of the map: y up, z ahead
    public static bool Off;                       // to compare
    public float Depth { get; private set; }      // how deep the hand was before, metres
    public float Left { get; private set; }       // and after
    public float Moved { get; private set; }
    public static float WorstBefore, WorstAfter, WorstMoved, Inside, WorstStep, Nearest = 9;   // since they were last set to nothing
    readonly Transform actor;
    bool ready;
    public bool Busy => sides != null && (sides[0].offset.sqrMagnitude > 1e-7f || sides[1].offset.sqrMagnitude > 1e-7f);

    public HeadGuard(Transform actor, Transform head, ActorPoses poses, Vector3 forward)
    {
        this.actor = actor; this.head = head; this.poses = poses;
        metre = Mathf.Abs(actor.lossyScale.y);
        axes = Quaternion.Inverse(Quaternion.Inverse(head.rotation) * Quaternion.LookRotation(forward, Vector3.up));
    }

    // At the first gesture, not while he is loading.
    void Prepare()
    {
        ready = true;
        sides = new[] { New(actor, true), New(actor, false) };
        var surface = new List<Vector3>();        // triangles, in metres from the head joint
        foreach (var r in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = r.sharedMesh;
            if (!mesh) continue;
            if (!mesh.isReadable) { skipped += r.name + " "; continue; }
            var weights = mesh.boneWeights;
            var bind = mesh.bindposes;
            var bones = r.bones;
            if (weights.Length != mesh.vertexCount || bones.Length == 0 || bind.Length != bones.Length) continue;
            var vertices = mesh.vertices;
            var ofHead = System.Array.ConvertAll(bones, b => b && b.IsChildOf(head));
            // Through the bone the vertex hangs on: where it is while nothing sways.
            var place = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) if (ofHead[i]) place[i] = head.worldToLocalMatrix * bones[i].localToWorldMatrix * bind[i];
            Vector3 At(int v) => Metres(place[weights[v].boneIndex0].MultiplyPoint3x4(vertices[v]));
            if (System.Array.IndexOf(ofHead, true) >= 0)
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetIndexCount(s) == 0 || mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    var t = mesh.GetTriangles(s);
                    for (int i = 0; i < t.Length; i += 3)
                        if (ofHead[weights[t[i]].boneIndex0] && ofHead[weights[t[i + 1]].boneIndex0] && ofHead[weights[t[i + 2]].boneIndex0])
                        { surface.Add(At(t[i])); surface.Add(At(t[i + 1])); surface.Add(At(t[i + 2])); }
                }
            foreach (var side in sides)
            {
                var index = System.Array.ConvertAll(bones, b => b ? side.bones.IndexOf(b) : -1);
                for (int v = 0; v < weights.Length; v++)
                {
                    int at = index[weights[v].boneIndex0];
                    if (at < 0 || weights[v].weight0 < .5f) continue;
                    side.points.Add(bind[weights[v].boneIndex0].MultiplyPoint3x4(vertices[v]));
                    side.bone.Add(at);
                }
            }
        }
        foreach (var side in sides) { Thin(side); side.now = new Vector3[side.points.Count]; }
        Measure(surface);
        if (Debug.isDebugBuild) Debug.Log($"HeadGuard {actor.name} triangles={surface.Count / 3} right={sides[0].points.Count}/{sides[0].bones.Count} left={sides[1].points.Count}/{sides[1].bones.Count} centre={centre * 1000} front={Radius(Vector3.forward) * 1000:0} side={Radius(Vector3.right) * 1000:0} top={Radius(Vector3.up) * 1000:0} skipped={skipped} metre={metre}");
    }
    string skipped = "";

    static Side New(Transform actor, bool right)
    {
        string s = right ? "Bip001 R " : "Bip001 L ";
        var side = new Side { right = right };
        foreach (var t in actor.GetComponentsInChildren<Transform>(true))
            if (t.name == s + "Hand") { side.wrist = t; side.bones.Add(t); side.finger.Add(-1); }
            else if (t.name.StartsWith(s + "Finger"))
            {
                int finger = Mathf.Clamp(t.name[(s + "Finger").Length] - '0', 0, 4);
                side.bones.Add(t); side.finger.Add(finger);
                side.joints[finger].Add(t);
            }
        return side;
    }

    // One point for every four millimetres of glove is enough.
    void Thin(Side side)
    {
        var seen = new HashSet<(int, int, int, int)>();
        int n = 0;
        for (int i = 0; i < side.points.Count; i++)
        {
            var p = side.bones[side.bone[i]].TransformVector(side.points[i]) / (metre * .004f);
            if (!seen.Add((side.bone[i], Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y), Mathf.RoundToInt(p.z)))) continue;
            side.points[n] = side.points[i]; side.bone[n++] = side.bone[i];
        }
        side.points.RemoveRange(n, side.points.Count - n);
        side.bone.RemoveRange(n, side.bone.Count - n);
    }

    // From the space of the head bone to metres in the space of the map.
    Vector3 Metres(Vector3 local) => axes * (Quaternion.Inverse(head.rotation) * head.TransformVector(local)) / metre;
    Vector3 ToMap(Vector3 world) => axes * (Quaternion.Inverse(head.rotation) * (world - head.position)) / metre - centre;
    Vector3 ToWorld(Vector3 way) => head.rotation * (Quaternion.Inverse(axes) * way) * metre;

    void Measure(List<Vector3> surface)
    {
        if (surface.Count == 0) return;
        // The middle of what is near the joint: long hair, wings and hats do not count.
        Vector3 low = Vector3.one * 9, high = -low;
        foreach (var p in surface) if (Mathf.Abs(p.x) < .1f && p.y > -.02f && p.y < .2f && Mathf.Abs(p.z) < .12f) { low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
        centre = low.x < high.x ? new Vector3(0, .085f, (low.z + high.z) * .5f) : new Vector3(0, .085f, .01f);
        for (int i = 0; i < surface.Count; i += 3)
        {
            Vector3 a = surface[i] - centre, b = surface[i + 1] - centre, c = surface[i + 2] - centre;
            if (Mathf.Min(a.magnitude, Mathf.Min(b.magnitude, c.magnitude)) > .26f) continue;
            int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((a - b).magnitude, Mathf.Max((b - c).magnitude, (c - a).magnitude)) / .003f), 1, 60);
            for (int u = 0; u <= n; u++)
                for (int v = 0; v <= n - u; v++)
                {
                    Vector3 p = a + (b - a) * ((float)u / n) + (c - a) * ((float)v / n);
                    float d = p.magnitude;
                    if (d > .26f || d < .01f) continue;
                    int cell = Cell(p);
                    if (radius[cell] < d) radius[cell] = d;
                }
        }
        // Single spikes of hair, ears and the edge of a hat are not the head: whatever is
        // narrower than sixteen degrees goes, the rest keeps its size.
        Spread(5, true); Spread(5, false);        // close the gaps between samples
        Spread(8, false); Spread(8, true);
        Soften(3);
    }

    static int Cell(Vector3 p)
    {
        int row = Mathf.Clamp((int)(Mathf.Acos(Mathf.Clamp(p.y / p.magnitude, -1, 1)) / Mathf.PI * Rows), 0, Rows - 1);
        int column = Mathf.Clamp((int)((Mathf.Atan2(p.x, p.z) / (2 * Mathf.PI) + .5f) * Columns), 0, Columns - 1);
        return row * Columns + column;
    }

    static Vector3 Way(int cell)
    {
        float down = (cell / Columns + .5f) / Rows * Mathf.PI, round = ((cell % Columns + .5f) / Columns - .5f) * 2 * Mathf.PI;
        return new Vector3(Mathf.Sin(down) * Mathf.Sin(round), Mathf.Cos(down), Mathf.Sin(down) * Mathf.Cos(round));
    }

    // Every cell takes the largest (or smallest) of those within so many degrees.
    void Spread(float degrees, bool largest) => Around(degrees, (best, _, value, first) => first ? value : largest ? Mathf.Max(best, value) : Mathf.Min(best, value), false);
    void Soften(float degrees) => Around(degrees, (sum, _, value, first) => first ? value : sum + value, true);

    void Around(float degrees, System.Func<float, int, float, bool, float> take, bool mean)
    {
        var was = (float[])radius.Clone();
        int rows = Mathf.CeilToInt(degrees / 2);
        float near = Mathf.Cos(degrees * Mathf.Deg2Rad);
        for (int cell = 0; cell < was.Length; cell++)
        {
            Vector3 way = Way(cell);
            int row = cell / Columns, column = cell % Columns, count = 0;
            float result = 0;
            for (int y = Mathf.Max(0, row - rows); y <= Mathf.Min(Rows - 1, row + rows); y++)
            {
                float ring = Mathf.Sin((y + .5f) / Rows * Mathf.PI);
                int wide = Mathf.Min(Columns / 2 - 1, Mathf.CeilToInt(rows / Mathf.Max(ring, .02f)));
                for (int x = -wide; x <= wide; x++)
                {
                    int other = y * Columns + (column + x + Columns) % Columns;
                    if (Vector3.Dot(way, Way(other)) < near) continue;
                    result = take(result, count, was[other], count == 0); count++;
                }
            }
            radius[cell] = count == 0 ? was[cell] : mean ? result / count : result;
        }
    }

    float Radius(Vector3 p)
    {
        // Between the four nearest cells, or the hand would tremble.
        float y = Mathf.Clamp(Mathf.Acos(Mathf.Clamp(p.y / p.magnitude, -1, 1)) / Mathf.PI * Rows - .5f, 0, Rows - 1.001f);
        float x = (Mathf.Atan2(p.x, p.z) / (2 * Mathf.PI) + .5f) * Columns - .5f + Columns;
        int y0 = (int)y, x0 = (int)x;
        float fy = y - y0, fx = x - x0;
        float At(int row, int column) => radius[row * Columns + column % Columns];
        return Mathf.Lerp(Mathf.Lerp(At(y0, x0), At(y0, x0 + 1), fx), Mathf.Lerp(At(y0 + 1, x0), At(y0 + 1, x0 + 1), fx), fy);
    }

    float Deepest(Side side, Vector3 offset, out Vector3 at)
    {
        float worst = 0; at = default;
        for (int i = 0; i < side.now.Length; i++)
        {
            Vector3 p = side.now[i] + offset;
            float d = p.magnitude;
            if (d > .27f || d < .001f) continue;
            float deep = Radius(p) - d;
            if (deep > worst) { worst = deep; at = p; }
        }
        return worst;
    }

    // After the head and the hands have their places in this frame.
    public void Apply(float dt)
    {
        if (!ready) Prepare();
        Depth = Left = Moved = 0;
        foreach (var side in sides)
        {
            if (!side.wrist || side.now.Length == 0) continue;
            Look(side);
            float deep = Deepest(side, Vector3.zero, out _);
            Depth = Mathf.Max(Depth, deep);
            if (Off) { Left = Depth; continue; }
            // The fingers lie along the face first, the thumb goes to the side; only then the whole hand moves.
            Vector3 way = Ahead(side);
            side.way = way = side.way == Vector3.zero || deep == 0 && side.offset.sqrMagnitude < 1e-8f ? way : Vector3.Slerp(side.way, way, 1 - Mathf.Exp(-dt * 9)).normalized;
            Lay(side, way, dt);
            Vector3 want = way * Out(side, Vector3.zero, way);
            // It comes and goes softly; what the softness leaves inside goes out at once.
            side.offset = Vector3.SmoothDamp(side.offset, want, ref side.speed, .07f, 99, Mathf.Max(dt, 1e-4f));
            side.offset += way * Out(side, side.offset, way);
            if (side.offset.sqrMagnitude < 1e-9f) continue;
            WorstStep = Mathf.Max(WorstStep, (side.offset - side.last).magnitude);
            side.last = side.offset;
            poses.Shift(side.right, ToWorld(side.offset));
            Left = Mathf.Max(Left, Deepest(side, side.offset, out _));
            Moved = Mathf.Max(Moved, side.offset.magnitude);
        }
        foreach (var side in sides) foreach (var p in side.now) if (p.magnitude > .001f) Nearest = Mathf.Min(Nearest, p.magnitude - Radius(p));
        WorstBefore = Mathf.Max(WorstBefore, Depth); WorstAfter = Mathf.Max(WorstAfter, Left); WorstMoved = Mathf.Max(WorstMoved, Moved);
        if (Depth > .004f) Inside += dt;
    }

    void Look(Side side)
    {
        for (int i = 0; i < side.now.Length; i++) side.now[i] = ToMap(side.bones[side.bone[i]].TransformPoint(side.points[i]));
    }

    // How far a point has to go along `way` to come out of the head; nothing if it is outside.
    float Exit(Vector3 p, Vector3 way)
    {
        bool In(float t) { Vector3 q = p + way * t; float d = q.magnitude; return d < .27f && (d < .01f || Radius(q) - d > Sink); }
        if (!In(0)) return 0;
        const float step = .008f;
        float far = step;
        while (far < .32f && In(far)) far += step;
        float low = far - step;
        for (int i = 0; i < 5; i++) { float half = (low + far) * .5f; if (In(half)) low = half; else far = half; }
        return far;
    }

    // Fingers that are deeper than the palm open along the face: every joint until it is
    // straight, the knuckle a little farther, as a hand laid on something round does.
    void Lay(Side side, Vector3 way, float dt)
    {
        for (int k = 0; k < 6; k++) side.deep[k] = 0;
        for (int i = 0; i < side.now.Length; i++)
        {
            float deep = Exit(side.now[i], way);
            int finger = side.finger[side.bone[i]], k = finger < 0 ? 5 : finger;
            if (deep <= side.deep[k]) continue;
            side.deep[k] = deep;
            if (finger >= 0) side.where[finger] = side.now[i];
        }
        bool turned = false;
        float soft = 1 - Mathf.Exp(-dt * 14);
        // They bend about the line of the knuckles, or they would spread like a fan.
        Vector3 line = side.joints[1].Count > 0 && side.joints[4].Count > 0 ? side.joints[1][0].position - side.joints[4][0].position : Vector3.zero;
        for (int k = 0; k < 5; k++)
        {
            var joints = side.joints[k];
            if (joints.Count < 2) continue;
            Vector3 lever = joints[joints.Count - 1].position - joints[0].position, out_ = ToWorld(way);
            Vector3 axis = Vector3.Cross(lever, out_);
            if (k > 0 && line != Vector3.zero) axis = line * Mathf.Sign(Vector3.Dot(line, axis));
            axis = axis.normalized;
            float more = side.deep[k] - side.deep[5];
            float need = more > .001f ? more * metre / Mathf.Max((side.where[k] - ToMap(joints[0].position)).magnitude * metre, .03f * metre) * Mathf.Rad2Deg * .6f : 0;
            // How bent it is now, against the way it opens.
            float knuckle = Vector3.SignedAngle(Flat(joints[1].position - joints[0].position, axis), Flat(joints[0].position - side.wrist.position, axis), axis);
            float middle = joints.Count > 2 ? Vector3.SignedAngle(Flat(joints[2].position - joints[1].position, axis), Flat(joints[1].position - joints[0].position, axis), axis) : 0;
            for (int j = 0; j < Mathf.Min(3, joints.Count); j++)
            {
                float most = k == 0 ? (j == 0 ? 35 : 6) : Mathf.Max(0, j == 0 ? Mathf.Clamp(knuckle, 0, 60) + 20 : middle + 3);
                side.turn[k, j] = Mathf.Lerp(side.turn[k, j], Mathf.Clamp(need, 0, most), soft);
                if (side.turn[k, j] < .05f) continue;
                joints[j].rotation = Quaternion.AngleAxis(side.turn[k, j], axis) * joints[j].rotation;
                turned = true;
            }
        }
        if (turned) Look(side);
    }

    static Vector3 Flat(Vector3 v, Vector3 axis) => Vector3.ProjectOnPlane(v, axis);

    // Straight ahead of the face, or aside at the temple and behind the ear; never up or down along it.
    Vector3 Ahead(Side side)
    {
        Vector3 middle = Vector3.zero;
        foreach (var p in side.now) middle += p;
        middle /= side.now.Length;
        float flat = Mathf.Max(new Vector2(middle.x, middle.z).magnitude, .01f);
        Vector3 aside = new Vector3(middle.x, 0, middle.z) / flat;
        return Vector3.Slerp(aside, Vector3.forward, Mathf.SmoothStep(0, 1, (middle.z / flat - .15f) / .5f)).normalized;
    }

    // How far along `way` until nothing is inside.
    float Out(Side side, Vector3 offset, Vector3 way)
    {
        float far = 0;
        for (int round = 0; round < 5; round++)
        {
            float more = 0;
            foreach (var p in side.now) more = Mathf.Max(more, Exit(p + offset + way * far, way));
            if (more == 0) break;
            far += more;
        }
        return far;
    }
}
