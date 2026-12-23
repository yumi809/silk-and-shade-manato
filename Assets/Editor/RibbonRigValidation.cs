using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Finite, bounded checks on the baked rig. This never saves a prefab or mesh.
// Run after the selective ribbon bake, in the same editor process as the build.
public static class RibbonRigValidation
{
    const string PrefabPath = "Assets/AssetsRaw/KeQin/Idle/Keqing.prefab";
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const float LengthTolerance = .0001f, CollisionTolerance = .004f;
    static int checks;
    static float worstLength, worstRoot, worstPenetration, worstFps, worstRecovery;

    static void Require(bool value, string message)
    {
        checks++;
        if (!value) throw new InvalidOperationException("Ribbon validation: " + message);
    }

    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
    static bool Finite(Quaternion value) => Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w);

    static bool SameRotation(Quaternion a, Quaternion b)
    {
        var difference = new Vector4(a.x - b.x, a.y - b.y, a.z - b.z, a.w - b.w);
        var negation = new Vector4(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
        return Mathf.Min(difference.sqrMagnitude, negation.sqrMagnitude) < 1e-10f;
    }

    sealed class Rig : IDisposable
    {
        public readonly GameObject actor;
        public readonly CharacterDrag owner;
        public readonly RibbonSimulation ribbon;
        public readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        public readonly Transform[,] chain = new Transform[2, RibbonSimulation.JointCount];
        public readonly Vector3[,] local = new Vector3[2, RibbonSimulation.JointCount];
        public readonly float[,] length = new float[2, RibbonSimulation.JointCount];
        public readonly Quaternion[] armRotation = new Quaternion[2];
        readonly FieldInfo capsulesField;
        readonly FieldInfo capsuleA, capsuleB, capsuleRadius;

        public Rig()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Require(prefab, "baked character prefab is missing");
            actor = UnityEngine.Object.Instantiate(prefab);
            actor.name = "Ribbon validation temporary instance";
            actor.hideFlags = HideFlags.HideAndDontSave;
            actor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var bone in actor.GetComponentsInChildren<Transform>(true))
                bones[bone.name] = bone;
            owner = new CharacterDrag(actor.transform);
            owner.skirt.Wind = 0;
            ribbon = (RibbonSimulation)typeof(CharacterDrag).GetField("ribbons", Fields).GetValue(owner);
            Require(ribbon != null && ribbon.Ready, "both seven-joint strips must exist after bake");
            var animator = actor.GetComponent<Animator>();
            if (animator)
            {
                // Keep CharacterPosePreview's authored rest capture, then use
                // the same idle start pose that Animator.Update(0) restores.
                animator.Update(0);
                animator.enabled = false;
            }

            for (int side = 0; side < 2; side++)
            {
                string suffix = side == 0 ? "L" : "R";
                armRotation[side] = bones["Arm" + suffix].localRotation;
                for (int j = 0; j < RibbonSimulation.JointCount; j++)
                {
                    Transform joint = chain[side, j] = bones[RibbonSimulation.BoneName(suffix, j)];
                    Require(joint.parent == (j == 0 ? bones["Arm" + suffix] : chain[side, j - 1]),
                        suffix + " hierarchy must be contiguous and attached to the arm");
                    local[side, j] = joint.localPosition;
                    if (j == 0) continue;
                    length[side, j] = Vector3.Distance(joint.position, chain[side, j - 1].position);
                    Require(length[side, j] > .01f && length[side, j] < .2f,
                        suffix + " segment has an implausible length");
                }
            }
            capsulesField = typeof(RibbonSimulation).GetField("capsules", Fields);
            Type capsule = capsulesField.FieldType.GetElementType();
            capsuleA = capsule.GetField("a", Fields);
            capsuleB = capsule.GetField("b", Fields);
            capsuleRadius = capsule.GetField("radius", Fields);
        }

        public void Frame(float dt, bool checkCollision = true)
        {
            owner.BeforeAnimation();
            owner.Tick(Mathf.Min(.05f, dt), dt);
            Check(checkCollision);
        }

        public void Settle(float seconds, int fps = 60, bool checkCollision = true)
        {
            for (int frame = 0; frame < Mathf.RoundToInt(seconds * fps); frame++)
                Frame(1f / fps, checkCollision);
        }

        public Vector3 Tip(int side) => chain[side, RibbonSimulation.JointCount - 1].position;

        public StockingSurface.Hit Hit(int side, int joint)
        {
            return new StockingSurface.Hit
            {
                hit = true,
                region = GrabRegion.Ribbon,
                world = chain[side, joint].position,
                // This is attachment metadata, deliberately independent of the
                // geometric x of the folded/crossing part of the strip.
                center = new Vector3(side == 0 ? 1 : -1, .85f, -.3f)
            };
        }

        public Vector3[] Positions()
        {
            var result = new Vector3[2 * RibbonSimulation.JointCount];
            for (int side = 0; side < 2; side++)
                for (int j = 0; j < RibbonSimulation.JointCount; j++)
                    result[side * RibbonSimulation.JointCount + j] = chain[side, j].position;
            return result;
        }

        float Penetration(Vector3 point, Array capsules)
        {
            float worst = 0;
            foreach (object capsule in capsules)
            {
                var a = (Vector3)capsuleA.GetValue(capsule);
                var b = (Vector3)capsuleB.GetValue(capsule);
                float radius = (float)capsuleRadius.GetValue(capsule);
                var axis = b - a;
                float t = axis.sqrMagnitude > 1e-10f ?
                    Mathf.Clamp01(Vector3.Dot(point - a, axis) / axis.sqrMagnitude) : 0;
                worst = Mathf.Max(worst, radius - Vector3.Distance(point, a + axis * t));
            }
            return worst;
        }

        public void Check(bool collision)
        {
            Array capsules = collision ? (Array)capsulesField.GetValue(ribbon) : null;
            for (int side = 0; side < 2; side++)
                for (int j = 0; j < RibbonSimulation.JointCount; j++)
                {
                    var bone = chain[side, j];
                    Require(Finite(bone.position) && Finite(bone.rotation), "non-finite world bone pose");
                    Require((bone.localPosition - local[side, j]).sqrMagnitude < 1e-10f,
                        "simulation translated a ribbon joint");
                    if (j == 0)
                    {
                        float error = Vector3.Distance(bone.position, bone.parent.TransformPoint(local[side, 0]));
                        worstRoot = Mathf.Max(worstRoot, error);
                        Require(error < LengthTolerance, "ribbon detached from its arm");
                        continue;
                    }
                    float lengthError = Mathf.Abs(Vector3.Distance(bone.position, chain[side, j - 1].position) - length[side, j]);
                    worstLength = Mathf.Max(worstLength, lengthError);
                    Require(lengthError < LengthTolerance, "bone rotation changed segment length");
                    if (!collision) continue;
                    float penetration = Penetration(bone.position, capsules);
                    // The first segment starts in the sleeve attachment; the
                    // runtime intentionally exempts its midpoint from collision.
                    if (j > 1)
                        penetration = Mathf.Max(penetration, Penetration((bone.position + chain[side, j - 1].position) * .5f, capsules));
                    worstPenetration = Mathf.Max(worstPenetration, penetration);
                    Require(penetration <= CollisionTolerance,
                        "actual rendered chain penetrates a body capsule by " + penetration.ToString("F6") + " m at side " + side + " joint " + j);
                }
        }

        public void Dispose()
        {
            if (actor) UnityEngine.Object.DestroyImmediate(actor);
        }
    }

    static void IsolatedWrites()
    {
        using (var rig = new Rig())
        {
            var all = rig.actor.GetComponentsInChildren<Transform>(true);
            var positions = new Vector3[all.Length];
            var rotations = new Quaternion[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                positions[i] = all[i].localPosition;
                rotations[i] = all[i].localRotation;
            }
            rig.ribbon.Tick(rig.owner, 1f / 60, 0, Vector3.zero);
            for (int i = 0; i < all.Length; i++)
                if (!all[i].name.StartsWith("Ribbon", StringComparison.Ordinal))
                {
                    Require((all[i].localPosition - positions[i]).sqrMagnitude < 1e-12f,
                        "ribbon simulation translated another bone");
                    Require(SameRotation(all[i].localRotation, rotations[i]),
                        "ribbon simulation rotated another bone");
                }
            rig.owner.BeforeAnimation();
            for (int i = 0; i < all.Length; i++)
            {
                Require((all[i].localPosition - positions[i]).sqrMagnitude < 1e-12f, "BeforeAnimation position restore");
                Require(SameRotation(all[i].localRotation, rotations[i]), "BeforeAnimation rotation restore");
            }
        }
    }

    static void GrabReleaseAndPose()
    {
        using (var rig = new Rig())
        {
            rig.Settle(4);
            var baseline = new[] { rig.Tip(0), rig.Tip(1) };
            var resting = rig.Positions();
            rig.Settle(1);
            var quiet = rig.Positions();
            for (int i = 0; i < quiet.Length; i++)
                Require(Vector3.Distance(resting[i], quiet[i]) < .003f, "free ribbon does not settle");

            for (int side = 0; side < 2; side++)
            {
                var hit = rig.Hit(side, 5);
                rig.owner.Begin(hit);
                Require(rig.ribbon.Held && rig.owner.Held, "ribbon grab was not accepted");
                int selected = (int)typeof(RibbonSimulation).GetField("selected", Fields).GetValue(rig.ribbon);
                int joint = (int)typeof(RibbonSimulation).GetField("gripJoint", Fields).GetValue(rig.ribbon);
                Require(selected == side && joint == 5, "grab selected the wrong attachment side or joint");
                rig.owner.Drag(new Vector3(side == 0 ? .18f : -.18f, .15f, .1f));
                rig.Settle(.75f);
                Require(Vector3.Distance(rig.Tip(side), baseline[side]) > .025f, "drag did not visibly bend the strip");
                rig.owner.Release();
                Require(!rig.ribbon.Held && !rig.owner.Held, "release did not clear the grab");
                rig.Settle(6);
                float recovery = Vector3.Distance(rig.Tip(side), baseline[side]);
                worstRecovery = Mathf.Max(worstRecovery, recovery);
                Require(recovery < .025f, "released ribbon did not return toward its free curve");
            }

            // Exercise the same Release -> Toggle route used by the viewer.
            rig.owner.Begin(rig.Hit(0, 4));
            rig.owner.Drag(new Vector3(-.1f, .1f, .08f));
            rig.Settle(.25f);
            rig.owner.Release();
            rig.owner.ToggleTPose();
            Require(rig.owner.ShowingTPose && !rig.ribbon.Held, "T-pose did not reset ribbon interaction");
            var heldPose = rig.Positions();
            rig.Settle(1, 60, false);
            var after = rig.Positions();
            for (int i = 0; i < after.Length; i++)
                Require(Vector3.Distance(heldPose[i], after[i]) < .00001f, "ribbon simulated during T-pose");
            rig.owner.ToggleTPose();
            Require(!rig.owner.ShowingTPose, "T-pose did not exit");
            rig.Settle(4);
            for (int side = 0; side < 2; side++)
                Require(Vector3.Distance(rig.Tip(side), baseline[side]) < .03f, "T-pose exit left stale ribbon momentum");

            // A deliberate pull through the back must yield to body collision.
            var inward = rig.Hit(0, 3);
            rig.owner.Begin(inward);
            rig.owner.Drag(rig.bones["Chest"].position + Vector3.up * .04f - inward.world);
            rig.Settle(1.5f);
            rig.owner.Release();
            rig.Settle(3);
        }
    }

    static Vector3[] MotionAtRate(int fps)
    {
        using (var rig = new Rig())
        {
            for (int frame = 1; frame <= fps * 4; frame++)
            {
                float t = frame / (float)fps;
                rig.actor.transform.position = new Vector3(.04f * Mathf.Sin(t * 1.3f), .02f * Mathf.Sin(t * .8f), 0);
                rig.actor.transform.rotation = Quaternion.Euler(0, 35 * Mathf.Sin(t * 1.7f), 0);
                for (int side = 0; side < 2; side++)
                {
                    string suffix = side == 0 ? "L" : "R";
                    rig.bones["Arm" + suffix].localRotation =
                        Quaternion.AngleAxis((side == 0 ? 1 : -1) * 8 * Mathf.Sin(t * 1.4f), Vector3.forward) * rig.armRotation[side];
                }
                rig.Frame(1f / fps);
            }
            return rig.Positions();
        }
    }

    [MenuItem("Tools/Stockings/Validate ribbon rig")]
    public static void Run()
    {
        checks = 0;
        worstLength = worstRoot = worstPenetration = worstFps = worstRecovery = 0;
        IsolatedWrites();
        GrabReleaseAndPose();
        var reference = MotionAtRate(120);
        foreach (int fps in new[] { 15, 30, 60 })
        {
            var samples = MotionAtRate(fps);
            for (int i = 0; i < samples.Length; i++)
                worstFps = Mathf.Max(worstFps, Vector3.Distance(samples[i], reference[i]));
        }
        Require(worstFps < .025f, "15-120 fps final chain positions diverged by " + worstFps.ToString("F6") + " m");
        Debug.Log("RIBBON_VALIDATION_PASS checks=" + checks +
            " maxLengthError=" + worstLength.ToString("F7") +
            " maxRootError=" + worstRoot.ToString("F7") +
            " maxCapsulePenetration=" + worstPenetration.ToString("F6") +
            " maxReleaseResidual=" + worstRecovery.ToString("F6") +
            " maxFpsError=" + worstFps.ToString("F6"));
    }
}
