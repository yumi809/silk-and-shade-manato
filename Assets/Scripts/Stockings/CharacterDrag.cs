using System.Collections.Generic;
using UnityEngine;

public sealed class CharacterDrag
{
    readonly Transform root;
    readonly CharacterPosePreview posePreview;
    internal readonly StockingLegReaction stockingLegs;
    internal readonly List<Transform> handBones = new List<Transform>();
    public bool ShowingTPose => posePreview != null && posePreview.Showing;
    readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
    readonly Dictionary<Transform, Pose> saved = new Dictionary<Transform, Pose>();
    readonly List<Chain> chains = new List<Chain>();
    public readonly SkirtSimulation skirt;
    readonly RibbonSimulation ribbons;
    Transform selected;
    Vector3 gripLocal, origin, goal, delta, velocity;
    bool held;
    float weight;
    public bool Held => held || Bodice?.Held == true;
    StockingSurface.Hit contact;
    public Vector3 Contact => contact.part.Contact(contact.triangle,contact.bary);
    public bool CanPin => skirt != null && skirt.Held && skirt.Count < 4;
    readonly OutfitDynamics outfit;
    internal BodiceMotion Bodice { get; private set; }
    internal float OutfitWind { get; set; }
    internal bool HasOutfit => outfit != null;
    internal bool CanGrabGarment(StockingSurface.Hit hit) => !ShowingTPose &&
        ((skirt != null && CanGrab(hit.region)) || Bodice?.CanGrab(hit) == true || outfit?.CanGrab(hit) == true);
    internal void ResetOutfit()
    {
        outfit?.Reset();
        Bodice?.Reset();
    }

    internal void BindBodice(StockingSurface surface)
    {
        if (skirt != null)
        {
            Bodice = new BodiceMotion(root, bones["Chest"], 1.16f, .115f, 27);
            Bodice.Bind(surface.body, true);
            Bodice.Bind(surface.hair);
        }
        else if (outfit != null)
        {
            // Authored rigs without breast joints (e.g. male characters) have no
            // bodice motion; every caller already treats Bodice as optional.
            if (bones.TryGetValue("Bip001 Spine2", out var chest) &&
                bones.TryGetValue("+Breast L A01", out var left) &&
                bones.TryGetValue("+Breast R A01", out var right))
                Bodice = new BodiceMotion(root, chest, left, right, surface.body);
            else
                Bodice = null;
        }
    }

    sealed class Chain
    {
        public Transform bone, tip;
        public Vector3 angle, speed;
        public float length, limit;
        public bool accessory, initialized;
        public Quaternion previous;
    }

    // Apply authored Bip secondary motion on top of the actor's idle pose.
    internal CharacterDrag(Transform actor, Transform[] rig, StockingSurface.Part part)
    {
        root = actor;
        foreach (var bone in rig) if (bone) bones[bone.name] = bone;
        bones["Hips"] = bones["Bip001 Pelvis"];
        foreach (var side in new[]{"L","R"})
        {
            string prefix = side=="L" ? "Bip001 R " : "Bip001 L ";
            bones["Thigh"+side]=bones[prefix+"Thigh"];
            bones["Knee"+side]=bones[prefix+"Calf"];
            bones["Foot"+side]=bones[prefix+"Foot"];
        }
        stockingLegs = new StockingLegReaction(actor,bones);
        if (part != null) outfit = new OutfitDynamics(root, bones, part);
    }

    public CharacterDrag(Transform actor)
    {
        root = actor;
        foreach (var t in actor.GetComponentsInChildren<Transform>(true))
            bones[t.name] = t;
        handBones.AddRange(bones["HandL"].GetComponentsInChildren<Transform>(true));
        handBones.AddRange(bones["HandR"].GetComponentsInChildren<Transform>(true));
        posePreview = new CharacterPosePreview(actor, bones);
        stockingLegs = new StockingLegReaction(actor, bones);
        skirt = new SkirtSimulation(actor, bones);
        ribbons = new RibbonSimulation(actor, bones);
        foreach (string s in new[]
        {
            "L",
            "R"
        }

        )
        {
            Add("Tail" + s, "Tip" + s, .38f, 24);
            Add("Tip" + s, null, .30f, 33);
            Add("Sleeve" + s, null, .09f, 22);
            Add("Sash" + s, null, .10f, 14);
        }
    }

    void Add(string name, string tip, float length, float limit)
    {
        chains.Add(new Chain { bone = bones[name], tip = tip == null ? null : bones[tip], length = length, limit = limit, accessory = name.StartsWith("Sleeve") || name.StartsWith("Sash") });
    }

    // Undo only the procedural layer before Animator evaluates the next pose.
    public void BeforeAnimation()
    {
        foreach (var pair in saved)
            if (pair.Key)
            {
                pair.Key.localPosition = pair.Value.position;
                pair.Key.localRotation = pair.Value.rotation;
            }

        saved.Clear();
    }

    public void ToggleTPose()
    {
        BeforeAnimation();
        Bodice?.Reset();
        Release();
        weight = 0;
        delta = goal = velocity = Vector3.zero;
        stockingLegs.Clear();
        ribbons.Reset();
        posePreview.Toggle();
        lastRotation = root.rotation;
        foreach (var chain in chains)
            chain.initialized = false;
        skirt.SyncRotation();
    }

    internal void Save(Transform bone)
    {
        if (!saved.ContainsKey(bone))
            saved.Add(bone, new Pose(bone.localPosition, bone.localRotation));
    }

    internal void Turn(Transform bone, Quaternion rotation)
    {
        Save(bone);
        bone.rotation = rotation;
    }

