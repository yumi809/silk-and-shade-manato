using System;
using System.Collections.Generic;
using UnityEngine;

// A small articulated cloth strip. Only the ribbon bones are written; the
// renderer, UVs and garment attachment keep their authored topology.
public sealed class RibbonSimulation
{
    public const int JointCount = 7;
    const float Step = 1f / 120f;
    const int CapsuleCount = 9;
    public static string BoneName(string side, int index) =>
        index == 0 ? "Ribbon" + side : index == JointCount - 1 ? "RibbonTip" + side : "Ribbon" + index + side;

    sealed class Strip
    {
        public readonly Transform[] bones = new Transform[JointCount];
        public readonly Vector3[] position = new Vector3[JointCount];
        public readonly Vector3[] speed = new Vector3[JointCount];
        public readonly Vector3[] target = new Vector3[JointCount];
        public readonly Vector3[] previousTarget = new Vector3[JointCount];
        public readonly Vector3[] guide = new Vector3[JointCount];
        public readonly Vector3[] animated = new Vector3[JointCount];
        public readonly float[] length = new float[JointCount];
        public readonly float phase;
        public Strip(float phase) { this.phase = phase; }
    }

    struct Capsule
    {
        public Vector3 a, b;
        public float radius;
    }

    readonly Transform root, hips, chest, head;
    readonly Transform[] arms = new Transform[4], legs = new Transform[6];
    readonly Strip[] strips = new Strip[2];
    readonly Capsule[] capsules = new Capsule[CapsuleCount];
    readonly Capsule[] previousCapsules = new Capsule[CapsuleCount];
    readonly Capsule[] stepCapsules = new Capsule[CapsuleCount];
    bool initialized, held;
    int selected = -1, gripJoint;
    float gripWeight, clock, windGain, scale;
    Vector3 gripOrigin, gripOffset, previousRootPosition;
    Quaternion previousRootRotation;

    public bool Held => held;
    public bool Ready => strips[0] != null && strips[1] != null;

    public RibbonSimulation(Transform root, Dictionary<string, Transform> rig)
    {
        this.root = root;
        hips = rig["Hips"];
        chest = rig["Chest"];
        head = rig["Head"];
        for (int s = 0; s < 2; s++)
        {
            string side = s == 0 ? "L" : "R";
            arms[s * 2] = rig["Arm" + side];
            arms[s * 2 + 1] = rig["Elbow" + side];
            legs[s * 3] = rig["Thigh" + side];
            legs[s * 3 + 1] = rig["Knee" + side];
            legs[s * 3 + 2] = rig["Foot" + side];
            var strip = new Strip(s == 0 ? .4f : 2.1f);
            bool complete = true;
            for (int j = 0; j < JointCount; j++)
                complete &= rig.TryGetValue(BoneName(side, j), out strip.bones[j]);
            if (complete) strips[s] = strip;
        }
    }

    public void Reset()
    {
        initialized = held = false;
        selected = -1;
        gripWeight = clock = 0;
        if (!Ready) return;
        foreach (var strip in strips) Array.Clear(strip.speed, 0, JointCount);
    }

    public bool Begin(StockingSurface.Hit hit)
    {
        if (!Ready) return false;
        // Hit.center.x stores the attachment side from the bake. The two
        // ribbons cross the centre of the back, so geometric x is not a side.
        selected = hit.center.x > 0 ? 0 : 1;
        var strip = strips[selected];
        float best = float.PositiveInfinity;
        gripJoint = 1;
        for (int i = 1; i < JointCount; i++)
        {
            float distance = (strip.bones[i].position - hit.world).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            gripJoint = i;
        }
        gripOrigin = hit.world;
        gripOffset = root.InverseTransformVector(hit.world - strip.bones[gripJoint].position);
        gripWeight = 0;
        held = true;
        return true;
    }

    public void Release() => held = false;

    void CaptureTargets()
    {
        foreach (var strip in strips)
        {
            for (int i = 0; i < JointCount; i++)
                strip.animated[i] = strip.bones[i].position;
            strip.target[0] = strip.animated[0];
            for (int i = 1; i < JointCount; i++)
            {
                Vector3 segment = strip.animated[i] - strip.animated[i - 1];
                strip.length[i] = segment.magnitude;
                float along = (i - .5f) / (JointCount - 1);
                // Keep the attachment firm, then let the end hang progressively.
                // This curved rest target removes the old two rigid plates.
                float drape = Mathf.Lerp(3f, 37f, along * along) * Mathf.Deg2Rad;
                Vector3 hanging = Vector3.RotateTowards(segment.normalized, Vector3.down, drape, 0);
                strip.target[i] = strip.target[i - 1] + hanging * strip.length[i];
            }
        }
    }

