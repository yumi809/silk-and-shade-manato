using System.Collections.Generic;
using UnityEngine;

// Add a small bracing response to the sampled idle pose. Both feet keep the
// position and rotation the Animator gave them on this particular frame.
internal sealed class StockingLegReaction
{
    sealed class Leg
    {
        public Transform thigh, knee, foot;
        public Vector3 originalKnee, ankle, bend, load, target, velocity;
        public Quaternion sole;
        public float upper, lower, catchTime;

        public Leg(Dictionary<string, Transform> rig, string side)
        {
            thigh = rig["Thigh" + side];
            knee = rig["Knee" + side];
            foot = rig["Foot" + side];
        }

        public void Advance(float dt)
        {
            float blend = target.sqrMagnitude > 0 ? .085f : .17f;
            load = Vector3.SmoothDamp(load, target, ref velocity, blend, Mathf.Infinity, dt);
            if (catchTime > 0)
            {
                catchTime -= dt;
                if (catchTime <= 0) target = Vector3.zero;
            }
            if (target == Vector3.zero && load.sqrMagnitude < 1e-6f && velocity.sqrMagnitude < .0001f)
                load = velocity = Vector3.zero;
        }

        public void Snapshot()
        {
            Vector3 upperBone = knee.position - thigh.position;
            Vector3 lowerBone = foot.position - knee.position;
            originalKnee = knee.position;
            ankle = foot.position;
            sole = foot.rotation;
            upper = upperBone.magnitude;
            lower = lowerBone.magnitude;
            bend = Vector3.ProjectOnPlane(upperBone, (ankle - thigh.position).normalized);
        }

        public void Plant(CharacterDrag actor, Vector3 forward, Vector3 bias, Vector3 inward, float clearance)
        {
            Vector3 span = ankle - thigh.position;
            float d = span.magnitude;
            if (d < .0001f) return;
            Vector3 axis = span / d;
            Vector3 originalPole = bend.sqrMagnitude > .000001f ? bend.normalized : forward;
            Vector3 pole = Vector3.ProjectOnPlane(originalPole + bias, axis).normalized;
            float along = Mathf.Clamp((upper * upper - lower * lower + d * d) / (2 * d), -upper, upper);
            float height = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
            // The knee can rotate on a circle around the hip-to-ankle line
            // while both segment lengths and the planted ankle stay exact.
            Vector3 center = thigh.position + axis * along;
            float travel = Vector3.Dot(center + pole * height - originalKnee, inward);
            if (travel > 0 && height > .00001f)
            {
                float allowed = clearance > .00001f ? clearance * (1 - Mathf.Exp(-travel / clearance)) : 0;
                Vector3 lateral = Vector3.ProjectOnPlane(inward, axis);
                float spanAcross = height * lateral.magnitude;
                if (spanAcross > .00001f)
                {
                    lateral.Normalize();
                    float x = Mathf.Clamp((Vector3.Dot(originalKnee - center, inward) + allowed) / spanAcross, -1, 1);
                    Vector3 tangent = Vector3.Cross(axis, lateral);
                    if (Vector3.Dot(pole, tangent) < 0) tangent = -tangent;
                    pole = lateral * x + tangent * Mathf.Sqrt(Mathf.Max(0, 1 - x * x));
                }
            }
            Vector3 toKnee = axis * along + pole * height;
            actor.Turn(thigh, Align(knee.position - thigh.position, toKnee) * thigh.rotation);
            actor.Turn(knee, Align(foot.position - knee.position, ankle - knee.position) * knee.rotation);
            actor.Turn(foot, sole);
        }

        // FromToRotation skips very small rotations, which lets a planted sole
        // drift during the last frames of recovery. Both input lengths are fixed.
        static Quaternion Align(Vector3 from, Vector3 to)
        {
            from.Normalize();
            to.Normalize();
            float dot = Vector3.Dot(from, to);
            if (dot < -.9999f) return Quaternion.FromToRotation(from, to);
            Vector3 cross = Vector3.Cross(from, to);
            return new Quaternion(cross.x, cross.y, cross.z, 1 + dot).normalized;
        }
    }

    readonly Transform root, hips;
    readonly Leg left, right;
    Leg held;

    public StockingLegReaction(Transform root, Dictionary<string, Transform> rig)
    {
        this.root = root;
        hips = rig["Hips"];
        left = new Leg(rig, "L");
        right = new Leg(rig, "R");
    }

    public void Pull(Vector4 bind, Vector3 worldDrag, float tension)
    {
        Leg leg = bind.w > 0 ? left : right;
        if (held != leg) Release(false);
        held = leg;
        float amount = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.06f, .96f, tension));
        amount *= Mathf.Lerp(.86f, 1f, Mathf.InverseLerp(.12f, .66f, bind.y));
        leg.target = root.InverseTransformDirection(worldDrag).normalized * amount;
        leg.catchTime = 0;
    }

    public void Release(bool tore)
    {
        if (held == null) return;
        // A rapid flick can tear the cloth in one frame. Let the knees briefly
        // catch that impulse before the slower return to the underlying idle.
        if (tore) held.catchTime = .085f;
        else held.target = Vector3.zero;
        held = null;
    }

    public void Clear()
    {
        held = null;
        left.target = left.load = left.velocity = right.target = right.load = right.velocity = Vector3.zero;
        left.catchTime = right.catchTime = 0;
    }

    public bool Apply(CharacterDrag actor, float dt)
    {
        left.Advance(dt);
        right.Advance(dt);
        float l = left.load.magnitude, r = right.load.magnitude;
        float force = Mathf.Max(l, r);
        if (force <= 0) return false;

        left.Snapshot();
        right.Snapshot();
        // Unlock a nearly straight knee without stretching either bone. The
        // small shared lowering also lets the supporting knee give slightly.
        float length = Mathf.Min(left.upper + left.lower, right.upper + right.lower);
        float lift = Mathf.Max(0, Mathf.Max(left.load.y, right.load.y));
        actor.Save(hips);
        hips.position -= root.up * (length * (.0085f + .002f * lift) * force * force);

        // Both knees brace inward; the loaded side leads. A smaller component
        // follows the drag direction in actor space, including at an oblique view.
        Vector3 response = Vector3.ClampMagnitude(left.load + right.load, 1);
        Vector3 direction = root.right * (.19f * response.x) + root.forward * (.16f * response.z);
        // Reserve room for the two skinned knee surfaces in the current pose.
        // The loaded side may use more of the free gap, with a smooth handover.
        Vector3 across = root.right;
        float baseGap = Vector3.Dot(left.originalKnee - right.originalKnee, across);
        float freeGap = Mathf.Max(0, baseGap - .116f * length);
        float leftShare = .5f + .12f * (l - r) / (l + r);
        left.Plant(actor, root.forward, direction - across * (.96f * l + .42f * r), -across, freeGap * leftShare);
        right.Plant(actor, root.forward, direction + across * (.96f * r + .42f * l), across, freeGap * (1 - leftShare));
        return true;
    }
}
