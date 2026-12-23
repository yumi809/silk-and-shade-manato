using System;
using System.Collections.Generic;
using UnityEngine;

// The same two continuous, overlapping regions drive picking, cursor contact
// and rendering. Never edit the animation pose or any imported shared mesh.
internal sealed class BodiceMotion : IDisposable
{
    const float FreeLimit = .016f;
    internal const float Limit = .035f;
    readonly Transform root, chest, left, right;
    readonly Vector3 lever;
    readonly float height, depth, frequency;
    readonly List<Binding> bindings = new List<Binding>(2);
    Vector3 previous, previousSpeed;
    Spring a, b;
    Vector2 influence;
    Vector3 travel;
    bool initialized;
    public bool Held => influence.sqrMagnitude > 0;

    struct Spring
    {
        public Vector3 offset, velocity, anchor;

        public void Press(float gain)
        {
            // Press is an impulse as well as a small sustained indentation.
            // A click shorter than one simulation frame must still register.
            anchor = offset + new Vector3(0, -.002f, -.006f) * gain;
            velocity += new Vector3(0, -.18f, -.32f) * gain;
        }

        public void Step(Vector3 impulse, Vector3 drag, float gain, float frequency, int steps, float h)
        {
            Vector3 target = gain > 0 ? Vector3.ClampMagnitude(anchor + drag * gain, Limit) : default;
            float rate = gain > 0 ? 48f : frequency;
            float damping = (gain > 0 ? 1.65f : 1.05f) * rate;
            // Preserve the extra travel during release, not a snap back to
            // the smaller passive-inertia envelope on the first free frame.
            float range = gain > 0 || offset.sqrMagnitude > FreeLimit*FreeLimit ? Limit : FreeLimit;
            velocity += impulse;
            for (int i = 0; i < steps; i++)
            {
                velocity += ((target - offset) * (rate * rate) - velocity * damping) * h;
                offset = Vector3.ClampMagnitude(offset + velocity * h, range);
            }
            if ((offset-target).sqrMagnitude < 1e-10f && velocity.sqrMagnitude < 1e-7f)
            {
                offset = target;
                velocity = default;
            }
        }
    }

    struct Binding
    {
        public SkinnedMeshRenderer skin;
        public Mesh original, mesh;
        public int first;
    }

    public BodiceMotion(Transform root, Transform chest, float height, float depth, float frequency)
    {
        this.root = root;
        this.chest = chest;
        this.height = height;
        this.depth = depth;
        this.frequency = frequency;
        lever = chest.InverseTransformVector(root.TransformVector(new Vector3(0, .03f, .115f)));
    }