    void SpreadGrip(Strip strip, Vector3 destination)
    {
        Vector3 anchor = strip.target[0];
        float reach = 0;
        for (int i = 1; i <= gripJoint; i++) reach += strip.length[i];
        destination = anchor + Vector3.ClampMagnitude(destination - anchor, reach * .985f);
        // CCD moves the portion above the grip; the free end keeps bending
        // below it. No bone is translated and the attachment cannot detach.
        for (int pass = 0; pass < 3; pass++)
            for (int joint = gripJoint - 1; joint >= 0; joint--)
            {
                Vector3 from = strip.target[gripJoint] - strip.target[joint];
                Vector3 to = destination - strip.target[joint];
                if (from.sqrMagnitude < 1e-9f || to.sqrMagnitude < 1e-9f) continue;
                Quaternion swing = Quaternion.FromToRotation(from, to);
                swing = Quaternion.RotateTowards(Quaternion.identity, swing, (joint == 0 ? 9f : 16f) * gripWeight);
                Vector3 pivot = strip.target[joint];
                for (int i = joint + 1; i < JointCount; i++)
                    strip.target[i] = pivot + swing * (strip.target[i] - pivot);
            }
        for (int i = gripJoint + 1; i < JointCount; i++)
        {
            Vector3 direction = strip.target[i] - strip.target[i - 1];
            direction = direction.sqrMagnitude > 1e-10f ? direction.normalized : Vector3.down;
            direction = Vector3.RotateTowards(direction, Vector3.down,
                .13f * gripWeight * (i - gripJoint), 0);
            strip.target[i] = strip.target[i - 1] + direction * strip.length[i];
        }
    }

    void CaptureCapsules()
    {
        Vector3 up = root.up * scale;
        int k = 0;
        void Add(Vector3 a, Vector3 b, float radius)
        {
            capsules[k++] = new Capsule { a = a, b = b, radius = radius * scale };
        }
        // Include a little clearance for the width of the fabric. The lower
        // capsule represents the back of the skirt rather than the bare pelvis.
        Add(hips.position + up * .065f, chest.position + up * .045f, .157f);
        Add(hips.position - up * .12f, hips.position + up * .015f, .211f);
        for (int s = 0; s < 2; s++)
        {
            Add(legs[s * 3].position, legs[s * 3 + 1].position, .093f);
            Add(legs[s * 3 + 1].position, legs[s * 3 + 2].position, .077f);
            Add(arms[s * 2].position, arms[s * 2 + 1].position, .071f);
        }
        Add(head.position + up * .05f, head.position + up * .12f, .125f);
    }

    static Vector3 Closest(Vector3 point, Capsule capsule)
    {
        Vector3 axis = capsule.b - capsule.a;
        float length = axis.sqrMagnitude;
        float along = length > 1e-10f ? Mathf.Clamp01(Vector3.Dot(point - capsule.a, axis) / length) : 0;
        return capsule.a + axis * along;
    }

    Vector3 Outside(Vector3 point)
    {
        for (int i = 0; i < CapsuleCount; i++)
        {
            var capsule = stepCapsules[i];
            Vector3 offset = point - Closest(point, capsule);
            float squared = offset.sqrMagnitude;
            if (squared >= capsule.radius * capsule.radius) continue;
            Vector3 normal = squared > 1e-12f ? offset / Mathf.Sqrt(squared) : -root.forward;
            point += normal * (capsule.radius + .0003f * scale - Mathf.Sqrt(squared));
        }
        return point;
    }

    void Constrain(Strip strip, int i)
    {
        Vector3 anchor = strip.position[i - 1];
        Vector3 rest = (strip.guide[i] - strip.guide[i - 1]).normalized;
        Vector3 direction = strip.position[i] - anchor;
        direction = direction.sqrMagnitude > 1e-10f ? direction.normalized : rest;
        float along = i / (float)(JointCount - 1);
        float freedom = (held && selected >= 0 && strips[selected] == strip) ? 1 : 0;
        direction = Vector3.RotateTowards(rest, direction,
            Mathf.Lerp(28, 48, along) * Mathf.Deg2Rad + freedom * .4f, 0);
        if (i > 1)
        {
            Vector3 reference = strip.guide[i - 1] - strip.guide[i - 2];
            Vector3 preceding = strip.position[i - 1] - strip.position[i - 2];
            Vector3 transported = Quaternion.FromToRotation(reference, preceding) * rest;
            direction = Vector3.RotateTowards(transported, direction,
                Mathf.Lerp(18, 31, along) * Mathf.Deg2Rad, 0);
        }
        // Project collision corrections back onto the fixed-length segment.
        // The result is exactly the endpoint later produced by bone rotation.
        float length = strip.length[i];
        Vector3 end = anchor + direction * length;
        for (int pass = 0; pass < 6; pass++)
        {
            Vector3 safe = Outside(end);
            if (i > 1)
            {
                Vector3 middle = (anchor + end) * .5f;
                safe += (Outside(middle) - middle) * 2;
            }
            if ((safe - end).sqrMagnitude < 1e-10f) break;
            Vector3 moved = safe - anchor;
            if (moved.sqrMagnitude < 1e-12f) break;
            end = anchor + moved.normalized * length;
        }
        strip.position[i] = end;
    }