    public static bool CanGrab(GrabRegion region)
    {
        return GarmentLayout.IsSkirt(region) || region == GrabRegion.Sleeve ||
            region == GrabRegion.Ribbon || region == GrabRegion.Sash;
    }

    public void Begin(StockingSurface.Hit hit)
    {
        // A local press is not a whole-body pull. In particular it must not
        // brace the skirt or resume the last sleeve's movement.
        if (!ShowingTPose && (skirt == null || !CanGrab(hit.region)) && Bodice?.TryBegin(hit) == true)
        {
            contact = hit;
            return;
        }
        if (outfit != null)
        {
            held = outfit.Begin(hit);
            contact = hit;
            return;
        }
        if (!CanGrab(hit.region))
            return;

        contact = hit;
        held = true;
        weight = 0;
        selected = null;
        delta = goal = velocity = Vector3.zero;
        if (GarmentLayout.IsSkirt(hit.region))
        {
            skirt.Begin(hit);
            return;
        }

        if (hit.region == GrabRegion.Ribbon && ribbons.Begin(hit))
            return;
        string side = hit.center.x > 0 ? "L" : "R";
        selected = bones[hit.region.ToString() + side];
        gripLocal = selected.InverseTransformPoint(hit.world);
        origin = hit.world;
    }

    public void Drag(Vector3 worldDelta)
    {
        if (Bodice?.Held == true) { Bodice.Drag(worldDelta); return; }
        if (outfit != null) { outfit.Drag(worldDelta); return; }
        if (skirt.Held)
        {
            skirt.Drag(worldDelta);
            return;
        }

        goal = Vector3.ClampMagnitude(worldDelta, .65f);
    }

    public bool Pin()
    {
        if (skirt == null || !skirt.Pin())
            return false;
        held = false;
        return true;
    }

    public void Release()
    {
        Bodice?.Release();
        held = false;
        goal = Vector3.zero;
        outfit?.Release();
        ribbons?.Release();
        if (skirt != null && skirt.Held)
            skirt.Release();
    }

    static Vector3 Push(Vector3 p, Vector3 center, float radius)
    {
        var d = p - center;
        return d.sqrMagnitude < radius * radius ? center + d.normalized * radius : p;
    }

    Quaternion lastRotation;
    public void Tick(float dt, float ribbonDt = -1)
    {
        if (ShowingTPose || dt <= 0)
            return;
        if (skirt == null)
        {
            stockingLegs.Apply(this,dt);
            Bodice?.Tick(dt, this);
            outfit?.Tick(this, dt, OutfitWind);
            return;
        }
        weight = Mathf.MoveTowards(weight, held ? 1 : 0, dt * (held ? 12 : 3.8f));
        delta = Vector3.SmoothDamp(delta, goal, ref velocity, held ? .038f : .16f, 10, dt);
        float spin = lastRotation == default ? 0 : Mathf.DeltaAngle(lastRotation.eulerAngles.y, root.eulerAngles.y);
        lastRotation = root.rotation;
        foreach (var chain in chains)
        {
            var b = chain.bone;
            bool active = held && !skirt.Held && selected == b;
            Vector3 desired = Vector3.zero;
            if (chain.initialized)
            {
                Quaternion change = b.rotation * Quaternion.Inverse(chain.previous);
                if (change.w < 0)
                    change = new Quaternion(-change.x, -change.y, -change.z, -change.w);
                chain.speed -= Vector3.ClampMagnitude(new Vector3(change.x, change.y, change.z) * 420f, 32);
            }

            chain.previous = b.rotation;
            chain.initialized = true;
            if (active)
            {
                Vector3 from = b.TransformPoint(gripLocal) - b.position;
                Vector3 to = origin + delta - b.position;
                Quaternion q = Quaternion.FromToRotation(from, to);
                q.ToAngleAxis(out float degrees, out Vector3 axis);
                desired = axis * Mathf.Min(degrees, chain.limit);
            }

            if (chain.accessory && selected == b && weight > 0)
            {
                Save(b);
                b.position += Vector3.ClampMagnitude(delta * .20f, .024f) * weight;
            }

            if (!chain.accessory)
            {
                chain.speed += root.forward * Mathf.Clamp(-spin * 4, -35, 35);
            }

            if (!active && chain.angle.sqrMagnitude < .0001f && chain.speed.sqrMagnitude < .001f)
                continue;
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120));
            float h = dt / steps;
            for (int j = 0; j < steps; j++)
            {
                chain.speed += ((desired - chain.angle) * (active ? 330 : 95) - chain.speed * (active ? 27 : 12)) * h;
                chain.angle = Vector3.ClampMagnitude(chain.angle + chain.speed * h, chain.limit);
            }

            Quaternion rotation = Quaternion.AngleAxis(chain.angle.magnitude, chain.angle.normalized) * b.rotation;
            Turn(b, rotation);
            if (!chain.accessory)
            {
                Vector3 end = chain.tip ? chain.tip.position : b.position - b.up * chain.length;
                Vector3 safe = Push(end, bones["Head"].position + root.up * .092f, .104f);
                safe = Push(safe, bones["Chest"].position + root.up * .052f, .142f);
                safe = Push(safe, bones["ArmL"].position, .063f);
                safe = Push(safe, bones["ArmR"].position, .063f);
                if ((safe - end).sqrMagnitude > 1e-8f)
                    Turn(b, Quaternion.RotateTowards(rotation, Quaternion.FromToRotation(end - b.position, safe - b.position) * rotation, 12));
            }
        }

        bool bracing = stockingLegs.Apply(this, dt);
        Bodice?.Tick(dt, this);
        skirt.Tick(dt, bracing || (weight > 0 && !skirt.Held));
        ribbons.Tick(this, ribbonDt > 0 ? ribbonDt : dt, skirt.Wind, delta);
    }
}