    public BodiceMotion(Transform root, Transform chest, Transform left, Transform right, StockingSurface.Part part)
        : this(root, chest, 0, 0, 23)
    {
        this.left = left;
        this.right = right;
        // Moving an authored joint translates all its descendants too.
        var bones = part.renderer.bones;
        var palette = new Vector2[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            if (bones[i])
                palette[i] = bones[i].IsChildOf(left) ? Vector2.right : bones[i].IsChildOf(right) ? Vector2.up : default;
        var weights = part.bodiceWeights = new Vector2[part.weights.Length];
        for (int i = 0; i < weights.Length; i++)
        {
            var w = part.weights[i];
            weights[i] = palette[w.boneIndex0]*w.weight0 + palette[w.boneIndex1]*w.weight1
                       + palette[w.boneIndex2]*w.weight2 + palette[w.boneIndex3]*w.weight3;
        }
    }

    Vector2 Weight(Vector3 p)
    {
        float y = (p.y - height) / .117f;
        if (Mathf.Abs(y) >= 1 || p.z <= .018f) return default;
        float x = (Mathf.Abs(p.x) - .055f) / .115f;
        float w = (1 - Mathf.SmoothStep(0, 1, x*x + y*y)) *
            Mathf.SmoothStep(0, 1, (p.z - .018f) / (depth - .018f));
        float side = Mathf.InverseLerp(-.065f, .065f, p.x);
        return new Vector2(w * (1 - side), w * side);
    }

    public Vector3 Displace(Vector3 p, Vector2 w) => p + a.offset * w.x + b.offset * w.y;

    public void Bind(StockingSurface.Part part, bool instance = false)
    {
        var skin = part.renderer;
        var original = skin.sharedMesh;
        var weights = part.bodiceWeights = new Vector2[original.vertexCount];
        for (int i = 0; i < weights.Length; i++) weights[i] = Weight(part.BindPosition(i));
        var delta = new Vector3[original.vertexCount];
        var mesh = instance ? original : UnityEngine.Object.Instantiate(original);
        int first = mesh.blendShapeCount;
        for (int channel = 0; channel < 6; channel++)
        {
            Vector3 axis = default;
            axis[channel % 3] = Limit;
            for (int i = 0; i < delta.Length; i++)
                delta[i] = axis * weights[i][channel / 3];
            mesh.AddBlendShapeFrame("Bodice " + channel, 100, delta, null, null);
        }
        skin.sharedMesh = mesh;
        bindings.Add(new Binding { skin = skin, original = original, mesh = mesh, first = first });
        part.bodice = this;
    }

    static Vector2 Grip(StockingSurface.Hit hit)
    {
        if (!hit.hit || hit.cloth || hit.hem || hit.part.bodiceWeights == null) return default;
        var weights = hit.part.bodiceWeights;
        var ids = hit.part.triangles;
        int t = hit.triangle;
        var w = weights[ids[t]] * hit.bary.x + weights[ids[t+1]] * hit.bary.y + weights[ids[t+2]] * hit.bary.z;
        return w.x + w.y < .24f ? default : w / Mathf.Max(w.x, w.y);
    }

    public bool CanGrab(StockingSurface.Hit hit) => Grip(hit).sqrMagnitude > 0;

    public bool TryBegin(StockingSurface.Hit hit)
    {
        influence = Grip(hit);
        if (influence.sqrMagnitude == 0) return false;
        travel = default;
        a.Press(influence.x);
        b.Press(influence.y);
        return true;
    }

    public void Drag(Vector3 delta)
    {
        var local = root.InverseTransformVector(delta);
        local.z *= .65f;
        travel = local / Mathf.Sqrt(1 + local.sqrMagnitude / (Limit * Limit));
    }

    public void Release() => influence = default;

    void Apply()
    {
        foreach (var binding in bindings)
        {
            if (!binding.skin) continue;
            for (int i = 0; i < 3; i++)
            {
                binding.skin.SetBlendShapeWeight(binding.first + i, a.offset[i] * (100 / Limit));
                binding.skin.SetBlendShapeWeight(binding.first + 3 + i, b.offset[i] * (100 / Limit));
            }
        }
    }

    public void Reset()
    {
        Release();
        bool displaced = a.offset.sqrMagnitude + b.offset.sqrMagnitude > 0;
        initialized = false;
        previousSpeed = default;
        a = b = default;
        if (displaced) Apply();
    }

    public void Tick(float dt, CharacterDrag owner = null)
    {
        if (dt <= 0) return;
        var point = chest.TransformPoint(lever);
        var motion = point - previous;
        previous = point;
        Vector2 impulse = default;
        if (!initialized || dt > .12f || root.InverseTransformVector(motion).sqrMagnitude > .12f * .12f)
        {
            // Never drop a new pointer press just because the first frame
            // after a character switch was slow.
            if (initialized && !Held) Reset();
            previousSpeed = default;
            initialized = true;
        }
        else
        {
            var current = motion / dt;
            var change = root.InverseTransformVector(previousSpeed - current);
            previousSpeed = current;
            impulse = Vector2.ClampMagnitude(new Vector2(change.x, change.y + .32f * change.z), 1.25f) * .61f;
        }
        var priorA = a.offset;
        var priorB = b.offset;
        dt = Mathf.Min(dt, .05f);
        int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120));
        float h = dt / steps;
        a.Step(new Vector3(impulse.x, impulse.y + .22f*impulse.x, .24f*impulse.y), travel, influence.x, frequency, steps, h);
        b.Step(new Vector3(impulse.x, impulse.y - .22f*impulse.x, .24f*impulse.y), travel, influence.y, frequency, steps, h);
        if (left)
        {
            Shift(owner, left, a.offset);
            Shift(owner, right, b.offset);
        }
        else if (!a.offset.Equals(priorA) || !b.offset.Equals(priorB)) Apply();
    }

    void Shift(CharacterDrag owner, Transform bone, Vector3 shift)
    {
        if (shift.sqrMagnitude == 0) return;
        owner.Save(bone);
        bone.position += root.TransformVector(shift);
    }

    public void Dispose()
    {
        foreach (var binding in bindings)
        {
            if (binding.mesh == binding.original) continue;
            if (binding.skin && binding.skin.sharedMesh == binding.mesh) binding.skin.sharedMesh = binding.original;
            UnityEngine.Object.Destroy(binding.mesh);
        }
    }
}