    void Initialize(bool draped)
    {
        foreach (var strip in strips)
            for (int i = 0; i < JointCount; i++)
            {
                strip.position[i] = draped ? strip.target[i] : strip.animated[i];
                strip.previousTarget[i] = strip.target[i];
                strip.speed[i] = Vector3.zero;
            }
        Array.Copy(capsules, previousCapsules, CapsuleCount);
        initialized = true;
    }

    public void Tick(CharacterDrag owner, float dt, float wind, Vector3 drag)
    {
        if (!Ready || !(dt > 0)) return;
        scale = Mathf.Max(.001f, Mathf.Abs(root.lossyScale.x));
        bool discontinuity = initialized && (dt > .2f ||
            Vector3.Distance(previousRootPosition, root.position) > .45f * scale ||
            Quaternion.Angle(previousRootRotation, root.rotation) > 75f);
        dt = Mathf.Min(dt, .1f);
        gripWeight = Mathf.MoveTowards(gripWeight, held ? 1 : 0, dt * (held ? 14 : 5));
        windGain = Mathf.MoveTowards(windGain, Mathf.Clamp01(wind), dt * 1.8f);
        CaptureTargets();
        if (selected >= 0 && gripWeight > 0)
            SpreadGrip(strips[selected], gripOrigin + drag - root.TransformVector(gripOffset));
        CaptureCapsules();
        if (!initialized || discontinuity) Initialize(discontinuity);
        int steps = Mathf.Max(1, Mathf.CeilToInt(dt / Step));
        float h = dt / steps;
        for (int step = 0; step < steps; step++)
        {
            float t = (step + 1f) / steps;
            float sampleTime = clock + h * (step + 1);
            for (int c = 0; c < CapsuleCount; c++)
                stepCapsules[c] = new Capsule
                {
                    a = Vector3.Lerp(previousCapsules[c].a, capsules[c].a, t),
                    b = Vector3.Lerp(previousCapsules[c].b, capsules[c].b, t),
                    radius = capsules[c].radius
                };
            foreach (var strip in strips)
            {
                for (int i = 0; i < JointCount; i++)
                    strip.guide[i] = Vector3.Lerp(strip.previousTarget[i], strip.target[i], t);
                strip.position[0] = strip.guide[0];
                strip.speed[0] = Vector3.zero;
                for (int i = 1; i < JointCount; i++)
                {
                    float along = i / (float)(JointCount - 1);
                    Vector3 old = strip.position[i];
                    float stiffness = Mathf.Lerp(85f, 28f, along);
                    Vector3 breeze = root.right * (Mathf.Sin(sampleTime * 1.65f - i * .48f + strip.phase) * .30f +
                        Mathf.Sin(sampleTime * 6.8f - i * .9f + strip.phase) * .075f);
                    breeze += root.forward * Mathf.Sin(sampleTime * 1.15f + strip.phase) * .12f;
                    Vector3 acceleration = (strip.guide[i] - old) * stiffness +
                        (Vector3.down * .82f + breeze * windGain * along) * scale;
                    strip.speed[i] = (strip.speed[i] + acceleration * h) *
                        Mathf.Exp(-Mathf.Lerp(7.5f, 4.8f, along) * h);
                    strip.position[i] += Vector3.ClampMagnitude(strip.speed[i], 2.8f * scale) * h;
                    Constrain(strip, i);
                    strip.speed[i] = Vector3.ClampMagnitude((strip.position[i] - old) / h, 2.8f * scale);
                }
            }
        }
        foreach (var strip in strips)
        {
            strip.position[0] = strip.bones[0].position;
            for (int i = 0; i < JointCount - 1; i++)
            {
                Transform bone = strip.bones[i];
                Vector3 from = strip.bones[i + 1].position - bone.position;
                Vector3 to = strip.position[i + 1] - bone.position;
                if (from.sqrMagnitude > 1e-10f && to.sqrMagnitude > 1e-10f)
                    owner.Turn(bone, Quaternion.FromToRotation(from, to) * bone.rotation);
                // Synchronize to the actual hierarchy, not an unconstrained
                // particle path which would create a fresh impulse next frame.
                strip.position[i + 1] = strip.bones[i + 1].position;
            }
            Array.Copy(strip.target, strip.previousTarget, JointCount);
        }
        Array.Copy(capsules, previousCapsules, CapsuleCount);
        previousRootPosition = root.position;
        previousRootRotation = root.rotation;
        clock += dt;
    }
}
